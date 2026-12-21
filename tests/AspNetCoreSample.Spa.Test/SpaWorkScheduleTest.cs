using System.Text.RegularExpressions;

using Microsoft.Playwright;

namespace AspNetCoreSample.Spa.Test;

/// <summary>
/// SCR-WRK-010 勤務予定の登録画面(Nuxt)の E2E。WebAPI 経由でログインし、登録 → 保存 → 確定を通しで確かめる。
/// </summary>
[Collection(nameof(SpaTestFixtures))]
public sealed class SpaWorkScheduleTest
{
    private readonly SpaTestFixture _fixture;

    public SpaWorkScheduleTest(SpaTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkScheduleTest))]
    public async ValueTask 勤務予定を登録して保存し確定できる()
    {
        var employeeId = await _fixture.CreateEmployeeAsync("画面太郎");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();

        await LoginAsync(page, "admin", "admin");

        // 新規モード: 従業員・勤務日・明細を入力して登録する
        await page.GetByRole(AriaRole.Link, new() { Name = "勤務予定の登録" }).ClickAsync();
        await WaitForMountAsync(page);
        await page.GetByLabel("従業員ID").FillAsync(employeeId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await page.GetByLabel("勤務日").FillAsync("2026-04-01");
        await page.GetByRole(AriaRole.Button, new() { Name = "行追加" }).ClickAsync();
        await page.GetByLabel("開始時刻 1").FillAsync("09:00");
        await page.GetByLabel("終了時刻 1").FillAsync("12:00");
        await page.GetByRole(AriaRole.Button, new() { Name = "登録" }).ClickAsync();

        // 成功時は詳細モードへ遷移する(OP-WRK-010)
        await page.WaitForURLAsync(new Regex(@"/work-schedules/\d+$"), new() { Timeout = 30000 });
        await Expect(page.GetByTestId("employee")).ToHaveTextAsync("画面太郎");
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("下書き");
        await Expect(page.GetByLabel("開始時刻 1")).ToHaveValueAsync("09:00");

        // 保存(OP-WRK-002): 明細を追加すると、保存するまで確定できない
        await page.GetByRole(AriaRole.Button, new() { Name = "行追加" }).ClickAsync();
        await page.GetByLabel("開始時刻 2").FillAsync("13:00");
        await page.GetByLabel("終了時刻 2").FillAsync("18:00");
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true })).ToBeDisabledAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "保存" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true })).ToBeEnabledAsync();

        // 確定(OP-WRK-003): 確定後は全項目が読み取り専用になる
        await page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true }).ClickAsync();
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("確定");
        await Expect(page.GetByLabel("開始時刻 2")).ToHaveValueAsync("13:00");
        await Expect(page.GetByLabel("開始時刻 2")).ToBeDisabledAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "保存" })).ToBeDisabledAsync();
        await Expect(page.GetByTestId("confirmed-by")).ToBeVisibleAsync();
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkScheduleTest))]
    public async ValueTask 存在しない従業員の登録はWebApiのエラーを表示する()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();

        await LoginAsync(page, "admin", "admin");
        await page.GetByRole(AriaRole.Link, new() { Name = "勤務予定の登録" }).ClickAsync();
        await WaitForMountAsync(page);
        await page.GetByLabel("従業員ID").FillAsync("999999");
        await page.GetByLabel("勤務日").FillAsync("2026-04-02");
        await page.GetByRole(AriaRole.Button, new() { Name = "登録" }).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("WRK-E004");
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("従業員が存在しません");
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkScheduleTest))]
    public async ValueTask 登録のロールがないユーザーには権限エラーを表示する()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();

        await LoginAsync(page, "test", "test");
        await page.GetByRole(AriaRole.Link, new() { Name = "勤務予定の登録" }).ClickAsync();
        await WaitForMountAsync(page);
        await page.GetByLabel("従業員ID").FillAsync("1");
        await page.GetByLabel("勤務日").FillAsync("2026-04-03");
        await page.GetByRole(AriaRole.Button, new() { Name = "登録" }).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("この操作を行う権限がありません");
    }

    private static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);

    private static async Task WaitForMountAsync(IPage page) =>
        await page.WaitForFunctionAsync("() => document.querySelector('#__nuxt')?.__vue_app__ != null");

    private async Task LoginAsync(IPage page, string userName, string password)
    {
        await PlaywrightRetry.RunAsync(async () =>
        {
            await page.GotoAsync($"{_fixture.SpaUrl}/login", new()
            {
                Timeout = 60000,
                WaitUntil = WaitUntilState.DOMContentLoaded,
            });
        });
        await WaitForMountAsync(page);
        await page.GetByPlaceholder("username").FillAsync(userName);
        await page.GetByPlaceholder("password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Login" }).ClickAsync();
        await page.WaitForURLAsync("**/logined", new() { Timeout = 60000, WaitUntil = WaitUntilState.Commit });
        await WaitForMountAsync(page);
    }
}
