using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using AspNetCoreSample.WebApi.Endpoints;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCoreSample.WebApi.Test.KeycloakEndpointsTest;

/// <summary>
/// /api/Keycloak の権限の検査。Admin ポリシーが必須で、匿名で呼べるのは自己登録デモ用の CreateUserAdmin だけ。
/// </summary>
public sealed class KeycloakAuthorizationTest : IClassFixture<WebApplicationFactoryFixture<Program>>, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly WebApplicationFactoryFixture<Program> _factory;
    private readonly HttpClient _client;

    public KeycloakAuthorizationTest(WebApplicationFactoryFixture<Program> factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public void Dispose() => _client.Dispose();

    [Fact]
    public void 匿名で呼べるのはCreateUserAdminだけで残りはAdminポリシーが必須()
    {
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/Keycloak", StringComparison.Ordinal) == true)
            .ToList();

        Assert.All(endpoints, e => Assert.Contains(KeycloakEndpoints.AdminPolicy, e.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy)));
        var anonymous = endpoints.Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName);
        Assert.Equal(["Keycloak_CreateUserAdmin"], anonymous);
    }

    [Fact]
    public async Task 未認証は401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "api/Keycloak/FetchRoles", null)).StatusCode);
    }

    [Theory]
    [InlineData("user")]
    [InlineData("test")]
    public async Task 管理者でないユーザーはロールの参照も付与も403(string userName)
    {
        var token = await GetTokenAsync(userName, userName);

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "api/Keycloak/FetchRoles", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, "api/Keycloak/AddUserRoleMapping", token, new { })).StatusCode);
    }

    [Fact]
    public async Task 管理者はロールの一覧を取得できる()
    {
        var response = await SendAsync(HttpMethod.Get, "api/Keycloak/FetchRoles", await GetTokenAsync("admin", "admin"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CreateUserAdminは匿名でも入力検証まで進む()
    {
        // 空の入力を送り、認可で止まらず入力検証の 400 になることを確かめる（ユーザーは作らない）
        var response = await SendAsync(HttpMethod.Post, "api/Keycloak/CreateUserAdmin", null,
            new { username = "", firstName = "", lastName = "", email = "", password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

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
