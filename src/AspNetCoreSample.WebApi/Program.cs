using System.Collections.Concurrent;

using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi;
using AspNetCoreSample.WebApi.Endpoints;
using AspNetCoreSample.WebApi.Features.Employees;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkActuals;
using AspNetCoreSample.WebApi.Features.WorkSchedules;
using AspNetCoreSample.WebApi.Features.WorkTimes;
using AspNetCoreSample.WebApi.Hubs;
using AspNetCoreSample.WebApi.Logging;
using AspNetCoreSample.WebApi.OpenApiTransformers;
using AspNetCoreSample.WebApi.Options;
using AspNetCoreSample.WebApi.Resources;
using AspNetCoreSample.WebApi.Services.Keycloak.Admin;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;

using FluentValidation;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

using NLog;
using NLog.Web;

// NLogの設定を初期化
var logger = LogManager.Setup().LoadConfigurationFromAppSettings().GetCurrentClassLogger();
try
{
    logger.Log(NLog.LogLevel.Info, "Starting application");

    var builder = WebApplication.CreateBuilder(args);

    // NLogをロギングプロバイダーとして追加
    // builder.Logging.ClearProviders();
    builder.Host.UseNLog();

    // Add service defaults & Aspire components.
    builder.AddServiceDefaults();

    // Add services to the container.
    var connectionString = builder.Configuration.GetConnectionString("Default") ?? "";
    builder.Services.AddDbContext<SampleContext>(
        options => options.UseNpgsql(connectionString));

    builder.Services.AddHttpClient();

    var keycloakSection = builder.Configuration.GetSection(nameof(KeycloakOptions));
    builder.Services.Configure<KeycloakOptions>(keycloakSection);
    var keycloakOptions = keycloakSection.Get<KeycloakOptions>()!;

    builder.Services.AddScoped<DbAccessHandler>();

    builder.Services.AddSignalR();

    builder.Services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        }).AddJwtBearer(options =>
        {
            options.Authority = keycloakOptions.Authority;
            options.Audience = keycloakOptions.Audience;
            options.RequireHttpsMetadata = false;
            // Keycloak のユーザー名は preferred_username に入る。指定しないと Identity.Name が null になる
            options.TokenValidationParameters.NameClaimType = "preferred_username";
        });
    builder.Services.AddAuthorization();

    builder.Services.Configure<PolicyOptions>(builder.Configuration.GetSection(nameof(PolicyOptions)));
    var policyCache = new ConcurrentDictionary<string, AuthorizationPolicy>();
    builder.Services.AddSingleton(policyCache);
    builder.Services.AddSingleton<IAuthorizationPolicyProvider, CustomAuthorizationPolicyProvider>();
    builder.Services.AddSingleton<PolicyService>();

    builder.Services.AddValidatorsFromAssemblyContaining<TokenRequestValidator>();

    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddScoped<EmployeeScopeResolver>();
    builder.Services.AddScoped<EmployeeScopeGuard>();
    builder.Services.AddScoped<EmployeeWorkLock>();
    builder.Services.AddEmployees();
    builder.Services.AddWorkSchedules();
    builder.Services.AddWorkActuals();

    var corsSection = builder.Configuration.GetSection(CorsOptions.Position).Get<CorsOptions>()!;

    builder.Services.AddCors(options => // Add this line
    {
        options.AddDefaultPolicy(builder =>
        {
            builder.WithOrigins("http://localhost:5173")
                   .AllowAnyHeader()
                   .AllowAnyMethod();

            builder.WithOrigins("https://localhost:7079")
                   .AllowCredentials()
                   .AllowAnyHeader()
                   .AllowAnyMethod();

            builder.WithOrigins("http://localhost:3000")
                   .AllowCredentials()
                   .AllowAnyHeader()
                   .AllowAnyMethod();

            builder.WithOrigins(corsSection.MvcUrl).AllowAnyHeader().AllowAnyMethod();
        });
    });
    builder.Services.AddOpenApi("v1", options =>
    {
        options.AddDocumentTransformer<JwtSecuritySchemeTransformer>();
        options.AddOperationTransformer<JwtSecurityRequirementTransformer>();
        // OpenAPIでAccept-Languageを切り替える設定を追加
        options.AddOperationTransformer<AcceptLanguageHeaderParameter>();
        options.AddSchemaTransformer<WorkTimeSchemaTransformer>();
    });

    // Localizationを有効化
    // Query String、Cookie、Accept-Languageヘッダーで決める
    builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

    builder.Services.AddTransient<ITokenService, TokenService>();
    builder.Services.AddTransient<IKeycloakService, KeycloakService>();
    builder.Services.AddTransient<IUserDirectory, KeycloakUserDirectory>();
    builder.Services.AddSingleton<ISharedResource, SharedResource>();

    var app = builder.Build();

    // DIコンテナへのアクセスを設定
    ServiceProviderAccessor.Initialize(app.Services);

    // Configure the HTTP request pipeline.
    if (app.Environment.IsDevelopment())
    {
        // 従来と同じ URL（/swagger/v1/swagger.json）で OpenAPI 定義を公開する
        app.MapOpenApi("/swagger/{documentName}/swagger.json");
    }

    app.MapDefaultEndpoints();

    if (!app.Environment.IsDevelopment())
    {
        app.UseHttpsRedirection();
    }

    app.UseCors(); // Add this line

    app.UseAuthentication();
    app.UseAuthorization();

    app.UseRequestLocalization(options =>
    {
        //サポートするカルチャの設定
        string[] supportedCultures = ["ja", "en"];

        options
            .AddSupportedCultures(supportedCultures)
            .AddSupportedUICultures(supportedCultures)
            .SetDefaultCulture(supportedCultures[0]);
    });

    app.Use(async (context, next) =>
    {
        var userName = context.User?.Identity?.IsAuthenticated == true
            ? context.User.FindFirst("preferred_username")?.Value ?? "Unknown"
            : "Anonymous";

        // IPアドレス取得（X-Forwarded-For 対応）
        var ip = context.Connection.RemoteIpAddress?.ToString();

        // プロキシ経由の場合、ヘッダーを見る（必要に応じて）
        if (context.Request.Headers.TryGetValue("X-Forwarded-For", out Microsoft.Extensions.Primitives.StringValues value))
        {
            ip = value.FirstOrDefault();
        }

        using (ScopeContext.PushProperty("UserName", userName))
        {
            using (ScopeContext.PushProperty("Ip", ip))
            {
                await next.Invoke();
            }
        }
    });

    // Minimal API エンドポイント（登録は Endpoints/EndpointExtensions.cs に集約）
    app.MapAllEndpoints();

    app.MapHub<QrCodeHub>("/qrcodeHub");

    app.Run();
}
catch (Exception ex)
{
    // NLogで例外をログに記録
    logger.Error(ex, "Application stopped because of exception");
    throw;
}
finally
{
    logger.Log(NLog.LogLevel.Info, "Shutdown application");
    // NLogを適切にシャットダウン
    LogManager.Shutdown();
}

/// <summary>
/// Testプロジェクトから参照するためTop Level Statementをpublicにする
/// </summary>
public partial class Program { }
