using AspNetCoreSample.Mvc.Logging;
using AspNetCoreSample.Mvc.Options;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AspNetCoreSample.Mvc.Controllers;

/// <summary>
/// 一般利用者向け（BtoC）のサンプル。登録・メールの確認・ログインは Keycloak の画面に任せ、アプリではパスワードを扱わない。
/// ログインの状態は社内向けのサンプル（<see cref="AuthController"/>）と分ける。
/// </summary>
public class ConsumerController : Controller
{
    /// <summary>ログインの状態を持つ Cookie のスキーム</summary>
    public const string CookieScheme = "ConsumerCookies";

    /// <summary>Keycloak の realm Consumer に接続するスキーム</summary>
    public const string OidcScheme = "ConsumerOidc";

    private readonly ConsumerKeycloakOptions _options;

    public ConsumerController(IOptions<ConsumerKeycloakOptions> options)
    {
        _options = options.Value;
    }

    [Logging]
    public IActionResult Index() => View(_options.IsConfigured);

    /// <summary>Keycloak の登録画面に移動する。登録とメールの確認が終わると、ログインした状態でマイページに戻る</summary>
    [Logging]
    public IActionResult Register() => !_options.IsConfigured
        ? RedirectToAction(nameof(Index))
        : Challenge(new OpenIdConnectChallengeProperties { RedirectUri = Url.Action(nameof(MyPage)), Prompt = "create" }, OidcScheme);

    /// <summary>ログインした人だけが見られるページ。ログインしていなければ、Keycloak のログイン画面に移動する</summary>
    [Authorize(AuthenticationSchemes = CookieScheme)]
    [Logging(LogOnEndArgs = false, LogOnStartArgs = false)]
    public IActionResult MyPage() => View();

    /// <summary>アプリと Keycloak の両方からログアウトする。偽造防止トークンは利用者と照合されるため、画面を表示したときと同じスキームを使う</summary>
    [HttpPost]
    [Authorize(AuthenticationSchemes = CookieScheme)]
    [ValidateAntiForgeryToken]
    [Logging]
    public IActionResult Logout() =>
        SignOut(new AuthenticationProperties { RedirectUri = Url.Action(nameof(Index)) }, CookieScheme, OidcScheme);
}
