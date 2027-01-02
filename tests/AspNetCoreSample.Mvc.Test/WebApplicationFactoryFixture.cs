using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

using Npgsql;

using Testcontainers.Keycloak;
using Testcontainers.PostgreSql;

namespace AspNetCoreSample.Mvc.Test;

public class WebApplicationFactoryFixture<TEntryPoint> : WebApplicationFactory<TEntryPoint>, IAsyncLifetime
    where TEntryPoint : class
{
    private readonly PostgreSqlContainer _postgresqlContainer;
    private readonly INetwork _network;
    private readonly IContainer _mailpitContainer;
    private readonly IContainer _keycloakContainer;
    private const int MailpitPort = 8025;
    private IHost? _kestrelHost;
    private bool _disposed;

    public WebApplicationFactoryFixture()
    {
        _postgresqlContainer = new PostgreSqlBuilder("postgres:latest")
            .WithResourceMapping(DirectoryPath.Of("migrate"), DirectoryPath.Of("/docker-entrypoint-initdb.d"))
            .WithEnvironment("TZ", "Asia/Tokyo")
            .WithEnvironment("POSTGRES_INITDB_ARGS", "--encoding=UTF-8")
            .Build();

        // Keycloak が送る確認メールを受け取る
        _network = new NetworkBuilder().Build();
        _mailpitContainer = new ContainerBuilder("axllent/mailpit:latest")
            .WithNetwork(_network)
            .WithNetworkAliases("mailpit")
            .WithPortBinding(MailpitPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPath("/readyz").ForPort(MailpitPort)))
            .Build();

        _keycloakContainer = new ContainerBuilder("quay.io/keycloak/keycloak:latest")
            .WithNetwork(_network)
            .WithResourceMapping(FilePath.Of("Test-realm.json"), DirectoryPath.Of("/opt/keycloak/data/import/"))
            .WithResourceMapping(ConsumerRealm(), FilePath.Of("/opt/keycloak/data/import/Consumer-realm.json"))
            .WithEnvironment("TZ", "Asia/Tokyo")
            .WithEnvironment("LANG", "ja_JP.UTF-8")
            .WithEnvironment("KC_HEALTH_ENABLED", "true")
            .WithEnvironment("KEYCLOAK_ADMIN", "admin")
            .WithEnvironment("KEYCLOAK_ADMIN_PASSWORD", "passwd")
            .WithPortBinding(KeycloakBuilder.KeycloakPort, true)
            .WithPortBinding(KeycloakBuilder.KeycloakHealthPort, true)
            .WithCommand("start-dev")
            .WithCommand("--import-realm")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
                request.ForPath("/health/ready").ForPort(KeycloakBuilder.KeycloakHealthPort)))
            .Build();
    }

    public string DbConnectionString => _postgresqlContainer.GetConnectionString();

    public DbConnection DbConnection => new NpgsqlConnection(DbConnectionString);

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_mailpitContainer.StartAsync(), _keycloakContainer.StartAsync(), _postgresqlContainer.StartAsync());
    }

    public override async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);

        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_kestrelHost != null)
        {
            await _kestrelHost.StopAsync();
            _kestrelHost.Dispose();
        }

        await _keycloakContainer.DisposeAsync();
        await _mailpitContainer.DisposeAsync();
        await _network.DisposeAsync();
        await _postgresqlContainer.DisposeAsync();
        await base.DisposeAsync();
    }

    public string KeycloakBaseAddress => new UriBuilder(Uri.UriSchemeHttp, _keycloakContainer.Hostname, _keycloakContainer.GetMappedPublicPort(KeycloakBuilder.KeycloakPort)).ToString();

    public Uri MailpitBaseAddress => new UriBuilder(Uri.UriSchemeHttp, _mailpitContainer.Hostname, _mailpitContainer.GetMappedPublicPort(MailpitPort)).Uri;

    public string HostUrl { get; private set; } = "";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseUrls("https://127.0.0.1:0");

        builder.UseConfiguration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                {"ConnectionStrings:Default", DbConnectionString},
                {"KeycloakOptions:Authority", new Uri(new Uri(KeycloakBaseAddress), "/realms/Test").ToString()},
                {"KeycloakOptions:MetadataAddress", new Uri(new Uri(KeycloakBaseAddress), "/realms/Test/.well-known/openid-configuration").ToString()},
                {"ConsumerKeycloakOptions:Authority", new Uri(new Uri(KeycloakBaseAddress), "/realms/Consumer").ToString()},
            }).Build());

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDistributedCache>();
            services.AddDistributedMemoryCache();
            services.AddRazorComponents().AddInteractiveServerComponents();
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var dummyHost = builder.Build();

        builder.ConfigureWebHost(webHostBuilder => webHostBuilder.UseKestrel());
        _kestrelHost = builder.Build();
        _kestrelHost.Start();

        HostUrl = ResolveHostUrl(_kestrelHost);

        return dummyHost;
    }

    /// <summary>開発用の realm の定義を使う。テストのポートは起動するまで決まらないため、戻り先の URL の制限だけを外す。</summary>
    private static byte[] ConsumerRealm()
    {
        var realm = JsonNode.Parse(File.ReadAllText("Consumer-realm.json"))!;
        var client = realm["clients"]![0]!;
        client["redirectUris"] = new JsonArray("*");
        client["attributes"]!["post.logout.redirect.uris"] = "+";
        return JsonSerializer.SerializeToUtf8Bytes(realm);
    }

    private static string ResolveHostUrl(IHost host)
    {
        var addresses = host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>();
        var address = addresses?.Addresses.FirstOrDefault(a => a.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

        // ポート 0 の場合、バインド先の確定を待つ必要がある
        for (var i = 0; address == null && i < 50; i++)
        {
            Task.Delay(100).GetAwaiter().GetResult();
            address = addresses?.Addresses.FirstOrDefault(a => a.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
        }

        return address ?? throw new InvalidOperationException("Kestrel のバインド先アドレスを解決できませんでした。");
    }
}
