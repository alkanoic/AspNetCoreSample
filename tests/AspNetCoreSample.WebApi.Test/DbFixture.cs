using System.Data.Common;

using DotNet.Testcontainers.Builders;

using Npgsql;

using Testcontainers.PostgreSql;

namespace AspNetCoreSample.WebApi.Test;

public sealed class DbFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgresqlContainer;

    public DbFixture()
    {
        _postgresqlContainer = new PostgreSqlBuilder("postgres:latest")
            .WithResourceMapping(DirectoryPath.Of("migrate"), DirectoryPath.Of("/docker-entrypoint-initdb.d"))
            .WithEnvironment("TZ", "Asia/Tokyo")
            .WithEnvironment("POSTGRES_INITDB_ARGS", "--encoding=UTF-8")
            .Build();
    }

    public string DbConnectionString => _postgresqlContainer.GetConnectionString();

    public DbConnection DbConnection => new NpgsqlConnection(DbConnectionString);

    async ValueTask IAsyncLifetime.InitializeAsync()
    {
        await _postgresqlContainer.StartAsync();
    }

    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        await _postgresqlContainer.DisposeAsync();
    }
}
