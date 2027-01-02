using AspNetCoreSample.WebApi.Endpoints;
using AspNetCoreSample.WebApi.Models.Keycloak;
using AspNetCoreSample.WebApi.Options;
using AspNetCoreSample.WebApi.Services.Keycloak.Admin;

using FluentValidation;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCoreSample.WebApi.Test.KeycloakEndpointsTest;

/// <summary>
/// 匿名で呼べる CreateUserAdmin を、設定で無効にできることの検査。登録されるエンドポイントだけを見るため、コンテナは使わない。
/// </summary>
public sealed class CreateUserAdminOptionTest
{
    private const string Name = "Keycloak_CreateUserAdmin";

    [Theory]
    [InlineData(null)]
    [InlineData("true")]
    public async Task 設定がないときと有効なときは登録する(string? value)
    {
        Assert.Contains(Name, await EndpointNamesAsync(value));
    }

    [Fact]
    public async Task 無効にするとCreateUserAdminだけを登録しない()
    {
        var enabled = await EndpointNamesAsync("true");

        Assert.Equal(enabled.Where(n => n != Name), await EndpointNamesAsync("false"));
    }

    private static async Task<List<string?>> EndpointNamesAsync(string? value)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        if (value is not null)
        {
            builder.Configuration["KeycloakOptions:EnableCreateUserAdmin"] = value;
        }

        builder.WebHost.UseKestrelCore();
        builder.Services.AddRouting();
        builder.Services.Configure<KeycloakOptions>(builder.Configuration.GetSection(nameof(KeycloakOptions)));
        builder.Services.AddValidatorsFromAssemblyContaining<CreateUserInputValidator>();
        builder.Services.AddTransient<IKeycloakService, KeycloakService>();
        await using var app = builder.Build();
        app.MapKeycloakEndpoints();

        return ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints)
            .Select(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName)
            .ToList();
    }
}
