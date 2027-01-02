using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.Mvc.Controllers;
using AspNetCoreSample.Mvc.Logging;
using AspNetCoreSample.Mvc.Models;
using AspNetCoreSample.Mvc.Options;

using FluentValidation;
using FluentValidation.AspNetCore;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

using NLog;
using NLog.Web;

using WebPush;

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
    builder.Services.AddControllersWithViews();
    var connectionString = builder.Configuration.GetConnectionString("Default") ?? "";
    builder.Services.AddDbContext<SampleContext>(
        options => options.UseNpgsql(connectionString));

    builder.Services.AddFluentValidationClientsideAdapters();

    builder.Services.AddValidatorsFromAssemblyContaining<FluentViewModel>();

    builder.Services.AddHttpClient();

    // MyComponent から WebApi を呼び出すためのクライアントを登録する
    builder.Services.AddHttpClient(AspNetCoreSample.Mvc.Components.MyComponent.HttpClientName, client =>
        {
            var webApiOption = builder.Configuration.GetSection(WebApiOption.Position).Get<WebApiOption>()!;
            client.BaseAddress = new Uri($"{webApiOption.WebApiBaseUrl}/api/");
            client.DefaultRequestHeaders.Accept.Clear();
            client.DefaultRequestHeaders.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));
        }).ConfigurePrimaryHttpMessageHandler(() =>
        {
            var handler = new HttpClientHandler();
            if (builder.Environment.IsDevelopment())
            {
                // 開発環境のローカル WebApi は自己署名証明書のため、検証を無効化する
                handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
            }

            return handler;
        });

    var keycloakOptions = builder.Configuration.GetSection(KeycloakOptions.Position).Get<KeycloakOptions>()
                          ?? new KeycloakOptions();
    builder.Services.Configure<KeycloakOptions>(builder.Configuration.GetSection(KeycloakOptions.Position));
    var consumerKeycloakOptions = builder.Configuration.GetSection(ConsumerKeycloakOptions.Position).Get<ConsumerKeycloakOptions>()
                                  ?? new ConsumerKeycloakOptions();
    builder.Services.Configure<ConsumerKeycloakOptions>(builder.Configuration.GetSection(ConsumerKeycloakOptions.Position));
    var authentication = builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    }).AddCookie("Cookies")
      .AddOpenIdConnect(options =>
      {
          options.Authority = keycloakOptions.Authority;
          options.MetadataAddress = keycloakOptions.MetadataAddress;
          options.ClientId = keycloakOptions.ClientId;
          options.ClientSecret = keycloakOptions.ClientSecret;
          options.Scope.Add("openid");
          options.Scope.Add("profile");
          options.ResponseType = OpenIdConnectResponseType.Code;
          //   options.SaveTokens = true;
          //   options.GetClaimsFromUserInfoEndpoint = true;
          //   options.TokenValidationParameters = new TokenValidationParameters
          //   {
          //       NameClaimType = "name",
          //       RoleClaimType = "role"
          //   };
          // 開発のためHttpを許可する
          options.RequireHttpsMetadata = false;
          options.Events.OnRemoteFailure = RedirectHomeOnCorrelationFailure;
      })
      // 一般利用者向け（BtoC）のサンプル。利用者もログインの状態も、社内向けとは分ける
      .AddCookie(ConsumerController.CookieScheme, options =>
      {
          // 接続先がない環境では、ログインが必要なページを開いても、使えないことを示すトップに戻す
          options.LoginPath = "/Consumer";
          options.ForwardChallenge = consumerKeycloakOptions.IsConfigured ? ConsumerController.OidcScheme : null;
      });
    // 接続先が空のまま登録すると、ほかのページも含めてすべての要求がエラーになる
    if (consumerKeycloakOptions.IsConfigured)
    {
        authentication.AddOpenIdConnect(ConsumerController.OidcScheme, options =>
        {
            options.SignInScheme = ConsumerController.CookieScheme;
            options.Authority = consumerKeycloakOptions.Authority;
            options.ClientId = consumerKeycloakOptions.ClientId;
            options.ClientSecret = consumerKeycloakOptions.ClientSecret;
            options.ResponseType = OpenIdConnectResponseType.Code;
            options.Scope.Add("email");
            options.CallbackPath = "/signin-oidc-consumer";
            options.SignedOutCallbackPath = "/signout-callback-oidc-consumer";
            options.RemoteSignOutPath = "/signout-oidc-consumer";
            // ログアウトのときに、Keycloak に ID トークンを渡すため
            options.SaveTokens = true;
            options.MapInboundClaims = false;
            options.TokenValidationParameters.NameClaimType = "name";
            // 開発のためHttpを許可する
            options.RequireHttpsMetadata = false;
            options.Events.OnRemoteFailure = RedirectHomeOnCorrelationFailure;
        });
    }

    builder.Services.AddAuthorization();

    var vapidSection = builder.Configuration.GetSection(AspNetCoreSample.Mvc.Options.VapidOption.Position);
    var vapidOption = vapidSection.Get<AspNetCoreSample.Mvc.Options.VapidOption>() ?? new AspNetCoreSample.Mvc.Options.VapidOption();
    if (string.IsNullOrEmpty(vapidOption.PublicKey) || string.IsNullOrEmpty(vapidOption.PrivateKey))
    {
        var vapidKeys = VapidHelper.GenerateVapidKeys();
        vapidOption.PublicKey = vapidKeys.PublicKey;
        vapidOption.PrivateKey = vapidKeys.PrivateKey;
    }

    builder.Services.AddSingleton(vapidOption);

    builder.Services.Configure<WebApiOption>(builder.Configuration.GetSection(WebApiOption.Position));
    builder.Services.Configure<JavaScriptOptions>(builder.Configuration.GetSection(nameof(JavaScriptOptions)));

    builder.Services.AddWebOptimizer(pipeline =>
    {
        pipeline.MinifyJsFiles("js/**/*.js");
        pipeline.MinifyCssFiles("css/**/*.css");
    });

    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = builder.Configuration.GetConnectionString("Redis");
        options.InstanceName = "SampleInstance";
    });

    builder.Services.AddSession(options =>
    {
        // セッションの有効期限を設定
        options.IdleTimeout = TimeSpan.FromSeconds(20);
    });

    var app = builder.Build();

    // DIコンテナへのアクセスを設定
    ServiceProviderAccessor.Initialize(app.Services);

    // Configure the HTTP request pipeline.
    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Home/Error");
        // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
        app.UseHsts();
        app.UseWebOptimizer();
    }

    app.MapDefaultEndpoints();

    // app.UseHttpsRedirection();
    app.UseStaticFiles();
    app.UseSession();

    app.UseRouting();

    app.UseAuthentication();
    app.UseAuthorization();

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

    app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}");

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

static Task RedirectHomeOnCorrelationFailure(RemoteFailureContext context)
{
    // ブラウザバック等で signin-oidc に再アクセスした際の Correlation failed は
    // 既知の無害な事象のため、エラー画面ではなくホームへリダイレクトする
    if (context.Failure is Exception ex
        && ex.Message.Contains("Correlation failed", StringComparison.Ordinal))
    {
        context.Response.Redirect("/");
        context.HandleResponse();
    }

    // それ以外の認証失敗は既定のエラー処理に委ねる
    return Task.CompletedTask;
}

public partial class Program { }
