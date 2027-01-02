using System.Text.RegularExpressions;

using Microsoft.Playwright;

namespace AspNetCoreSample.Spa.Test;

/// <summary>勤務と従業員の画面の E2E で共通に使う操作。</summary>
internal static class SpaPage
{
    public static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);

    public static async Task WaitForMountAsync(IPage page) =>
        await page.WaitForFunctionAsync("() => document.querySelector('#__nuxt')?.__vue_app__ != null");

    /// <summary>従業員を選ぶ欄。</summary>
    public static ILocator EmployeeSelect(IPage page) => page.GetByLabel("従業員", new() { Exact = true });

    /// <summary>従業員を選ぶ欄を開き、従業員番号か氏名で検索する。</summary>
    public static async Task SearchEmployeeAsync(IPage page, string keyword)
    {
        await EmployeeSelect(page).ClickAsync();
        await page.GetByPlaceholder("従業員番号か氏名で検索").FillAsync(keyword);
    }

    /// <summary>テストで作った従業員を、従業員番号で検索して選ぶ。</summary>
    public static async Task SelectEmployeeAsync(IPage page, int employeeId)
    {
        await SearchEmployeeAsync(page, $"SPA-{employeeId}");
        await page.GetByRole(AriaRole.Option, new() { NameRegex = new Regex($@"^SPA-{employeeId}\s") }).ClickAsync();
        await Expect(EmployeeSelect(page)).ToContainTextAsync($"SPA-{employeeId} ");
    }

    /// <summary>URL を直接開く。読み込み直すとログイン画面を経由するため、ログインして元の画面に戻る。</summary>
    public static async Task OpenDirectlyAsync(IPage page, string spaUrl, string path, string userName)
    {
        await page.GotoAsync($"{spaUrl}{path}");
        await WaitForMountAsync(page);
        await page.GetByPlaceholder("username").FillAsync(userName);
        await page.GetByPlaceholder("password").FillAsync(userName);
        await page.GetByRole(AriaRole.Button, new() { Name = "Login" }).ClickAsync();
        await page.WaitForURLAsync($"**{path}", new() { Timeout = 30000, WaitUntil = WaitUntilState.Commit });
    }

    public static async Task LoginAsync(IPage page, string spaUrl, string userName, string password)
    {
        await PlaywrightRetry.RunAsync(async () =>
        {
            await page.GotoAsync($"{spaUrl}/login", new()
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
