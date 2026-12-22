using DotNet.Testcontainers.Builders;

using Testcontainers.Keycloak;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

[assembly: AssemblyFixture(typeof(AspNetCoreSample.WebApi.Test.KeycloakFixture))]

namespace AspNetCoreSample.WebApi.Test;

/// <summary>
/// テスト全体で共有する Keycloak。起動が重いため、テストクラスごとには起動しない。
/// Keycloak を使わないテストだけを実行したときに起動を待たないよう、最初に必要になった時点で起動する。
/// 共有するため、テストで realm の既存ユーザーやロールを変更しないこと（必要なら専用のユーザーを作る）。
/// </summary>
public sealed class KeycloakFixture : IAsyncDisposable
{
    private readonly Lazy<Task> _start;
    private readonly IContainer _keycloakContainer;
    private const int KeycloakPort = 8080;
    private const int KeycloakHealthPort = 9000;

    public KeycloakFixture()
    {
        _keycloakContainer = new ContainerBuilder("quay.io/keycloak/keycloak:latest")
            .WithResourceMapping(FilePath.Of("Test-realm.json"), DirectoryPath.Of("/opt/keycloak/data/import/"))
            .WithEnvironment("TZ", "Asia/Tokyo")
            .WithEnvironment("LANG", "ja_JP.UTF-8")
            .WithEnvironment("KC_HEALTH_ENABLED", "true")
            .WithEnvironment("KEYCLOAK_ADMIN", "admin")
            .WithEnvironment("KEYCLOAK_ADMIN_PASSWORD", "passwd")
            .WithPortBinding(KeycloakPort, true)
            .WithPortBinding(KeycloakHealthPort, true)
            .WithCommand("start-dev")
            .WithCommand("--import-realm")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
                request.ForPath("/health/ready").ForPort(KeycloakHealthPort)))
            .Build();
        _start = new Lazy<Task>(() => _keycloakContainer.StartAsync());
    }

    public string BaseAddress => new UriBuilder(Uri.UriSchemeHttp, _keycloakContainer.Hostname, _keycloakContainer.GetMappedPublicPort(KeycloakBuilder.KeycloakPort)).ToString();

    /// <summary>起動していなければ起動し、使える状態になるまで待つ。</summary>
    public Task EnsureStartedAsync() => _start.Value;

    public async ValueTask DisposeAsync()
    {
        await _keycloakContainer.DisposeAsync();
    }
}
