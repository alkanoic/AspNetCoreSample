using System.Text.RegularExpressions;

using Microsoft.Playwright;

using static AspNetCoreSample.Spa.Test.SpaPage;

namespace AspNetCoreSample.Spa.Test;

/// <summary>
/// SCR-WRK-111 勤務実績の一覧画面(Nuxt)の E2E。検索・ページ送りと、登録画面(SCR-WRK-110)との行き来を確かめる。
/// </summary>
[Collection(nameof(SpaTestFixtures))]
public sealed class SpaWorkActualListTest
{
    private readonly SpaTestFixture _fixture;

    public SpaWorkActualListTest(SpaTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkActualListTest))]
    public async ValueTask 条件で検索しページを送れる()
    {
        // 検索条件なしでも先頭に並ぶように、ほかのテストより後の勤務日にする
        var employeeId = await _fixture.CreateEmployeeAsync("一覧太郎");
        await _fixture.CreateWorkActualsAsync(employeeId, new DateOnly(2199, 1, 1), 21);
        var otherEmployeeId = await _fixture.CreateEmployeeAsync("一覧花子");
        await _fixture.CreateWorkActualsAsync(otherEmployeeId, new DateOnly(2198, 1, 1), 1);

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();
        var rows = page.GetByTestId("actual-row");
        var totalCount = page.GetByTestId("total-count");
        var pageNumber = page.GetByTestId("page");
        var search = page.GetByRole(AriaRole.Button, new() { Name = "検索" });
        var previous = page.GetByRole(AriaRole.Button, new() { Name = "前へ" });
        var next = page.GetByRole(AriaRole.Button, new() { Name = "次へ" });

        await LoginAsync(page, _fixture.SpaUrl, "admin", "admin");
        await OpenListAsync(page);

        // SCR-WRK-111/COM-SCR-003-02: 初期表示では、検索条件なしで1ページ目を表示する
        await Expect(pageNumber).ToHaveTextAsync(new Regex(@"^1 / \d+$"));
        await Expect(rows.First).ToContainTextAsync("2199-01-21");
        await Expect(rows.First).ToContainTextAsync("一覧太郎");
        await Expect(page.GetByLabel("勤務日(から)")).ToHaveValueAsync("");
        await Expect(page.GetByLabel("勤務日(まで)")).ToHaveValueAsync("");
        await Expect(EmployeeSelect(page)).ToHaveTextAsync("すべて");
        await Expect(page.GetByLabel("状態")).ToHaveTextAsync("すべて");
        await Expect(page.GetByLabel("差異区分")).ToHaveTextAsync("すべて");

        // 2 ページ目には別の従業員の実績もある。そこから従業員で絞り込む
        await next.ClickAsync();
        await Expect(pageNumber).ToHaveTextAsync(new Regex(@"^2 / \d+$"));
        await Expect(rows.Filter(new() { HasText = "一覧花子" })).ToHaveCountAsync(1);
        await SelectEmployeeAsync(page, employeeId);
        await search.ClickAsync();

        // SCR-WRK-111/COM-SCR-003-04: 検索ボタンを押すと、入力した条件で絞り込み、1ページ目から表示する
        await Expect(pageNumber).ToHaveTextAsync("1 / 2");
        await Expect(rows.Filter(new() { HasText = "一覧太郎" })).ToHaveCountAsync(20);

        // SCR-WRK-111/COM-SCR-003-05: 1ページに20件を表示し、総件数を表示する
        await Expect(rows).ToHaveCountAsync(20);
        await Expect(totalCount).ToHaveTextAsync("21件");

        // SCR-WRK-111/COM-SCR-004-01: 従業員は、登録画面と同じ方法で選ぶ。「すべて」は条件なし
        await EmployeeSelect(page).ClickAsync();
        await page.GetByRole(AriaRole.Option, new() { Name = "すべて", Exact = true }).ClickAsync();
        await search.ClickAsync();
        await Expect(totalCount).Not.ToHaveTextAsync("21件");
        await SelectEmployeeAsync(page, employeeId);
        await search.ClickAsync();
        await Expect(totalCount).ToHaveTextAsync("21件");

        // SCR-WRK-111/COM-SCR-003-06: 先頭のページでは「前へ」、最後のページでは「次へ」を非活性にする
        await Expect(previous).ToBeDisabledAsync();
        await Expect(next).ToBeEnabledAsync();

        // 状態を選ぶだけで、検索せずに次のページへ進む
        await SelectAsync(page, "状態", "確定");
        await next.ClickAsync();

        // SCR-WRK-111/COM-SCR-003-07: ページ送りでは、最後に検索した条件を使う(検索していない入力の変更は反映しない)
        await Expect(pageNumber).ToHaveTextAsync("2 / 2");
        await Expect(totalCount).ToHaveTextAsync("21件");
        await Expect(rows).ToHaveCountAsync(1);
        await Expect(rows.First).ToContainTextAsync("2199-01-01");
        await Expect(rows.First).ToContainTextAsync("入力中");

        // SCR-WRK-111/COM-SCR-003-06: 先頭のページでは「前へ」、最後のページでは「次へ」を非活性にする
        await Expect(previous).ToBeEnabledAsync();
        await Expect(next).ToBeDisabledAsync();

        // SCR-WRK-111/COM-SCR-003-04: 検索ボタンを押すと、入力した条件で絞り込み、1ページ目から表示する
        await search.ClickAsync();
        await Expect(pageNumber).ToHaveTextAsync("1 / 1");
        await Expect(totalCount).ToHaveTextAsync("1件");
        await Expect(rows.First).ToContainTextAsync("2199-01-21");
        await Expect(rows.First).ToContainTextAsync("確定");

        // 差異区分の条件は、確定した実績だけを対象にする
        await SelectAsync(page, "状態", "すべて");
        await SelectAsync(page, "差異区分", "予定外");
        await search.ClickAsync();
        await Expect(totalCount).ToHaveTextAsync("1件");
        await Expect(rows.First).ToContainTextAsync("予定外");
        await SelectAsync(page, "差異区分", "すべて");

        // 期間は両端の日を含む
        await page.GetByLabel("勤務日(から)").FillAsync("2199-01-05");
        await page.GetByLabel("勤務日(まで)").FillAsync("2199-01-07");
        await search.ClickAsync();
        await Expect(totalCount).ToHaveTextAsync("3件");
        await Expect(rows.First).ToContainTextAsync("2199-01-07");
        await Expect(rows.Last).ToContainTextAsync("2199-01-05");

        // SCR-WRK-111-10: 入力中の実績の差異区分は「-」と表示する
        await Expect(rows.First.GetByRole(AriaRole.Cell).Nth(3)).ToHaveTextAsync("-");

        // SCR-WRK-111/COM-SCR-003-03: 該当するものがないときは、その旨を表示する
        await page.GetByLabel("勤務日(から)").FillAsync("2199-02-01");
        await page.GetByLabel("勤務日(まで)").FillAsync("2199-02-28");
        await search.ClickAsync();
        await Expect(page.GetByText("該当する勤務実績はありません")).ToBeVisibleAsync();
        await Expect(rows).ToHaveCountAsync(0);
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkActualListTest))]
    public async ValueTask 登録画面と行き来できる()
    {
        var employeeId = await _fixture.CreateEmployeeAsync("遷移太郎");
        await _fixture.CreateWorkActualsAsync(employeeId, new DateOnly(2100, 1, 1), 2);

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();
        var create = page.GetByRole(AriaRole.Link, new() { Name = "新規登録" });
        var back = page.GetByRole(AriaRole.Link, new() { Name = "戻る" });
        var actual = page.GetByRole(AriaRole.Link, new() { Name = "2100-01-01" });

        await LoginAsync(page, _fixture.SpaUrl, "admin", "admin");
        await OpenListAsync(page);
        await create.ClickAsync();

        // SCR-WRK-111/COM-SCR-003-08: 新規登録から、登録画面の新規モードへ遷移する
        await page.WaitForURLAsync("**/work-actuals/new");
        await SelectEmployeeAsync(page, employeeId);

        // SCR-WRK-110/COM-SCR-001-05: 「戻る」は両方のモードに表示し、保存していない入力は破棄して一覧へ遷移する
        await back.ClickAsync();
        await page.WaitForURLAsync("**/work-actuals");
        await create.ClickAsync();
        await page.WaitForURLAsync("**/work-actuals/new");
        await Expect(EmployeeSelect(page)).ToHaveTextAsync("選択してください");
        await back.ClickAsync();
        await SearchByEmployeeAsync(page, employeeId);
        await actual.ClickAsync();

        // SCR-WRK-111/COM-SCR-003-09: 一覧の行のリンクから、その内容の詳細モードへ遷移する
        await page.WaitForURLAsync(new Regex(@"/work-actuals/\d+$"));
        await Expect(page.GetByTestId("employee")).ToHaveTextAsync("遷移太郎");
        await Expect(page.GetByTestId("work-date")).ToHaveTextAsync("2100-01-01");

        // SCR-WRK-110/COM-SCR-001-05: 「戻る」は両方のモードに表示し、保存していない入力は破棄して一覧へ遷移する
        await page.GetByRole(AriaRole.Button, new() { Name = "行追加" }).ClickAsync();
        await Expect(page.GetByText("明細はありません")).ToHaveCountAsync(0);
        await back.ClickAsync();
        await page.WaitForURLAsync("**/work-actuals");
        await SearchByEmployeeAsync(page, employeeId);
        await actual.ClickAsync();
        await Expect(page.GetByText("明細はありません")).ToBeVisibleAsync();
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkActualListTest))]
    public async ValueTask 取得に失敗したときはエラーを表示する()
    {
        var employeeId = await _fixture.CreateEmployeeAsync("失敗太郎");
        await _fixture.CreateWorkActualsAsync(employeeId, new DateOnly(2026, 6, 1), 1);

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();

        await LoginAsync(page, _fixture.SpaUrl, "admin", "admin");
        await OpenListAsync(page);
        await Expect(page.GetByTestId("actual-row").First).ToBeVisibleAsync();

        // 一覧を表示した後に、WebApi へ接続できなくなった状態にする
        await page.RouteAsync(new Regex(@"/api/work-actuals\?"), route => route.AbortAsync());
        await page.GetByRole(AriaRole.Button, new() { Name = "検索" }).ClickAsync();

        // SCR-WRK-111/COM-SCR-003-01: 取得に失敗したときは、エラーを画面上部に表示し、一覧は表示しない
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("サーバーに接続できません");
        await Expect(page.GetByTestId("actual-row")).ToHaveCountAsync(0);
        await Expect(page.GetByTestId("total-count")).ToHaveCountAsync(0);
    }

    private static async Task SelectAsync(IPage page, string label, string option)
    {
        await page.GetByLabel(label).ClickAsync();
        await page.GetByRole(AriaRole.Option, new() { Name = option, Exact = true }).ClickAsync();
        await Expect(page.GetByLabel(label)).ToHaveTextAsync(option);
    }

    // ほかのテストのデータが先頭のページに並んでいても、対象の行を表示する
    private static async Task SearchByEmployeeAsync(IPage page, int employeeId)
    {
        // 登録画面にも従業員の欄があるため、一覧に切り替わるのを待つ
        await Expect(page.GetByTestId("total-count")).ToBeVisibleAsync();
        await SelectEmployeeAsync(page, employeeId);
        await page.GetByRole(AriaRole.Button, new() { Name = "検索" }).ClickAsync();
        await Expect(page.GetByTestId("total-count")).ToHaveTextAsync("2件");
    }

    private static async Task OpenListAsync(IPage page)
    {
        await page.GetByRole(AriaRole.Link, new() { Name = "勤務実績の一覧" }).ClickAsync();
        await WaitForMountAsync(page);
    }
}
