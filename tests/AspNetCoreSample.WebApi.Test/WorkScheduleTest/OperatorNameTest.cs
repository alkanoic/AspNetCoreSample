using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkActuals;
using AspNetCoreSample.WebApi.Features.WorkSchedules;
using AspNetCoreSample.WebApi.Features.WorkTimes;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// 操作した人の記録の検査。Keycloak が発行したトークンのユーザー名が、作成者・更新者・確定者に入ることを HTTP 経由で確かめる。
/// </summary>
public sealed class OperatorNameTest : IClassFixture<WebApplicationFactoryFixture<Program>>, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly DateOnly Date = new(2026, 4, 1);

    private readonly WebApplicationFactoryFixture<Program> _factory;
    private readonly HttpClient _client;

    public OperatorNameTest(WebApplicationFactoryFixture<Program> factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public void Dispose() => _client.Dispose();

    [Fact]
    public async Task 勤務予定に操作した人のユーザー名を記録する()
    {
        var employeeId = await CreateEmployeeAsync("user");
        var request = new RegisterWorkScheduleRequest(
            employeeId, Date, [new WorkScheduleDetailInput(WorkTime.At(9, 0), WorkTime.At(12, 0))]);
        var id = (await SendAsync<WorkScheduleCreated>("user", HttpMethod.Post, "api/work-schedules", request))!.Id;
        await SendAsync<object>("admin", HttpMethod.Post, $"api/work-schedules/{id}/confirm", new WorkScheduleVersionRequest(1));

        var view = await SendAsync<WorkScheduleDetailView>("user", HttpMethod.Get, $"api/work-schedules/{id}");
        Assert.Equal(("user", "admin", "admin"), (view!.CreateUser, view.UpdateUser, view.ConfirmedBy));
    }

    [Fact]
    public async Task 勤務実績に操作した人のユーザー名を記録する()
    {
        var employeeId = await CreateEmployeeAsync("user");
        var request = new RegisterWorkActualRequest(
            employeeId, Date, [new WorkActualDetailInput(WorkTime.At(9, 0), WorkTime.At(12, 0))]);
        var id = (await SendAsync<WorkActualCreated>("user", HttpMethod.Post, "api/work-actuals", request))!.Id;
        await SendAsync<object>("admin", HttpMethod.Post, $"api/work-actuals/{id}/confirm", new ConfirmWorkActualRequest(1, "急な出勤"));

        var view = await SendAsync<WorkActualDetailView>("user", HttpMethod.Get, $"api/work-actuals/{id}");
        Assert.Equal(("user", "admin", "admin"), (view!.CreateUser, view.UpdateUser, view.ConfirmedBy));
    }

    [Fact]
    public async Task Keycloakの上限の長さのユーザー名でも登録と確定ができる()
    {
        var ct = TestContext.Current.CancellationToken;
        var userName = new string('a', 255);
        var employeeId = await CreateEmployeeAsync();
        await using var scope = _factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var scheduleId = await services.GetRequiredService<RegisterWorkScheduleHandler>().HandleAsync(
            new RegisterWorkScheduleCommand(
                employeeId, Date, [new WorkScheduleDetailInput(WorkTime.At(9, 0), WorkTime.At(12, 0))], userName, EmployeeScope.All), ct);
        await services.GetRequiredService<ConfirmWorkScheduleHandler>().HandleAsync(
            new ConfirmWorkScheduleCommand(scheduleId, 1, userName), ct);
        var actualId = await services.GetRequiredService<RegisterWorkActualHandler>().HandleAsync(
            new RegisterWorkActualCommand(
                employeeId, Date, [new WorkActualDetailInput(WorkTime.At(9, 0), WorkTime.At(12, 0))], userName, EmployeeScope.All), ct);
        await services.GetRequiredService<ConfirmWorkActualHandler>().HandleAsync(
            new ConfirmWorkActualCommand(actualId, 1, null, userName), ct);

        var actual = await SendAsync<WorkActualDetailView>("admin", HttpMethod.Get, $"api/work-actuals/{actualId}");
        Assert.Equal(userName, actual!.ConfirmedBy);
    }

    private async Task<int> CreateEmployeeAsync(string? loginUserName = null)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SampleContext>();
        if (loginUserName is not null)
        {
            // ログインユーザーと結び付く従業員は 1 人だけ。ほかのテストが作った結び付きを外す
            await db.Employees.Where(e => e.LoginUserName == loginUserName).ExecuteUpdateAsync(
                s => s.SetProperty(e => e.LoginUserName, (string?)null), TestContext.Current.CancellationToken);
        }

        var now = DateTime.Now;
        var employee = new Employee { EmployeeNumber = TestEmployeeNumber.Next(), RowVersion = 1, EmployeeName = "記録太郎", LoginUserName = loginUserName, CreateAt = now, CreateUser = "test", UpdateAt = now, UpdateUser = "test" };
        db.Employees.Add(employee);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return employee.Id;
    }

    /// <summary>テスト用のユーザー(パスワードはユーザー名と同じ)でログインして API を呼ぶ。</summary>
    private async Task<T?> SendAsync<T>(string userName, HttpMethod method, string path, object? body = null)
    {
        var ct = TestContext.Current.CancellationToken;
        var login = await _client.PostAsJsonAsync(
            new Uri(new Uri(_factory.HostUrl), "api/token/auth"), new { userName, password = userName }, JsonOptions, ct);
        login.EnsureSuccessStatusCode();
        var token = await login.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, ct);

        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
        request.Content = body is null ? null : JsonContent.Create(body);
        var response = await _client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return response.StatusCode == System.Net.HttpStatusCode.NoContent
            ? default
            : await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
    }
}
