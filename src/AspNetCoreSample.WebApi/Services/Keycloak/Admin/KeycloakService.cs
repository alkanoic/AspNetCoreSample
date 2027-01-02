
using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text;
using System.Text.Json;

using AspNetCoreSample.WebApi.Models.Keycloak;
using AspNetCoreSample.WebApi.Options;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;

using Microsoft.Extensions.Options;

namespace AspNetCoreSample.WebApi.Services.Keycloak.Admin;

public interface IKeycloakService
{
    ValueTask<FetchUserResponse> FetchUserAsync(FetchUserRequest fetchUserRequest, CancellationToken ct = default);
    ValueTask<FetchUserResponse?> FindUserAsync(FetchUserRequest fetchUserRequest, CancellationToken ct = default);
    ValueTask<CreateUserResponse> CreateUserAsync(CreateUserRequest createUserRequest, CancellationToken ct = default);
    ValueTask UpdateUserAsync(string userId, UpdateUserRequest updateUserRequest, CancellationToken ct = default);
    ValueTask UpdateUserByUsernameAsync(string username, UpdateUserRequest updateUserRequest, CancellationToken ct = default);
    ValueTask ChangePasswordAsync(string userId, ChangePasswordRequest changePasswordRequest, CancellationToken ct = default);
    ValueTask ChangePasswordByUsernameAsync(string username, ChangePasswordRequest changePasswordRequest, CancellationToken ct = default);
    ValueTask ResetPasswordByEmailAsync(string userId, CancellationToken ct = default);
    ValueTask ResetPasswordByEmailByUsernameAsync(string username, CancellationToken ct = default);
    ValueTask DeleteUserAsync(string userId, CancellationToken ct = default);
    ValueTask DeleteUserByUsernameAsync(string username, CancellationToken ct = default);
    ValueTask<List<FetchRoleResponse>> FetchRolesAsync(CancellationToken ct = default);
    ValueTask<List<FetchRoleResponse>> FetchUserRoleMappingsAsync(FetchUserRoleMappingsRequest fetchUserRoleMappingsRequest, CancellationToken ct = default);
    ValueTask AddUserRoleMappingAsync(string userId, List<AddUserRoleMappingsRequest> addUserRoleMappingsRequest, CancellationToken ct = default);
    ValueTask DeleteUserRoleMappingAsync(string userId, List<DeleteUserRoleMappingsRequest> deleteUserRoleMappingsRequest, CancellationToken ct = default);
    ValueTask<List<KeycloakClientResponse>> FetchClientsAsync(CancellationToken ct = default);
    ValueTask<KeycloakClientResponse> FetchClientAsync(FetchClientRequest fetchClientRequest, CancellationToken ct = default);
    ValueTask<List<FetchRoleResponse>> FetchClientRolesAsync(FetchClientRolesRequest fetchClientRolesRequest, CancellationToken ct = default);
    ValueTask<List<FetchRoleResponse>> FetchUserClientRolesAsync(FetchUserClientRolesRequest fetchUserClientRolesRequest, CancellationToken ct = default);
    ValueTask AddUserClientRoleMappingAsync(string userId, string clientUuid, List<AddUserRoleMappingsRequest> addUserClientRoleMappingRequest, CancellationToken ct = default);
    ValueTask DeleteUserClientRoleMappingAsync(string userId, string clientUuid, List<DeleteUserRoleMappingsRequest> deleteUserClientRoleMappingRequest, CancellationToken ct = default);
}

public class KeycloakService : IKeycloakService
{
    private readonly HttpClient _httpClient;
    private readonly KeycloakOptions _keycloakOptions;
    private readonly JsonSerializerOptions _jsonTokenSerializerOptions;
    private readonly JsonSerializerOptions _jsonSerializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

    public KeycloakService(HttpClient httpClient, IOptionsSnapshot<KeycloakOptions> keycloakOptions)
    {
        _httpClient = httpClient;
        _keycloakOptions = keycloakOptions.Value;
        _httpClient.BaseAddress = new Uri(_keycloakOptions.AdminBaseAddress);
        _jsonTokenSerializerOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        };
    }

    /// <summary>
    /// Keycloak の Admin API の認証情報。Options の管理者で代理アクセスする。
    /// Admin API は、ログイン用クライアントが発行した利用者のトークンを受け付けない（Keycloak 26.8 で確認）ため、
    /// 呼び出し元の権限はエンドポイントのポリシーで確認すること。
    /// </summary>
    private async ValueTask<AuthenticationHeaderValue> AdminAuthorizationAsync(CancellationToken ct) =>
        new("Bearer", (await AdminAccessToken(ct)).AccessToken);

    /// <summary>
    /// URL のパスに埋め込む値をエスケープする。管理者の権限で別の API を呼ばせないよう、"." と ".." は拒否する。
    /// </summary>
    private static string Segment(string value) =>
        value is "." or ".." ? throw new InvalidDataException("invalid path segment") : Uri.EscapeDataString(value);

    /// <summary>
    /// Options の管理者でログインする
    /// </summary>
    private async ValueTask<TokenResponse> AdminAccessToken(CancellationToken ct = default)
    {
        var parameters = new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = "admin-cli",
            ["username"] = _keycloakOptions.AdminUserName,
            ["password"] = _keycloakOptions.AdminPassword
        };

        var encodedContent = new FormUrlEncodedContent(parameters);
        var response = await _httpClient.PostAsync(_keycloakOptions.AdminTokenEndpoint, encodedContent, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException("authenticate fail response");
        }
        var content = await response.Content.ReadAsStringAsync(ct);
        var tokenResponse = JsonSerializer.Deserialize<TokenResponse>(content, _jsonTokenSerializerOptions);
        if (tokenResponse == null) throw new InvalidDataException("authenticate fail response");
        return tokenResponse;
    }

    /// <summary>
    /// ユーザー名からユーザー情報を取得する
    /// ユーザー名は完全一致で取得
    /// </summary>
    public async ValueTask<FetchUserResponse> FetchUserAsync(FetchUserRequest fetchUserRequest, CancellationToken ct = default) =>
        await FindUserAsync(fetchUserRequest, ct) ?? throw new InvalidDataException($"fetch user fail no content");

    /// <summary>
    /// ユーザー名からユーザー情報を取得する。いなければ null
    /// ユーザー名は完全一致で取得（大文字と小文字は区別しない）
    /// </summary>
    public async ValueTask<FetchUserResponse?> FindUserAsync(FetchUserRequest fetchUserRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users?exact=true&username={Uri.EscapeDataString(fetchUserRequest.Username)}");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);

        var response = await _httpClient.SendAsync(request, ct);
        var content = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"fetch user fail response detail:{content}");
        }
        return JsonSerializer.Deserialize<List<FetchUserResponse>>(content, _jsonSerializerOptions)?.FirstOrDefault();
    }

    /// <summary>
    /// ユーザーを作成する
    /// </summary>
    public async ValueTask<CreateUserResponse> CreateUserAsync(CreateUserRequest createUserRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);
        request.Content = new StringContent(JsonSerializer.Serialize(createUserRequest, createUserRequest.GetType(), _jsonSerializerOptions), Encoding.UTF8, MediaTypeNames.Application.Json);

        var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidDataException($"create user fail response detail:{content}");
        }
        var segments = response.Headers.Location?.LocalPath.Split('/');
        return new CreateUserResponse() { Id = segments?[segments.Length - 1] ?? "" };
    }

    /// <summary>
    /// ユーザー情報を更新する
    /// </summary>
    public async ValueTask UpdateUserAsync(string userId, UpdateUserRequest updateUserRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users/{Segment(userId)}");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);
        request.Content = new StringContent(JsonSerializer.Serialize(updateUserRequest, updateUserRequest.GetType(), _jsonSerializerOptions), Encoding.UTF8, MediaTypeNames.Application.Json);

        var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidDataException($"update user fail response detail:{content}");
        }
    }

    /// <summary>
    /// ユーザー名でユーザー情報を更新
    /// </summary>
    public async ValueTask UpdateUserByUsernameAsync(string username, UpdateUserRequest updateUserRequest, CancellationToken ct = default)
    {
        var fetchUserResponse = await FetchUserAsync(new FetchUserRequest() { Username = username }, ct);
        await UpdateUserAsync(fetchUserResponse.Id, updateUserRequest, ct);
    }

    /// <summary>
    /// ユーザーのパスワード変更
    /// </summary>
    public async ValueTask ChangePasswordAsync(string userId, ChangePasswordRequest changePasswordRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users/{Segment(userId)}/reset-password");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);
        request.Content = new StringContent(JsonSerializer.Serialize(changePasswordRequest.Credential, changePasswordRequest.Credential.GetType(), _jsonSerializerOptions), Encoding.UTF8, MediaTypeNames.Application.Json);

        var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidDataException($"change password fail response detail:{content}");
        }
    }

    /// <summary>
    /// ユーザー名でユーザーのパスワード変更
    /// </summary>
    public async ValueTask ChangePasswordByUsernameAsync(string username, ChangePasswordRequest changePasswordRequest, CancellationToken ct = default)
    {
        var fetchUserResponse = await FetchUserAsync(new FetchUserRequest() { Username = username }, ct);
        await ChangePasswordAsync(fetchUserResponse.Id, changePasswordRequest, ct);
    }

    public async ValueTask ResetPasswordByEmailAsync(string userId, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users/{Segment(userId)}/reset-password-email");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);

        var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidDataException($"reset password email fail response detail:{content}");
        }
    }

    public async ValueTask ResetPasswordByEmailByUsernameAsync(string username, CancellationToken ct = default)
    {
        var fetchUserResponse = await FetchUserAsync(new FetchUserRequest() { Username = username }, ct);
        await ResetPasswordByEmailAsync(fetchUserResponse.Id, ct);
    }

    public async ValueTask DeleteUserAsync(string userId, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users/{Segment(userId)}");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);

        var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidDataException($"delete user fail response detail:{content}");
        }
    }

    public async ValueTask DeleteUserByUsernameAsync(string username, CancellationToken ct = default)
    {
        var fetchUserResponse = await FetchUserAsync(new FetchUserRequest() { Username = username }, ct);
        await DeleteUserAsync(fetchUserResponse.Id, ct);
    }

    public async ValueTask<List<FetchRoleResponse>> FetchRolesAsync(CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/roles");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);

        var response = await _httpClient.SendAsync(request, ct);
        var content = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"fetch roles fail response detail:{content}");
        }
        var result = JsonSerializer.Deserialize<List<FetchRoleResponse>>(content, _jsonSerializerOptions);
        if (result is null)
        {
            throw new InvalidCastException("fetch roles fail no content");
        }
        return result;
    }

    public async ValueTask<List<FetchRoleResponse>> FetchUserRoleMappingsAsync(FetchUserRoleMappingsRequest fetchUserRoleMappingsRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users/{Segment(fetchUserRoleMappingsRequest.UserId)}/role-mappings/realm");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);

        var response = await _httpClient.SendAsync(request, ct);
        var content = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"fetch user roles fail response detail:{content}");
        }
        var result = JsonSerializer.Deserialize<List<FetchRoleResponse>>(content, _jsonSerializerOptions);
        if (result is null)
        {
            throw new InvalidCastException("fetch user roles fail no content");
        }
        return result;
    }

    public async ValueTask AddUserRoleMappingAsync(string userId, List<AddUserRoleMappingsRequest> addUserRoleMappingsRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users/{Segment(userId)}/role-mappings/realm");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);
        request.Content = new StringContent(JsonSerializer.Serialize(addUserRoleMappingsRequest, addUserRoleMappingsRequest.GetType(), _jsonSerializerOptions), Encoding.UTF8, MediaTypeNames.Application.Json);

        var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidDataException($"add user role mapping fail response detail:{content}");
        }
    }

    public async ValueTask DeleteUserRoleMappingAsync(string userId, List<DeleteUserRoleMappingsRequest> deleteUserRoleMappingsRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users/{Segment(userId)}/role-mappings/realm");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);
        request.Content = new StringContent(JsonSerializer.Serialize(deleteUserRoleMappingsRequest, deleteUserRoleMappingsRequest.GetType(), _jsonSerializerOptions), Encoding.UTF8, MediaTypeNames.Application.Json);

        var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidDataException($"delete user role mapping fail response detail:{content}");
        }
    }

    public async ValueTask<List<KeycloakClientResponse>> FetchClientsAsync(CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/clients");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);

        var response = await _httpClient.SendAsync(request, ct);
        var content = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"fetch clients fail response detail:{content}");
        }
        var results = JsonSerializer.Deserialize<List<KeycloakClientResponse>>(content, _jsonSerializerOptions);
        if (results is null)
        {
            throw new InvalidCastException("fetch keycloak client fail no content");
        }
        return results;
    }

    public async ValueTask<KeycloakClientResponse> FetchClientAsync(FetchClientRequest fetchClientRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/clients?clientId={Uri.EscapeDataString(fetchClientRequest.ClientId)}");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);

        var response = await _httpClient.SendAsync(request, ct);
        var content = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"fetch client fail response detail:{content}");
        }
        var results = JsonSerializer.Deserialize<List<KeycloakClientResponse>>(content, _jsonSerializerOptions);
        if (results is null || results.Count == 0)
        {
            throw new InvalidCastException("fetch keycloak client fail no content");
        }
        return results.First();
    }

    public async ValueTask<List<FetchRoleResponse>> FetchClientRolesAsync(FetchClientRolesRequest fetchClientRolesRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/clients/{Segment(fetchClientRolesRequest.ClientUuid)}/roles");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);

        var response = await _httpClient.SendAsync(request, ct);
        var content = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"fetch client fail response detail:{content}");
        }
        var results = JsonSerializer.Deserialize<List<FetchRoleResponse>>(content, _jsonSerializerOptions);
        if (results is null)
        {
            throw new InvalidCastException("fetch keycloak client fail no content");
        }
        return results;
    }

    public async ValueTask<List<FetchRoleResponse>> FetchUserClientRolesAsync(FetchUserClientRolesRequest fetchUserClientRolesRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users/{Segment(fetchUserClientRolesRequest.UserId)}/role-mappings/clients/{Segment(fetchUserClientRolesRequest.ClientUuid)}");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);

        var response = await _httpClient.SendAsync(request, ct);
        var content = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"fetch client fail response detail:{content}");
        }
        var results = JsonSerializer.Deserialize<List<FetchRoleResponse>>(content, _jsonSerializerOptions);
        if (results is null)
        {
            throw new InvalidCastException("fetch keycloak client fail no content");
        }
        return results;
    }

    public async ValueTask AddUserClientRoleMappingAsync(string userId, string clientUuid, List<AddUserRoleMappingsRequest> addUserClientRoleMappingRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users/{Segment(userId)}/role-mappings/clients/{Segment(clientUuid)}");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);
        request.Content = new StringContent(JsonSerializer.Serialize(addUserClientRoleMappingRequest, addUserClientRoleMappingRequest.GetType(), _jsonSerializerOptions), Encoding.UTF8, MediaTypeNames.Application.Json);

        var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidDataException($"add user role mapping fail response detail:{content}");
        }
    }

    public async ValueTask DeleteUserClientRoleMappingAsync(string userId, string clientUuid, List<DeleteUserRoleMappingsRequest> deleteUserClientRoleMappingRequest, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, $"{_httpClient.BaseAddress}admin/realms/{_keycloakOptions.TargetRealmName}/users/{Segment(userId)}/role-mappings/clients/{Segment(clientUuid)}");
        request.Headers.Authorization = await AdminAuthorizationAsync(ct);
        request.Content = new StringContent(JsonSerializer.Serialize(deleteUserClientRoleMappingRequest, deleteUserClientRoleMappingRequest.GetType(), _jsonSerializerOptions), Encoding.UTF8, MediaTypeNames.Application.Json);

        var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidDataException($"add user role mapping fail response detail:{content}");
        }
    }
}
