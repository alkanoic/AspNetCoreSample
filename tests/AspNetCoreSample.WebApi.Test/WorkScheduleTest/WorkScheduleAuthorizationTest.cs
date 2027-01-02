using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using AspNetCoreSample.WebApi.Features.WorkSchedules;
using AspNetCoreSample.WebApi.Features.WorkTimes;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// 勤務予定の操作を呼べるロールの検査。本人以外の従業員を対象にできるかは EmployeeScopeTest で検査する。
/// ポリシーとロールの対応は role_policies テーブルのデータ(admin / user のクライアントロール)で決まり、
/// ロールを持たない Keycloak ユーザー(test)は 403 になる。
/// </summary>
public sealed class WorkScheduleAuthorizationTest : IClassFixture<WebApplicationFactoryFixture<Program>>, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly WebApplicationFactoryFixture<Program> _factory;
    private readonly HttpClient _client;

    public WorkScheduleAuthorizationTest(WebApplicationFactoryFixture<Program> factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public void Dispose() => _client.Dispose();

    [Fact]
    public void 登録と確定と確定解除が専用ポリシーを要求する()
    {
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/work-schedules", StringComparison.Ordinal) == true)
            .ToList();

        var restricted = endpoints
            .SelectMany(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Where(a => a.Policy is not null)
                .Select(a => (e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName, a.Policy)))
            .Order();

        Assert.Equal(
            [
                ("WorkSchedules_Confirm", WorkSchedulePolicies.Confirm),
                ("WorkSchedules_Register", WorkSchedulePolicies.Register),
                ("WorkSchedules_Unconfirm", WorkSchedulePolicies.Unconfirm),
            ],
            restricted);
    }

    [Fact]
    public async Task 未認証の登録は401()
    {
        var response = await PostRegisterAsync(token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // OP-WRK-001: 登録できるのは、登録を許可された役割の人だけ
    [Fact]
    public async Task 登録のロールを持たないユーザーの登録は403()
    {
        var response = await PostRegisterAsync(await GetTokenAsync("test", "test"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task 管理者の登録は権限を通過して業務検証へ進む()
    {
        // 存在しない従業員を指定し、権限を通過したことを業務エラー(WRK-E004)の 422 で確かめる
        var response = await PostRegisterAsync(await GetTokenAsync("admin", "admin"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<WorkScheduleErrorResponse>(JsonOptions, TestContext.Current.CancellationToken);
        Assert.Equal("WRK-E004", Assert.Single(body!.Errors).Code);
    }

    [Theory]
    [InlineData("confirm", "user", HttpStatusCode.Forbidden)]
    [InlineData("confirm", "test", HttpStatusCode.Forbidden)]
    [InlineData("confirm", "admin", HttpStatusCode.NotFound)]
    [InlineData("unconfirm", "user", HttpStatusCode.Forbidden)]
    [InlineData("unconfirm", "test", HttpStatusCode.Forbidden)]
    [InlineData("unconfirm", "admin", HttpStatusCode.NotFound)]
    public async Task 確定と確定解除は管理者だけが呼べる(string action, string userName, HttpStatusCode expected)
    {
        // 存在しない予定を指定し、権限を通過したことを 404 で確かめる
        using var request = new HttpRequestMessage(HttpMethod.Post, $"api/work-schedules/{int.MaxValue}/{action}")
        {
            Content = JsonContent.Create(new WorkScheduleVersionRequest(1)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetTokenAsync(userName, userName));
        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task 参照は認証だけで足りる()
    {
        // ロールを持たないユーザーでも、参照(OP-WRK-011)は認証されていれば呼べる
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/work-schedules");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetTokenAsync("test", "test"));
        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> PostRegisterAsync(string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/work-schedules")
        {
            Content = JsonContent.Create(new RegisterWorkScheduleRequest(
                int.MaxValue, new DateOnly(2026, 4, 1), [new WorkScheduleDetailInput(WorkTime.At(9, 0), WorkTime.At(12, 0))])),
        };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<string> GetTokenAsync(string userName, string password)
    {
        var response = await _client.PostAsJsonAsync(
            new Uri(new Uri(_factory.HostUrl), "api/token/auth"), new { userName, password }, JsonOptions, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, TestContext.Current.CancellationToken);
        return token!.AccessToken;
    }
}
