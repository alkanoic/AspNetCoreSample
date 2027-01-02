using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Endpoints;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkActuals;
using AspNetCoreSample.WebApi.Features.WorkSchedules;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;
using AspNetCoreSample.WebApi.Test.WorkScheduleTest;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCoreSample.WebApi.Test.WorkActualTest;

/// <summary>
/// 操作の対象にできる従業員の範囲の検査。勤務予定と勤務実績の両方を HTTP 経由で確かめる。
/// 管理者(admin)は全従業員、それ以外は、ログインユーザーと結び付けた従業員(本人)だけを対象にできる。
/// user は従業員「本人」と結び付け、test はどの従業員とも結び付けない。
/// </summary>
public sealed class EmployeeScopeTest : IClassFixture<WebApplicationFactoryFixture<Program>>, IDisposable
{
    private const string Schedules = "work-schedules";
    private const string Actuals = "work-actuals";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly DateOnly Date = new(2026, 4, 1);
    private static readonly object[] Details = [new { startTime = "09:00", endTime = "12:00" }];

    private readonly WebApplicationFactoryFixture<Program> _factory;
    private readonly HttpClient _client;

    public EmployeeScopeTest(WebApplicationFactoryFixture<Program> factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public void Dispose() => _client.Dispose();

    // OP-WRK-001: 全従業員を対象にできる役割がない人は、本人の予定だけを登録できる
    // OP-WRK-002: 全従業員を対象にできる役割がない人は、本人の予定だけを変更できる
    // OP-WRK-010: 全従業員を対象にできる役割がない人は、本人の予定だけを見られる
    [Theory]
    [InlineData(Schedules)]
    [InlineData(Actuals)]
    public async Task 本人は自分の分を登録し変更し閲覧できる(string resource)
    {
        var (own, _) = await CreateEmployeesAsync();

        var id = await RegisterAsync("user", resource, own);
        Assert.Equal(HttpStatusCode.NoContent, await ChangeAsync("user", resource, id));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync("user", HttpMethod.Get, $"api/{resource}/{id}")).StatusCode);
    }

    // OP-WRK-001: 全従業員を対象にできる役割がない人は、本人の予定だけを登録できる
    // OP-WRK-002: 全従業員を対象にできる役割がない人は、本人の予定だけを変更できる
    // OP-WRK-010: 全従業員を対象にできる役割がない人は、本人の予定だけを見られる
    [Theory]
    [InlineData(Schedules)]
    [InlineData(Actuals)]
    public async Task 本人以外の分は登録も変更も閲覧もできず403(string resource)
    {
        var (_, other) = await CreateEmployeesAsync();
        var id = await RegisterAsync("admin", resource, other);

        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync("user", resource, other, Date.AddDays(1))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await ChangeAsync("user", resource, id));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("user", HttpMethod.Get, $"api/{resource}/{id}")).StatusCode);

        // 断った操作で、データが変わっていない
        Assert.Equal((1, 1), await ListAsync("admin", resource, $"?EmployeeId={other}"));
        Assert.Equal(HttpStatusCode.NoContent, await ChangeAsync("admin", resource, id));
    }

    [Theory]
    [InlineData(Schedules)]
    [InlineData(Actuals)]
    public async Task 存在しない従業員の登録は_本人ではないため403(string resource)
    {
        await CreateEmployeesAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync("user", resource, int.MaxValue, Date)).StatusCode);
    }

    // OP-WRK-011: 全従業員を対象にできる役割がない人は、本人の予定だけを見られる。ほかの従業員で絞り込むと 0 件になる
    [Theory]
    [InlineData(Schedules)]
    [InlineData(Actuals)]
    public async Task 一覧は本人の分だけに絞り込まれ_管理者は全従業員の分を見られる(string resource)
    {
        var (own, other) = await CreateEmployeesAsync();
        await RegisterAsync("admin", resource, own);
        await RegisterAsync("admin", resource, other);

        Assert.Equal((1, 1), await ListAsync("user", resource));
        Assert.Equal((1, 1), await ListAsync("user", resource, $"?EmployeeId={own}"));
        Assert.Equal((0, 0), await ListAsync("user", resource, $"?EmployeeId={other}"));
        Assert.Equal((1, 1), await ListAsync("admin", resource, $"?EmployeeId={own}"));
        Assert.Equal((1, 1), await ListAsync("admin", resource, $"?EmployeeId={other}"));
    }

    [Theory]
    [InlineData(Schedules)]
    [InlineData(Actuals)]
    public async Task 従業員と結び付いていないユーザーは_どの分も操作できない(string resource)
    {
        var (_, unlinked) = await CreateEmployeesAsync();
        var id = await RegisterAsync("admin", resource, unlinked);

        Assert.Equal((0, 0), await ListAsync("test", resource));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("test", HttpMethod.Get, $"api/{resource}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await ChangeAsync("test", resource, id));
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync("test", resource, unlinked, Date.AddDays(1))).StatusCode);
    }

    // OP-WRK-001: 退職日より後の勤務日は登録できない。退職日までの勤務は、退職日を過ぎた後でも登録できる
    [Theory]
    [InlineData(Schedules)]
    [InlineData(Actuals)]
    public async Task 退職日の当日までは本人として操作でき_過ぎると操作できない(string resource)
    {
        var (own, _) = await CreateEmployeesAsync();
        var id = await RegisterAsync("user", resource, own);
        var today = DateOnly.FromDateTime(DateTime.Now);

        await RetireAsync(own, today);
        Assert.Equal(own, (await PermissionsAsync("user")).EmployeeId);
        Assert.Equal((1, 1), await ListAsync("user", resource));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync("user", HttpMethod.Get, $"api/{resource}/{id}")).StatusCode);

        await RetireAsync(own, today.AddDays(-1));
        Assert.Null((await PermissionsAsync("user")).EmployeeId);
        Assert.Equal((0, 0), await ListAsync("user", resource));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("user", HttpMethod.Get, $"api/{resource}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await ChangeAsync("user", resource, id));
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync("user", resource, own, Date.AddDays(1))).StatusCode);

        // 管理者は、退職日までの勤務を後から登録できる
        Assert.Equal(HttpStatusCode.Created, (await PostAsync("admin", resource, own, Date.AddDays(1))).StatusCode);
    }

    // OP-WRK-003: 確定できるのは、確定を許可された役割の人だけ。どの従業員の予定でも確定できる
    // OP-WRK-004: 確定解除できるのは、確定解除を許可された役割の人だけ。どの従業員の予定でも確定解除できる
    [Theory]
    [InlineData(Schedules)]
    [InlineData(Actuals)]
    public async Task 確定と確定解除は_管理者だけが_どの従業員の分でもできる(string resource)
    {
        var (own, other) = await CreateEmployeesAsync();
        foreach (var employeeId in new[] { own, other })
        {
            var id = await RegisterAsync("admin", resource, employeeId);

            Assert.Equal(HttpStatusCode.Forbidden, await ActAsync("user", resource, id, "confirm", 1));
            Assert.Equal(HttpStatusCode.NoContent, await ActAsync("admin", resource, id, "confirm", 1));
            Assert.Equal(HttpStatusCode.Forbidden, await ActAsync("user", resource, id, "unconfirm", 2));
            Assert.Equal(HttpStatusCode.NoContent, await ActAsync("admin", resource, id, "unconfirm", 2));
        }
    }

    [Fact]
    public async Task ユーザー名が分からないときは_結び付けていない従業員とも一致しない()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, unlinked) = await CreateEmployeesAsync();
        await RegisterAsync("admin", Schedules, unlinked);
        await RegisterAsync("admin", Actuals, unlinked);
        await using var services = _factory.Services.CreateAsyncScope();

        foreach (var scope in new[] { EmployeeScope.Own(null), EmployeeScope.Own("") })
        {
            Assert.False(scope.Includes(null));
            Assert.False(scope.Includes(""));
            await Assert.ThrowsAsync<EmployeeOutOfScopeException>(
                () => services.ServiceProvider.GetRequiredService<EmployeeScopeGuard>().EnsureAsync(scope, unlinked, ct));
            Assert.Equal(0, (await services.ServiceProvider.GetRequiredService<ListWorkSchedulesQuery>()
                .ExecuteAsync(new WorkScheduleSearchCriteria(), scope, ct)).TotalCount);
            Assert.Equal(0, (await services.ServiceProvider.GetRequiredService<ListWorkActualsQuery>()
                .ExecuteAsync(new WorkActualSearchCriteria(), scope, ct)).TotalCount);
        }
    }

    [Fact]
    public async Task 権限の取得は_満たすポリシーと本人の従業員を返す()
    {
        var (own, _) = await CreateEmployeesAsync();

        var admin = await PermissionsAsync("admin");
        Assert.Superset(
            new HashSet<string>
            {
                WorkSchedulePolicies.Register, WorkSchedulePolicies.Confirm, WorkSchedulePolicies.Unconfirm, WorkSchedulePolicies.AllEmployees,
                WorkActualPolicies.Confirm, WorkActualPolicies.Unconfirm, WorkActualPolicies.AllEmployees,
            },
            admin.Policies.ToHashSet());
        Assert.Null(admin.EmployeeId);

        var user = await PermissionsAsync("user");
        Assert.Equal([WorkSchedulePolicies.Register], user.Policies.Where(p => p.StartsWith("Work", StringComparison.Ordinal)));
        Assert.Equal(own, user.EmployeeId);
        Assert.Equal("本人", user.EmployeeName);
        Assert.StartsWith("T-", user.EmployeeNumber, StringComparison.Ordinal);

        var test = await PermissionsAsync("test");
        Assert.Empty(test.Policies);
        Assert.Null(test.EmployeeId);

        using var anonymous = await _client.GetAsync(new Uri("api/me/permissions", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task 本人が保存した理由を_管理者が確定に使える()
    {
        var ct = TestContext.Current.CancellationToken;
        var (own, _) = await CreateEmployeesAsync();
        var id = await RegisterAsync("user", Actuals, own);

        var saved = await SendAsync("user", HttpMethod.Put, $"api/{Actuals}/{id}", new { rowVersion = 1, details = Details, reason = "急な出勤" });
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        var view = await (await SendAsync("admin", HttpMethod.Get, $"api/{Actuals}/{id}")).Content.ReadFromJsonAsync<WorkActualDetailView>(JsonOptions, ct);
        Assert.Equal("急な出勤", view!.Reason);
        var confirmed = await SendAsync("admin", HttpMethod.Post, $"api/{Actuals}/{id}/confirm", new { view.RowVersion, view.Reason });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
    }

    private async Task<MyPermissions> PermissionsAsync(string userName) =>
        (await (await SendAsync(userName, HttpMethod.Get, "api/me/permissions")).Content
            .ReadFromJsonAsync<MyPermissions>(JsonOptions, TestContext.Current.CancellationToken))!;

    /// <summary>user と結び付けた従業員(本人)と、だれとも結び付けていない従業員を作る。</summary>
    private async Task<(int Own, int Other)> CreateEmployeesAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SampleContext>();

        // ログインユーザーと結び付く従業員は 1 人だけ。ほかのテストが作った結び付きを外す
        await db.Employees.Where(e => e.LoginUserName == "user").ExecuteUpdateAsync(
            s => s.SetProperty(e => e.LoginUserName, (string?)null), ct);
        var own = NewEmployee("本人", "user");
        var other = NewEmployee("別の従業員", null);
        db.Employees.AddRange(own, other);
        await db.SaveChangesAsync(ct);
        return (own.Id, other.Id);
    }

    private async Task RetireAsync(int employeeId, DateOnly retirementDate)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SampleContext>().Employees.Where(e => e.Id == employeeId).ExecuteUpdateAsync(
            s => s.SetProperty(e => e.RetirementDate, retirementDate), TestContext.Current.CancellationToken);
    }

    private static Employee NewEmployee(string name, string? loginUserName)
    {
        var now = DateTime.Now;
        return new Employee
        {
            EmployeeNumber = TestEmployeeNumber.Next(),
            EmployeeName = name,
            RowVersion = 1,
            LoginUserName = loginUserName,
            CreateAt = now,
            CreateUser = "test",
            UpdateAt = now,
            UpdateUser = "test",
        };
    }

    private Task<HttpResponseMessage> PostAsync(string userName, string resource, int employeeId, DateOnly date) =>
        SendAsync(userName, HttpMethod.Post, $"api/{resource}", new { employeeId, workDate = date, details = Details });

    private async Task<int> RegisterAsync(string userName, string resource, int employeeId)
    {
        var response = await PostAsync(userName, resource, employeeId, Date);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetInt32();
    }

    private async Task<HttpStatusCode> ChangeAsync(string userName, string resource, int id) =>
        (await SendAsync(userName, HttpMethod.Put, $"api/{resource}/{id}", new { rowVersion = 1, details = Details })).StatusCode;

    /// <summary>確定か確定解除をする。理由は、実績の確定だけで使われる。</summary>
    private async Task<HttpStatusCode> ActAsync(string userName, string resource, int id, string action, int rowVersion) =>
        (await SendAsync(userName, HttpMethod.Post, $"api/{resource}/{id}/{action}", new { rowVersion, reason = "急な出勤" })).StatusCode;

    /// <summary>一覧の総件数と、返った行数。</summary>
    private async Task<(int TotalCount, int Rows)> ListAsync(string userName, string resource, string query = "")
    {
        var response = await SendAsync(userName, HttpMethod.Get, $"api/{resource}{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return (body.GetProperty("totalCount").GetInt32(), body.GetProperty("items").GetArrayLength());
    }

    /// <summary>テスト用のユーザー(パスワードはユーザー名と同じ)でログインして API を呼ぶ。</summary>
    private async Task<HttpResponseMessage> SendAsync(string userName, HttpMethod method, string path, object? body = null)
    {
        var ct = TestContext.Current.CancellationToken;
        var login = await _client.PostAsJsonAsync(
            new Uri(new Uri(_factory.HostUrl), "api/token/auth"), new { userName, password = userName }, JsonOptions, ct);
        login.EnsureSuccessStatusCode();
        var token = await login.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, ct);

        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
        request.Content = body is null ? null : JsonContent.Create(body);
        return await _client.SendAsync(request, ct);
    }
}
