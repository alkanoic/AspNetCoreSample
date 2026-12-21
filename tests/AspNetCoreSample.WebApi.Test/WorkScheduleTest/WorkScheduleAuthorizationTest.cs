using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using AspNetCoreSample.WebApi.Features.WorkSchedules;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// OP-WRK-001 登録の権限(ポリシー WorkSchedule.Register)の検査。
/// ポリシーとロールの対応は ROLE_POLICY テーブルのデータ(admin / user のクライアントロール)で決まり、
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
    public void 登録だけが専用ポリシーを要求する()
    {
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/work-schedules", StringComparison.Ordinal) == true)
            .ToList();
        Assert.NotEmpty(endpoints);

        foreach (var endpoint in endpoints)
        {
            var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).Where(p => p is not null).ToList();
            var name = endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName;
            if (name == "WorkSchedules_Register")
            {
                Assert.Contains(WorkSchedulesEndpoints.RegisterPolicy, policies);
            }
            else
            {
                Assert.DoesNotContain(WorkSchedulesEndpoints.RegisterPolicy, policies);
            }
        }
    }

    [Fact]
    public async Task 未認証の登録は401()
    {
        var response = await PostRegisterAsync(token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task 登録のロールを持たないユーザーの登録は403()
    {
        var response = await PostRegisterAsync(await GetTokenAsync("test", "test"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("admin", "admin")]
    [InlineData("user", "user")]
    public async Task 登録のロールを持つユーザーは権限を通過して業務検証へ進む(string userName, string password)
    {
        // 存在しない従業員を指定し、権限を通過したことを業務エラー(WRK-E004)の 422 で確かめる
        var response = await PostRegisterAsync(await GetTokenAsync(userName, password));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<WorkScheduleErrorResponse>(JsonOptions, TestContext.Current.CancellationToken);
        Assert.Equal("WRK-E004", Assert.Single(body!.Errors).Code);
    }

    [Fact]
    public async Task 登録以外の操作は認証だけで足りる()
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
                int.MaxValue, new DateOnly(2026, 4, 1), [new WorkScheduleDetailInput(new TimeOnly(9, 0), new TimeOnly(12, 0))])),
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
