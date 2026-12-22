using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using AspNetCoreSample.WebApi.Services.Keycloak.Admin;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;

namespace AspNetCoreSample.WebApi.Test.KeycloakEndpointsTest;

/// <summary>
/// 管理者が /api/Keycloak でユーザーを操作できることを、実際の Keycloak で検査する。
/// 既存のユーザーには影響しないよう、テストごとに専用のユーザーを作る。
/// </summary>
public sealed class KeycloakUserManagementTest : IClassFixture<WebApplicationFactoryFixture<Program>>, IDisposable
{
    private const string InitialPassword = "initial-password";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly WebApplicationFactoryFixture<Program> _factory;
    private readonly HttpClient _client;
    private readonly string _username = $"managed-{Guid.NewGuid():N}";

    public KeycloakUserManagementTest(WebApplicationFactoryFixture<Program> factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public void Dispose() => _client.Dispose();

    [Fact]
    public async Task ユーザーを作成して取得できる()
    {
        var userId = await CreateUserAsync();

        var user = await FetchUserAsync();
        Assert.Equal(userId, user.Id);
        Assert.Equal("Taro", user.FirstName);
        Assert.Equal(HttpStatusCode.OK, await LoginAsync(InitialPassword));
    }

    [Fact]
    public async Task ユーザー情報を更新できる()
    {
        var userId = await CreateUserAsync();

        await SendOkAsync(HttpMethod.Put, "UpdateUser", new { userId, firstName = "Jiro", lastName = "Yamada", email = $"{_username}@example.com" });
        Assert.Equal("Jiro", (await FetchUserAsync()).FirstName);

        await SendOkAsync(HttpMethod.Put, "UpdateUserByUsername", new { username = _username, firstName = "Saburo", lastName = "Yamada", email = $"{_username}@example.com" });
        Assert.Equal("Saburo", (await FetchUserAsync()).FirstName);
    }

    [Fact]
    public async Task パスワードを変更すると新しいパスワードだけでログインできる()
    {
        var userId = await CreateUserAsync();

        await SendOkAsync(HttpMethod.Put, "ChangePassword", new { userId, password = "second-password" });
        Assert.Equal(HttpStatusCode.BadRequest, await LoginAsync(InitialPassword));
        Assert.Equal(HttpStatusCode.OK, await LoginAsync("second-password"));

        await SendOkAsync(HttpMethod.Put, "ChangePasswordByUsername", new { username = _username, password = "third-password" });
        Assert.Equal(HttpStatusCode.OK, await LoginAsync("third-password"));
    }

    [Fact]
    public async Task ユーザーのロールを取得できる()
    {
        var userId = await CreateUserAsync();

        var response = await SendOkAsync(HttpMethod.Get, $"FetchUserRoleMappings?userId={userId}");

        var roles = await response.Content.ReadFromJsonAsync<List<FetchRoleResponse>>(JsonOptions, TestContext.Current.CancellationToken);
        Assert.Contains(roles!, r => r.Name == "default-roles-test");
    }

    [Fact]
    public async Task ユーザーを削除できる()
    {
        var userId = await CreateUserAsync();
        await SendOkAsync(HttpMethod.Delete, $"DeleteUser/{userId}");
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, $"FetchUser?username={_username}")).StatusCode);

        await CreateUserAsync();
        await SendOkAsync(HttpMethod.Delete, $"DeleteUserByUsername/{_username}");
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, $"FetchUser?username={_username}")).StatusCode);
    }

    [Fact]
    public async Task パスワードリセットのメール送信はKeycloakまで届く()
    {
        // テスト環境にはメールサーバーがないため、送信は Keycloak で失敗して 400 になる
        var userId = await CreateUserAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, "ResetPasswordByEmail", new { userId })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, "ResetPasswordByEmailByUsername", new { username = _username })).StatusCode);
    }

    [Fact]
    public async Task クライアントとクライアントロールを取得できる()
    {
        var userId = await CreateUserAsync();

        Assert.Contains("test-client", await ReadAsync("FetchClients"), StringComparison.Ordinal);
        using var client = JsonDocument.Parse(await ReadAsync("FetchClient?clientId=test-client"));
        var clientUuid = client.RootElement.GetProperty("id").GetString();
        Assert.Contains("\"admin\"", await ReadAsync($"FetchClientRoles?clientUuid={clientUuid}"), StringComparison.Ordinal);
        Assert.Equal("[]", await ReadAsync($"FetchUserClientRoles?userId={userId}&clientUuid={clientUuid}"));
    }

    [Fact]
    public async Task ロールを付与して剥奪できる()
    {
        var userId = await CreateUserAsync();
        var role = FindRole(await ReadAsync("FetchRoles"), "offline_access");
        var mappings = $"FetchUserRoleMappings?userId={userId}";

        await SendOkAsync(HttpMethod.Post, "AddUserRoleMapping", new { userId, addUserRoleMappingInputDetails = role });
        Assert.Contains("\"offline_access\"", await ReadAsync(mappings), StringComparison.Ordinal);
        await SendOkAsync(HttpMethod.Delete, "DeleteUserRoleMapping", new { userId, deleteUserRoleMappingInputDetails = role });
        Assert.DoesNotContain("\"offline_access\"", await ReadAsync(mappings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task クライアントロールを付与して剥奪できる()
    {
        var userId = await CreateUserAsync();
        using var client = JsonDocument.Parse(await ReadAsync("FetchClient?clientId=test-client"));
        var clientUuid = client.RootElement.GetProperty("id").GetString();
        var role = FindRole(await ReadAsync($"FetchClientRoles?clientUuid={clientUuid}"), "admin");
        var mappings = $"FetchUserClientRoles?userId={userId}&clientUuid={clientUuid}";

        await SendOkAsync(HttpMethod.Post, "AddUserClientRoleMappings", new { userId, clientUuid, addUserRoleMappingInputDetails = role });
        Assert.Contains("\"admin\"", await ReadAsync(mappings), StringComparison.Ordinal);
        await SendOkAsync(HttpMethod.Delete, "DeleteUserClientRoleMapping", new { userId, clientUuid, deleteUserRoleMappingInputDetails = role });
        Assert.Equal("[]", await ReadAsync(mappings));
    }

    private static object[] FindRole(string roles, string roleName)
    {
        using var document = JsonDocument.Parse(roles);
        var role = document.RootElement.EnumerateArray().Single(r => r.GetProperty("name").GetString() == roleName);
        return [new { roleId = role.GetProperty("id").GetString(), roleName }];
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../../master/users")]
    public async Task ユーザーIDで別のAPIを呼び出せない(string userId)
    {
        var response = await SendAsync(HttpMethod.Put, "UpdateUser", new { userId, firstName = "Taro" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<string> ReadAsync(string path) =>
        await (await SendOkAsync(HttpMethod.Get, path)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

    private async Task<string> CreateUserAsync()
    {
        var response = await SendOkAsync(HttpMethod.Post, "CreateUser", new
        {
            username = _username,
            firstName = "Taro",
            lastName = "Yamada",
            email = $"{_username}@example.com",
            password = InitialPassword,
        });
        var created = await response.Content.ReadFromJsonAsync<CreateUserResponse>(JsonOptions, TestContext.Current.CancellationToken);
        Assert.NotEmpty(created!.Id);
        return created.Id;
    }

    private async Task<FetchUserResponse> FetchUserAsync()
    {
        var response = await SendOkAsync(HttpMethod.Get, $"FetchUser?username={_username}");
        return (await response.Content.ReadFromJsonAsync<FetchUserResponse>(JsonOptions, TestContext.Current.CancellationToken))!;
    }

    private async Task<HttpResponseMessage> SendOkAsync(HttpMethod method, string path, object? body = null)
    {
        var response = await SendAsync(method, path, body);
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"{method} {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        return response;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, $"api/Keycloak/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetAdminTokenAsync());
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<string> GetAdminTokenAsync()
    {
        var response = await PostAuthAsync("admin", "admin");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, TestContext.Current.CancellationToken))!.AccessToken;
    }

    private async Task<HttpStatusCode> LoginAsync(string password) => (await PostAuthAsync(_username, password)).StatusCode;

    private Task<HttpResponseMessage> PostAuthAsync(string userName, string password) =>
        _client.PostAsJsonAsync("api/Token/Auth", new { userName, password }, JsonOptions, TestContext.Current.CancellationToken);
}
