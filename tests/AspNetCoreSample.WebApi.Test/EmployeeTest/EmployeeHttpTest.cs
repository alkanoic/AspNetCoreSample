using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Endpoints;
using AspNetCoreSample.WebApi.Features.Employees;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;
using AspNetCoreSample.WebApi.Test.WorkScheduleTest;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCoreSample.WebApi.Test.EmployeeTest;

/// <summary>
/// 従業員の操作を HTTP 経由で確かめる。権限、応答の形、Keycloak へのユーザーの問い合わせを対象にする。
/// </summary>
public sealed class EmployeeHttpTest : IClassFixture<WebApplicationFactoryFixture<Program>>, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly WebApplicationFactoryFixture<Program> _factory;
    private readonly HttpClient _client;

    public EmployeeHttpTest(WebApplicationFactoryFixture<Program> factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public void Dispose() => _client.Dispose();

    [Theory]
    [InlineData("POST", "")]
    [InlineData("PUT", "/1")]
    [InlineData("POST", "/1/link-user")]
    [InlineData("POST", "/1/unlink-user")]
    [InlineData("GET", "/1")]
    [InlineData("GET", "")]
    public async Task 管理者以外はどの操作もできない(string method, string path)
    {
        object? body = method == "GET" ? null : new { };
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(null, method, path, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("user", method, path, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync("test", method, path, body)).StatusCode);
    }

    [Fact]
    public async Task 登録して結び付けた従業員は_本人として扱われ_解除すると扱われない()
    {
        await UnlinkAllAsync("user");
        var number = TestEmployeeNumber.Next();
        var id = await RegisterAsync(number);
        Assert.Null((await PermissionsAsync("user")).EmployeeId);

        // Keycloak が保存している小文字の表記で結び付く
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("admin", "POST", $"/{id}/link-user", new { rowVersion = 1, loginUserName = "USER" })).StatusCode);
        var view = await GetAsync(id);
        Assert.Equal((number, "user", 2, "admin"), (view.EmployeeNumber, view.LoginUserName, view.RowVersion, view.UpdateUser));
        Assert.Equal(id, (await PermissionsAsync("user")).EmployeeId);

        // ほかの従業員には結び付けられない
        var other = await RegisterAsync(TestEmployeeNumber.Next());
        await AssertErrorAsync(HttpStatusCode.UnprocessableEntity, "EMP-E012", "POST", $"/{other}/link-user", new { rowVersion = 1, loginUserName = "user" });

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("admin", "POST", $"/{id}/unlink-user", new { rowVersion = 2 })).StatusCode);
        Assert.Null((await PermissionsAsync("user")).EmployeeId);
    }

    [Theory]
    [InlineData("no-such-user")]
    [InlineData("use")]
    [InlineData("*")]
    [InlineData("user&username=admin")]
    [InlineData("")]
    public async Task Keycloakに一致するユーザーがいなければEMP_E011(string userName)
    {
        var id = await RegisterAsync(TestEmployeeNumber.Next());

        await AssertErrorAsync(HttpStatusCode.UnprocessableEntity, "EMP-E011", "POST", $"/{id}/link-user", new { rowVersion = 1, loginUserName = userName });
    }

    [Fact]
    public async Task 退職日を登録すると一覧から外れ_対象なしと排他競合を区別して返す()
    {
        var number = TestEmployeeNumber.Next();
        var id = await RegisterAsync(number);

        var change = new { rowVersion = 1, employeeNumber = number, employeeName = "退職者", retirementDate = "2026-03-31" };
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("admin", "PUT", $"/{id}", change)).StatusCode);
        Assert.Equal(new DateOnly(2026, 3, 31), (await GetAsync(id)).RetirementDate);
        Assert.Equal(0, (await ListAsync($"?Keyword={number}")).TotalCount);
        Assert.Equal(id, Assert.Single((await ListAsync($"?Keyword={number}&IncludeRetired=true")).Items).Id);

        await AssertErrorAsync(HttpStatusCode.Conflict, "EMP-E010", "PUT", $"/{id}", change);
        await AssertErrorAsync(HttpStatusCode.NotFound, "NOT_FOUND", "PUT", $"/{int.MaxValue}", change);
    }

    [Fact]
    public async Task 必須の項目がなければ業務エラーになる()
    {
        await AssertErrorAsync(HttpStatusCode.UnprocessableEntity, "EMP-E001", "POST", "", new { });
        await AssertErrorAsync(HttpStatusCode.UnprocessableEntity, "EMP-E002", "POST", "", new { employeeNumber = TestEmployeeNumber.Next() });
        var id = await RegisterAsync(TestEmployeeNumber.Next());
        await AssertErrorAsync(HttpStatusCode.UnprocessableEntity, "EMP-E011", "POST", $"/{id}/link-user", new { rowVersion = 1 });
    }

    private async Task<int> RegisterAsync(string number)
    {
        var response = await SendAsync("admin", "POST", "", new { employeeNumber = number, employeeName = "HTTP太郎" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadAsync<EmployeeCreated>(response)).Id;
    }

    private async Task<EmployeeDetailView> GetAsync(int id) => await ReadAsync<EmployeeDetailView>(await SendAsync("admin", "GET", $"/{id}"));

    private async Task<EmployeeListResult> ListAsync(string query) => await ReadAsync<EmployeeListResult>(await SendAsync("admin", "GET", query));

    private async Task<MyPermissions> PermissionsAsync(string userName) =>
        await ReadAsync<MyPermissions>(await SendToAsync(userName, HttpMethod.Get, "api/me/permissions", null));

    private async Task AssertErrorAsync(HttpStatusCode status, string code, string method, string path, object body)
    {
        var response = await SendAsync("admin", method, path, body);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, Assert.Single((await ReadAsync<EmployeeErrorResponse>(response)).Errors).Code);
    }

    private async Task UnlinkAllAsync(string loginUserName)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SampleContext>().Employees.Where(e => e.LoginUserName == loginUserName)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.LoginUserName, (string?)null), TestContext.Current.CancellationToken);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(JsonOptions, TestContext.Current.CancellationToken))!;

    private Task<HttpResponseMessage> SendAsync(string? userName, string method, string path, object? body = null) =>
        SendToAsync(userName, new HttpMethod(method), $"api/employees{path}", body);

    /// <summary>テスト用のユーザー(パスワードはユーザー名と同じ)でログインして API を呼ぶ。null なら匿名で呼ぶ。</summary>
    private async Task<HttpResponseMessage> SendToAsync(string? userName, HttpMethod method, string path, object? body)
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(method, path);
        request.Content = body is null ? null : JsonContent.Create(body);
        if (userName is not null)
        {
            var login = await _client.PostAsJsonAsync(
                new Uri(new Uri(_factory.HostUrl), "api/token/auth"), new { userName, password = userName }, JsonOptions, ct);
            login.EnsureSuccessStatusCode();
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Bearer", (await login.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, ct))!.AccessToken);
        }

        return await _client.SendAsync(request, ct);
    }
}
