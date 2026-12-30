using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using AspNetCoreSample.WebApi.Features.WorkActuals;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCoreSample.WebApi.Test.WorkActualTest;

/// <summary>
/// OP-WRK-104 確定解除の権限(ポリシー WorkActual.Unconfirm)の検査。
/// ポリシーとロールの対応は role_policies テーブルのデータ(admin のクライアントロールだけ)で決まる。
/// </summary>
public sealed class WorkActualAuthorizationTest : IClassFixture<WebApplicationFactoryFixture<Program>>, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly WebApplicationFactoryFixture<Program> _factory;
    private readonly HttpClient _client;

    public WorkActualAuthorizationTest(WebApplicationFactoryFixture<Program> factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public void Dispose() => _client.Dispose();

    [Fact]
    public void 確定解除だけが専用ポリシーを要求する()
    {
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/work-actuals", StringComparison.Ordinal) == true)
            .ToList();

        var restricted = endpoints
            .Where(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == WorkActualPolicies.Unconfirm))
            .Select(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName);

        Assert.Equal(["WorkActuals_Unconfirm"], restricted);
    }

    [Fact]
    public async Task 未認証の確定解除は401()
    {
        var response = await PostUnconfirmAsync(token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("user", "user")]
    [InlineData("test", "test")]
    public async Task 管理者以外の確定解除は403(string userName, string password)
    {
        var response = await PostUnconfirmAsync(await GetTokenAsync(userName, password));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task 管理者は権限を通過する()
    {
        // 存在しない実績を指定し、権限を通過したことを 404 で確かめる
        var response = await PostUnconfirmAsync(await GetTokenAsync("admin", "admin"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<HttpResponseMessage> PostUnconfirmAsync(string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"api/work-actuals/{int.MaxValue}/unconfirm")
        {
            Content = JsonContent.Create(new UnconfirmWorkActualRequest(1)),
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
