using System.Text.RegularExpressions;

using Microsoft.Playwright;

using static AspNetCoreSample.Spa.Test.SpaPage;

namespace AspNetCoreSample.Spa.Test;

/// <summary>
/// SCR-EMP-010 従業員の登録画面と SCR-EMP-011 従業員の一覧画面(Nuxt)の E2E。
/// </summary>
[Collection(nameof(SpaTestFixtures))]
public sealed class SpaEmployeeTest
{
    private readonly SpaTestFixture _fixture;

    public SpaEmployeeTest(SpaTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaEmployeeTest))]
    public async ValueTask 従業員を登録し_退職日とユーザーの結び付けを変更できる()
    {
        var existingId = await _fixture.CreateEmployeeAsync("既存の従業員");
        await _fixture.UnlinkEmployeesAsync("user");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();
        var register = page.GetByRole(AriaRole.Button, new() { Name = "登録", Exact = true });
        var save = page.GetByRole(AriaRole.Button, new() { Name = "保存" });
        var link = page.GetByRole(AriaRole.Button, new() { Name = "結び付ける" });
        var unlink = page.GetByRole(AriaRole.Button, new() { Name = "解除" });
        var linkedUser = page.GetByTestId("login-user-name");
        var userName = page.GetByLabel("ユーザー名");

        await LoginAsync(page, _fixture.SpaUrl, "admin", "admin");
        await page.GetByRole(AriaRole.Link, new() { Name = "従業員の登録" }).ClickAsync();
        await page.GetByLabel("従業員番号").FillAsync($"SPA-{existingId}");
        await page.GetByLabel("氏名").FillAsync("登録太郎");
        await register.ClickAsync();

        // SCR-EMP-010/COM-SCR-001-01: 業務エラーは、エラーコードとメッセージをそのまま画面上部に表示する(画面側で文言を持たない)
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("EMP-E003");
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("同じ従業員番号の従業員が既に存在します");

        await page.GetByLabel("従業員番号").FillAsync($"SPA-NEW-{existingId}");
        await register.ClickAsync();

        // SCR-EMP-010/COM-SCR-001-04: 登録に成功したときは、登録した内容の詳細モードへ遷移する
        await page.WaitForURLAsync(new Regex(@"/employees/\d+$"), new() { Timeout = 30000 });
        await Expect(page.GetByLabel("従業員番号")).ToHaveValueAsync($"SPA-NEW-{existingId}");
        await Expect(page.GetByLabel("氏名")).ToHaveValueAsync("登録太郎");
        await Expect(linkedUser).ToHaveTextAsync("なし");

        // SCR-EMP-010/COM-SCR-001-06: 登録ボタンは、新規モードだけに表示する
        await Expect(save).ToBeVisibleAsync();
        await Expect(register).ToHaveCountAsync(0);

        // SCR-EMP-010-07: 結び付いているユーザーがいないときは、解除ボタンを非活性にする
        await Expect(link).ToBeEnabledAsync();
        await Expect(unlink).ToBeDisabledAsync();

        // いないユーザーには結び付けられない
        await userName.FillAsync("no-such-user");
        await link.ClickAsync();
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("EMP-E011");

        await userName.FillAsync("user");
        await link.ClickAsync();
        await Expect(linkedUser).ToHaveTextAsync("user");
        await Expect(unlink).ToBeEnabledAsync();

        await page.GetByLabel("退職日").FillAsync("2026-03-31");

        // SCR-EMP-010-06: 保存していない変更がある間は、結び付けるボタンと解除ボタンを非活性にする(保存を先に促す)
        await Expect(link).ToBeDisabledAsync();
        await Expect(unlink).ToBeDisabledAsync();

        await save.ClickAsync();
        await Expect(unlink).ToBeEnabledAsync();
        await Expect(page.GetByLabel("退職日")).ToHaveValueAsync("2026-03-31");
        await unlink.ClickAsync();
        await Expect(linkedUser).ToHaveTextAsync("なし");

        // 別のユーザーが先に更新した状態にしてから保存する
        var id = int.Parse(page.Url.Split('/')[^1], System.Globalization.CultureInfo.InvariantCulture);
        await _fixture.AdvanceEmployeeRowVersionAsync(id);
        await page.GetByLabel("氏名").FillAsync("登録次郎");
        await save.ClickAsync();

        // SCR-EMP-010/COM-SCR-001-03: 排他エラー(ほかの人が先に更新していた)のときは、再読込を促すダイアログを表示する
        var dialog = page.GetByRole(AriaRole.Alertdialog);
        await Expect(dialog).ToContainTextAsync("再読込してください");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "再読込" }).ClickAsync();
        await Expect(dialog).ToHaveCountAsync(0);
        await Expect(page.GetByLabel("氏名")).ToHaveValueAsync("登録太郎");
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaEmployeeTest))]
    public async ValueTask 管理する役割がない人は_登録できず_従業員を表示できない()
    {
        var employeeId = await _fixture.CreateEmployeeAsync("非公開の従業員");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();

        await LoginAsync(page, _fixture.SpaUrl, "user", "user");
        await OpenAndWaitForPermissionsAsync(page, "従業員の登録");

        // SCR-EMP-010-03: 登録ボタンは、従業員を管理できる役割がないときは非活性にする
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "登録", Exact = true })).ToBeDisabledAsync();

        await OpenAndWaitForPermissionsAsync(page, "戻る");

        // SCR-EMP-011/COM-SCR-003-10: 登録画面の登録ボタンが非活性になる人には、新規登録も非活性にする
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = "新規登録" })).ToBeDisabledAsync();
        await Expect(page.GetByTestId("employee-row")).ToHaveCountAsync(0);

        await OpenDirectlyAsync(page, _fixture.SpaUrl, $"/employees/{employeeId}", "user");

        // SCR-EMP-010/COM-SCR-001-02: 権限エラーのときは、操作する権限がないことを画面上部に表示する
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("この操作を行う権限がありません");
        await Expect(page.GetByLabel("氏名")).ToHaveCountAsync(0);
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaEmployeeTest))]
    public async ValueTask 従業員を検索しページを送れる()
    {
        var firstId = await _fixture.CreateEmployeeAsync("名簿の従業員");
        for (var i = 0; i < 20; i++)
        {
            await _fixture.CreateEmployeeAsync("名簿の従業員");
        }

        var retiredId = await _fixture.CreateEmployeeAsync("名簿の従業員");
        await _fixture.RetireEmployeeAsync(retiredId, new DateOnly(2026, 3, 31));

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();
        var rows = page.GetByTestId("employee-row");
        var totalCount = page.GetByTestId("total-count");
        var pageNumber = page.GetByTestId("page");
        var keyword = page.GetByLabel("従業員番号か氏名");
        var search = page.GetByRole(AriaRole.Button, new() { Name = "検索" });
        var previous = page.GetByRole(AriaRole.Button, new() { Name = "前へ" });
        var next = page.GetByRole(AriaRole.Button, new() { Name = "次へ" });
        var back = page.GetByRole(AriaRole.Link, new() { Name = "戻る" });
        var first = page.GetByRole(AriaRole.Link, new() { Name = $"SPA-{firstId}", Exact = true });

        await LoginAsync(page, _fixture.SpaUrl, "admin", "admin");
        await page.GetByRole(AriaRole.Link, new() { Name = "従業員の一覧" }).ClickAsync();

        // SCR-EMP-011/COM-SCR-003-02: 初期表示では、検索条件なしで1ページ目を表示する
        await Expect(pageNumber).ToHaveTextAsync(new Regex(@"^1 / \d+$"));
        await Expect(keyword).ToHaveValueAsync("");
        await Expect(page.GetByLabel("退職した従業員も含める")).Not.ToBeCheckedAsync();

        await next.ClickAsync();
        await Expect(pageNumber).ToHaveTextAsync(new Regex(@"^2 / \d+$"));
        await keyword.FillAsync("名簿の");
        await search.ClickAsync();

        // SCR-EMP-011/COM-SCR-003-04: 検索ボタンを押すと、入力した条件で絞り込み、1ページ目から表示する
        await Expect(pageNumber).ToHaveTextAsync("1 / 2");
        await Expect(rows.Filter(new() { HasText = "名簿の従業員" })).ToHaveCountAsync(20);

        // SCR-EMP-011/COM-SCR-003-05: 1ページに20件を表示し、総件数を表示する
        await Expect(rows).ToHaveCountAsync(20);
        await Expect(totalCount).ToHaveTextAsync("21件");

        // SCR-EMP-011/COM-SCR-003-06: 先頭のページでは「前へ」、最後のページでは「次へ」を非活性にする
        await Expect(previous).ToBeDisabledAsync();
        await Expect(next).ToBeEnabledAsync();

        // 条件を変えるだけで、検索せずに次のページへ進む
        await page.GetByLabel("退職した従業員も含める").ClickAsync();
        await next.ClickAsync();

        // SCR-EMP-011/COM-SCR-003-07: ページ送りでは、最後に検索した条件を使う(検索していない入力の変更は反映しない)
        await Expect(pageNumber).ToHaveTextAsync("2 / 2");
        await Expect(totalCount).ToHaveTextAsync("21件");
        await Expect(rows).ToHaveCountAsync(1);

        // SCR-EMP-011/COM-SCR-003-06: 先頭のページでは「前へ」、最後のページでは「次へ」を非活性にする
        await Expect(previous).ToBeEnabledAsync();
        await Expect(next).ToBeDisabledAsync();

        await search.ClickAsync();
        await Expect(totalCount).ToHaveTextAsync("22件");
        await keyword.FillAsync($"SPA-{retiredId}");
        await search.ClickAsync();
        await Expect(rows.Filter(new() { HasText = "2026-03-31" })).ToHaveCountAsync(1);

        await keyword.FillAsync("該当しない名前");
        await search.ClickAsync();

        // SCR-EMP-011/COM-SCR-003-03: 該当するものがないときは、その旨を表示する
        await Expect(page.GetByText("該当する従業員はいません")).ToBeVisibleAsync();
        await Expect(rows).ToHaveCountAsync(0);

        await page.GetByRole(AriaRole.Link, new() { Name = "新規登録" }).ClickAsync();

        // SCR-EMP-011/COM-SCR-003-08: 新規登録から、登録画面の新規モードへ遷移する
        await page.WaitForURLAsync("**/employees/new");
        await page.GetByLabel("氏名").FillAsync("保存しない氏名");

        // SCR-EMP-010/COM-SCR-001-05: 「戻る」は両方のモードに表示し、保存していない入力は破棄して一覧へ遷移する
        await back.ClickAsync();
        await page.WaitForURLAsync("**/employees");
        await page.GetByRole(AriaRole.Link, new() { Name = "新規登録" }).ClickAsync();
        await page.WaitForURLAsync("**/employees/new");
        await Expect(page.GetByLabel("氏名")).ToHaveValueAsync("");
        await back.ClickAsync();

        await keyword.FillAsync($"SPA-{firstId}");
        await search.ClickAsync();
        await first.ClickAsync();

        // SCR-EMP-011/COM-SCR-003-09: 一覧の行のリンクから、その内容の詳細モードへ遷移する
        await page.WaitForURLAsync($"**/employees/{firstId}");
        await Expect(page.GetByLabel("氏名")).ToHaveValueAsync("名簿の従業員");

        // SCR-EMP-010/COM-SCR-001-05: 「戻る」は両方のモードに表示し、保存していない入力は破棄して一覧へ遷移する
        await page.GetByLabel("氏名").FillAsync("保存しない氏名");
        await back.ClickAsync();
        await page.WaitForURLAsync("**/employees");
        await keyword.FillAsync($"SPA-{firstId}");
        await search.ClickAsync();
        await first.ClickAsync();
        await Expect(page.GetByLabel("氏名")).ToHaveValueAsync("名簿の従業員");
        await back.ClickAsync();
        await Expect(totalCount).ToBeVisibleAsync();

        // 一覧を表示した後に、WebApi へ接続できなくなった状態にする
        await page.RouteAsync(new Regex(@"/api/employees\?"), route => route.AbortAsync());
        await search.ClickAsync();

        // SCR-EMP-011/COM-SCR-003-01: 取得に失敗したときは、エラーを画面上部に表示し、一覧は表示しない
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("サーバーに接続できません");
        await Expect(rows).ToHaveCountAsync(0);
        await Expect(totalCount).ToHaveCountAsync(0);
    }

    /// <summary>リンクから画面を開き、権限を取得し終えるまで待つ(取得前の非活性と区別するため)。</summary>
    private static Task<IResponse> OpenAndWaitForPermissionsAsync(IPage page, string link) =>
        page.RunAndWaitForResponseAsync(
            () => page.GetByRole(AriaRole.Link, new() { Name = link }).ClickAsync(),
            response => response.Url.EndsWith("/api/me/permissions", StringComparison.Ordinal) && response.Ok);
}
