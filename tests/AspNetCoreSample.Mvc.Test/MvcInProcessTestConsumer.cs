using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Microsoft.Playwright;

namespace AspNetCoreSample.Mvc.Test;

/// <summary>一般利用者向けのサンプルの、登録・メールの確認・ログイン・ログアウトの検査。</summary>
[Collection(nameof(MvcTestFixtures))]
public sealed partial class MvcInProcessTestConsumer
{
    private const string Password = "consumer-sample-passphrase";
    private readonly WebApplicationFactoryFixture<Program> _factory;

    public MvcInProcessTestConsumer(WebApplicationFactoryFixture<Program> factory)
    {
        _factory = factory;
        factory.CreateDefaultClient();
    }

    [Fact]
    [Trait("Category", nameof(MvcInProcessTestConsumer))]
    public async Task 登録してメールを確認するとマイページが開く()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());

        await PlaywrightRetry.RunAsync(async () =>
        {
            // 再試行で登録が重複しないよう、毎回別のメールアドレスと、ログインしていないブラウザーを使う
            var email = $"consumer-{Guid.NewGuid():N}@example.com";
            await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
            PlaywrightSettings.SetDefaultBrowserContext(context);
            var page = await context.NewPageAsync();

            await page.GotoAsync($"{_factory.HostUrl}/Consumer");
            await page.GetByRole(AriaRole.Link, new() { Name = "新規登録" }).ClickAsync();
            await page.Locator("#email").FillAsync(email);
            await page.Locator("#firstName").FillAsync("太郎");
            await page.Locator("#lastName").FillAsync("山田");
            await page.GetByRole(AriaRole.Button, new() { Name = "登録" }).ClickAsync();
            await Assertions.Expect(page.GetByText("メールアドレスの確認が必要です")).ToBeVisibleAsync();

            // メールを確認するまでは、ログインできない
            await page.GotoAsync($"{_factory.HostUrl}/Consumer/MyPage");
            await page.WaitForURLAsync("**/realms/Consumer/**");

            // メールを確認した後に、パスワードを決める。短いパスワードは使えない
            await page.GotoAsync(await GetVerificationLinkAsync(email));
            await SetPasswordAsync(page, "short");
            await Assertions.Expect(page.Locator("span.kc-feedback-text")).ToContainTextAsync("最小12の長さが必要です");
            await SetPasswordAsync(page, Password);
            await ExpectMyPageAsync(page, email);

            // 社内向けのサンプルには、ログインしたことにならない
            await page.GotoAsync($"{_factory.HostUrl}/Auth");
            await page.WaitForURLAsync("**/realms/Test/**");

            await page.GotoAsync($"{_factory.HostUrl}/Consumer/MyPage");
            await page.GetByRole(AriaRole.Button, new() { Name = "ログアウト" }).ClickAsync();
            await page.WaitForURLAsync($"{_factory.HostUrl}/Consumer");

            // Keycloak からもログアウトしているため、もう一度パスワードを求められる
            await page.GetByRole(AriaRole.Link, new() { Name = "ログイン" }).ClickAsync();
            await page.Locator("#username").FillAsync(email);
            await page.Locator("#password").FillAsync(Password);
            await page.Locator("#kc-login").ClickAsync();
            await ExpectMyPageAsync(page, email);
        });
    }

    private static async Task SetPasswordAsync(IPage page, string password)
    {
        await page.Locator("#password-new").FillAsync(password);
        await page.Locator("#password-confirm").FillAsync(password);
        await page.Locator("#kc-submit").ClickAsync();
    }

    private async Task ExpectMyPageAsync(IPage page, string email)
    {
        await page.WaitForURLAsync($"{_factory.HostUrl}/Consumer/MyPage");
        await Assertions.Expect(page.GetByText(email)).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByText("山田 太郎")).ToBeVisibleAsync();
    }

    /// <summary>届いた確認メールから、確認用のリンクを取り出す。</summary>
    private async Task<string> GetVerificationLinkAsync(string email)
    {
        using var client = new HttpClient { BaseAddress = _factory.MailpitBaseAddress };
        for (var i = 0; i < 60; i++)
        {
            var found = await client.GetFromJsonAsync<JsonObject>($"api/v1/search?query={Uri.EscapeDataString($"to:{email}")}", TestContext.Current.CancellationToken);
            if (found?["messages"] is JsonArray { Count: > 0 } messages)
            {
                var message = await client.GetFromJsonAsync<JsonObject>($"api/v1/message/{messages[0]!["ID"]}", TestContext.Current.CancellationToken);
                return LinkPattern().Match(message!["Text"]!.ToString()).Value;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }

        throw new InvalidOperationException($"確認メールが届きませんでした: {email}");
    }

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex LinkPattern();
}
