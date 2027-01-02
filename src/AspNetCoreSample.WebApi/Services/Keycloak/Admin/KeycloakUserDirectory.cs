using AspNetCoreSample.WebApi.Features.Employees;

namespace AspNetCoreSample.WebApi.Services.Keycloak.Admin;

/// <summary>
/// 従業員と結び付けるユーザーを Keycloak に問い合わせる。
/// </summary>
public sealed class KeycloakUserDirectory : IUserDirectory
{
    private readonly IKeycloakService _keycloak;

    public KeycloakUserDirectory(IKeycloakService keycloak)
    {
        _keycloak = keycloak;
    }

    public async Task<string?> FindUserNameAsync(string userName, CancellationToken cancellationToken) =>
        (await _keycloak.FindUserAsync(new FetchUserRequest { Username = userName }, cancellationToken))?.Username;
}
