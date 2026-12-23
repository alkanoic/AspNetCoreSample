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

        // SCR-WRK-010-05: 成功時は詳細モード(OP-WRK-010)へ遷移する
        await page.WaitForURLAsync(new Regex(@"/work-schedules/\d+$"), new() { Timeout = 30000 });
        await Expect(page.GetByTestId("employee")).ToHaveTextAsync("画面太郎");
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("下書き");
        await Expect(page.GetByLabel("開始時刻 1")).ToHaveValueAsync("09:00");

        // SCR-WRK-010-06: 状態=下書きのときのみ活性
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "保存" })).ToBeEnabledAsync();

        // SCR-WRK-010-08: 状態=下書き、かつ明細1件以上で活性
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true })).ToBeEnabledAsync();

        // 保存(OP-WRK-002): 明細を追加すると、保存するまで確定できない
        await page.GetByRole(AriaRole.Button, new() { Name = "行追加" }).ClickAsync();
        await page.GetByLabel("開始時刻 2").FillAsync("13:00");
        await page.GetByLabel("終了時刻 2").FillAsync("18:00");
        // SCR-WRK-010-09: 未保存の変更がある間は非活性(保存を先に促す)
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true })).ToBeDisabledAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "保存" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true })).ToBeEnabledAsync();

        // 確定(OP-WRK-003)
        await page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true }).ClickAsync();
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("確定");
        await Expect(page.GetByLabel("開始時刻 2")).ToHaveValueAsync("13:00");
        await Expect(page.GetByTestId("confirmed-by")).ToBeVisibleAsync();

        // SCR-WRK-010-10: 確定後は全項目を読み取り専用で表示する
        foreach (var label in new[] { "開始時刻 1", "終了時刻 1", "開始時刻 2", "終了時刻 2" })
        {
            await Expect(page.GetByLabel(label)).ToBeDisabledAsync();
        }

        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "行追加" })).ToHaveCountAsync(0);
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "削除" })).ToHaveCountAsync(0);

        // SCR-WRK-010-06: 状態=下書きのときのみ活性
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "保存" })).ToBeDisabledAsync();

        // SCR-WRK-010-08: 状態=下書き、かつ明細1件以上で活性
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true })).ToBeDisabledAsync();
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkScheduleTest))]
    public async ValueTask 明細なしで登録でき_排他エラーでは再読込を促す()
    {
        var employeeId = await _fixture.CreateEmployeeAsync("画面花子");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();

        await LoginAsync(page, "admin", "admin");
        await page.GetByRole(AriaRole.Link, new() { Name = "勤務予定の登録" }).ClickAsync();
        await WaitForMountAsync(page);

        // SCR-WRK-010-03: 新規モードのみ表示する
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "登録", Exact = true })).ToBeVisibleAsync();
        await page.GetByLabel("従業員ID").FillAsync(employeeId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await page.GetByLabel("勤務日").FillAsync("2026-04-01");
        await page.GetByRole(AriaRole.Button, new() { Name = "登録", Exact = true }).ClickAsync();

        // SCR-WRK-010-04: 明細0件でも登録できる(確定時に検証)
        await page.WaitForURLAsync(new Regex(@"/work-schedules/\d+$"), new() { Timeout = 30000 });
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("下書き");
        await Expect(page.GetByText("明細はありません")).ToBeVisibleAsync();

        // SCR-WRK-010-03: 新規モードのみ表示する
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "登録", Exact = true })).ToHaveCountAsync(0);

        // SCR-WRK-010-08: 状態=下書き、かつ明細1件以上で活性
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true })).ToBeDisabledAsync();

        // 別のユーザーが先に更新した状態にしてから保存する
        await _fixture.AdvanceWorkScheduleRowVersionAsync(employeeId);
        await page.GetByRole(AriaRole.Button, new() { Name = "行追加" }).ClickAsync();
        await page.GetByLabel("開始時刻 1").FillAsync("09:00");
        await page.GetByLabel("終了時刻 1").FillAsync("12:00");
        await page.GetByRole(AriaRole.Button, new() { Name = "保存" }).ClickAsync();

        // SCR-WRK-010-07: WRK-E011(排他エラー)時は再読込を促すダイアログを表示する
        var dialog = page.GetByRole(AriaRole.Alertdialog);
        await Expect(dialog).ToContainTextAsync("再読込してください");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "再読込" }).ClickAsync();
        await Expect(dialog).ToHaveCountAsync(0);
        await Expect(page.GetByText("明細はありません")).ToBeVisibleAsync();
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

        // SCR-WRK-010-01: エラーは、WebApi が返すエラーコードとメッセージをそのまま画面上部に表示する(画面側で文言を持たない)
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

        // SCR-WRK-010-02: 権限がない場合(HTTP 403)は、権限エラーを表示する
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
