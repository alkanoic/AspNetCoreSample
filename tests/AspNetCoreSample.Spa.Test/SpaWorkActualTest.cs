using System.Text.RegularExpressions;

using Microsoft.Playwright;

using static AspNetCoreSample.Spa.Test.SpaPage;

namespace AspNetCoreSample.Spa.Test;

/// <summary>
/// SCR-WRK-110 勤務実績の登録画面(Nuxt)の E2E。登録 → 保存 → 確定と、予定との対比を通しで確かめる。
/// </summary>
[Collection(nameof(SpaTestFixtures))]
public sealed class SpaWorkActualTest
{
    private readonly SpaTestFixture _fixture;

    public SpaWorkActualTest(SpaTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkActualTest))]
    public async ValueTask 勤務実績を登録して保存し理由を付けて確定できる()
    {
        var employeeId = await _fixture.CreateEmployeeAsync("実績太郎");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();
        var save = page.GetByRole(AriaRole.Button, new() { Name = "保存" });
        var confirm = page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true });

        await OpenNewAsync(page);
        await SelectEmployeeAsync(page, employeeId);
        await page.GetByLabel("勤務日").FillAsync("2026-04-01");
        await AddDetailAsync(page, 1, "09:00", "12:00");
        await page.GetByRole(AriaRole.Button, new() { Name = "登録", Exact = true }).ClickAsync();

        // SCR-WRK-110/COM-SCR-001-04: 登録に成功したときは、登録した内容の詳細モードへ遷移する
        await page.WaitForURLAsync(new Regex(@"/work-actuals/\d+$"), new() { Timeout = 30000 });
        await Expect(page.GetByTestId("employee")).ToHaveTextAsync("実績太郎");
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("入力中");
        await Expect(page.GetByTestId("difference-type")).ToHaveTextAsync("予定外");

        // SCR-WRK-110-12: 確定済みの予定がないときは、予定の時間帯に「確定済みの予定はありません」と表示する
        await Expect(page.GetByTestId("scheduled-details")).ToHaveTextAsync("確定済みの予定はありません");

        // SCR-WRK-110-05: 状態=入力中のときのみ活性
        await Expect(save).ToBeEnabledAsync();

        // SCR-WRK-110-08: 状態=入力中、かつ明細1件以上で活性
        await Expect(confirm).ToBeEnabledAsync();

        // 登録した後に、予定(9:00-12:00)が確定される
        await _fixture.CreateConfirmedWorkScheduleAsync(employeeId, new DateOnly(2026, 4, 1));
        await AddDetailAsync(page, 2, "13:00", "15:00");

        // SCR-WRK-110-09: 明細に未保存の変更がある間は非活性(保存を先に促す)。理由は、保存しなくても入力した内容で確定できる
        await Expect(confirm).ToBeDisabledAsync();

        await page.GetByLabel("理由").FillAsync("残業");
        await save.ClickAsync();
        await Expect(confirm).ToBeEnabledAsync();
        await Expect(page.GetByLabel("理由")).ToHaveValueAsync("残業");
        await Expect(page.GetByTestId("difference-type")).ToHaveTextAsync("超過");
        await Expect(page.GetByTestId("scheduled-details")).ToHaveTextAsync("09:00 - 12:00");

        // SCR-WRK-110-10: 理由が必要かどうかは画面で判定せず、WRK-E113 を表示する
        await page.GetByLabel("理由").FillAsync("");
        await confirm.ClickAsync();
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("WRK-E113");
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("入力中");

        // 長すぎる理由は、サーバーエラーではなく直し方を表示する
        await page.GetByLabel("理由").FillAsync(new string('あ', 201));
        await confirm.ClickAsync();
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("理由は200文字以内で入力してください");
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("入力中");

        await page.GetByLabel("理由").FillAsync("残業");
        await confirm.ClickAsync();
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("確定");
        await Expect(page.GetByTestId("confirmed-by")).ToHaveTextAsync("admin");

        // SCR-WRK-110/COM-SCR-002-09: 確定後は全項目を読み取り専用で表示する
        foreach (var label in new[] { "開始時刻 1", "終了時刻 1", "開始時刻 2", "終了時刻 2", "理由" })
        {
            await Expect(page.GetByLabel(label)).ToBeDisabledAsync();
        }

        await Expect(page.GetByLabel("理由")).ToHaveValueAsync("残業");
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "行追加" })).ToHaveCountAsync(0);
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "削除" })).ToHaveCountAsync(0);

        // SCR-WRK-110-05: 状態=入力中のときのみ活性
        await Expect(save).ToBeDisabledAsync();

        // SCR-WRK-110-08: 状態=入力中、かつ明細1件以上で活性
        await Expect(confirm).ToBeDisabledAsync();
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkActualTest))]
    public async ValueTask 明細なしで登録でき_排他エラーでは再読込を促す()
    {
        var employeeId = await _fixture.CreateEmployeeAsync("実績花子");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();
        var register = page.GetByRole(AriaRole.Button, new() { Name = "登録", Exact = true });

        await OpenNewAsync(page);

        // SCR-WRK-110/COM-SCR-001-06: 登録ボタンは、新規モードだけに表示する
        await Expect(register).ToBeVisibleAsync();

        // SCR-WRK-110/COM-SCR-001-01: 業務エラーは、エラーコードとメッセージをそのまま画面上部に表示する(画面側で文言を持たない)
        var duplicatedId = await _fixture.CreateEmployeeAsync("重複花子");
        await _fixture.CreateWorkActualsAsync(duplicatedId, new DateOnly(2026, 4, 1), 1);
        await SelectEmployeeAsync(page, duplicatedId);
        await page.GetByLabel("勤務日").FillAsync("2026-04-01");
        await register.ClickAsync();
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("WRK-E102");
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("同一従業員・勤務日の実績が既に存在します");

        await SelectEmployeeAsync(page, employeeId);
        await register.ClickAsync();

        // SCR-WRK-110/COM-SCR-002-08: 明細が 0 件でも登録できる(確定するときに検証する)
        await page.WaitForURLAsync(new Regex(@"/work-actuals/\d+$"), new() { Timeout = 30000 });
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("入力中");
        await Expect(page.GetByText("明細はありません")).ToBeVisibleAsync();

        // SCR-WRK-110/COM-SCR-001-06: 登録ボタンは、新規モードだけに表示する
        await Expect(register).ToHaveCountAsync(0);

        // SCR-WRK-110-08: 状態=入力中、かつ明細1件以上で活性
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true })).ToBeDisabledAsync();

        // 別のユーザーが先に更新した状態にしてから保存する
        await _fixture.AdvanceWorkActualRowVersionAsync(employeeId);
        await AddDetailAsync(page, 1, "09:00", "12:00");
        await page.GetByRole(AriaRole.Button, new() { Name = "保存" }).ClickAsync();

        // SCR-WRK-110/COM-SCR-001-03: 排他エラー(ほかの人が先に更新していた)のときは、再読込を促すダイアログを表示する
        var dialog = page.GetByRole(AriaRole.Alertdialog);
        await Expect(dialog).ToContainTextAsync("再読込してください");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "再読込" }).ClickAsync();
        await Expect(dialog).ToHaveCountAsync(0);
        await Expect(page.GetByText("明細はありません")).ToBeVisibleAsync();
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkActualTest))]
    public async ValueTask 確定した実績を解除し_直してもう一度確定できる()
    {
        var employeeId = await _fixture.CreateEmployeeAsync("解除次郎");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();
        var confirm = page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true });
        var unconfirm = page.GetByRole(AriaRole.Button, new() { Name = "確定解除" });
        var status = page.GetByTestId("status");

        await OpenNewAsync(page);
        await RegisterAsync(page, employeeId, "2026-08-01");

        // SCR-WRK-110/COM-SCR-002-10: 確定解除ボタンは、状態が確定のときだけ表示する
        await Expect(status).ToHaveTextAsync("入力中");
        await Expect(unconfirm).ToHaveCountAsync(0);
        await page.GetByLabel("理由").FillAsync("急な出勤");
        await confirm.ClickAsync();
        await Expect(status).ToHaveTextAsync("確定");
        await unconfirm.ClickAsync();

        // SCR-WRK-110-16: 解除後は入力中に戻り、明細を編集できる。理由は残る
        await Expect(status).ToHaveTextAsync("入力中");
        await Expect(page.GetByTestId("confirmed-by")).ToHaveCountAsync(0);
        await Expect(page.GetByLabel("終了時刻 1")).ToBeEnabledAsync();
        await Expect(page.GetByLabel("理由")).ToHaveValueAsync("急な出勤");
        await Expect(unconfirm).ToHaveCountAsync(0);

        // SCR-WRK-110-17: 理由は、画面を開き直しても保存済みの内容を表示する
        await page.GetByRole(AriaRole.Link, new() { Name = "戻る" }).ClickAsync();
        await Expect(page.GetByTestId("total-count")).ToBeVisibleAsync();
        await SelectEmployeeAsync(page, employeeId);
        await page.GetByRole(AriaRole.Button, new() { Name = "検索" }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "2026-08-01" }).ClickAsync();
        await Expect(page.GetByLabel("理由")).ToHaveValueAsync("急な出勤");

        await page.GetByLabel("終了時刻 1").FillAsync("13:00");
        await page.GetByRole(AriaRole.Button, new() { Name = "保存" }).ClickAsync();
        await Expect(confirm).ToBeEnabledAsync();
        await confirm.ClickAsync();
        await Expect(status).ToHaveTextAsync("確定");
        await Expect(page.GetByLabel("終了時刻 1")).ToHaveValueAsync("13:00");
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkActualTest))]
    public async ValueTask 本人は自分の実績と理由を保存できるが_確定はできず_本人以外は権限エラーになる()
    {
        var employeeId = await _fixture.CreateEmployeeAsync("本人三郎", "user");
        var otherId = await _fixture.CreateEmployeeAsync("別の従業員");
        var otherActualId = await _fixture.CreateWorkActualAsync(otherId, new DateOnly(2026, 8, 2));

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();

        await OpenNewAsync(page, "user");

        // SCR-WRK-110/COM-SCR-002-01: 新規モードの従業員には、最初から本人を入れる。本人がいないときは空にする
        await Expect(EmployeeSelect(page)).ToHaveTextAsync($"SPA-{employeeId} 本人三郎");

        // SCR-WRK-110/COM-SCR-002-02: 従業員は、従業員番号か氏名で検索して選ぶ。検索できるのは従業員を管理できる役割の人だけで、ほかの人は本人だけを選べる
        await EmployeeSelect(page).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Option)).ToHaveTextAsync([$"SPA-{employeeId} 本人三郎"]);
        await Expect(page.GetByPlaceholder("従業員番号か氏名で検索")).ToHaveCountAsync(0);
        await Expect(page.GetByLabel("退職した従業員も含める")).ToHaveCountAsync(0);
        await page.Keyboard.PressAsync("Escape");

        await RegisterAsync(page, null, "2026-08-02");
        await page.GetByLabel("理由").FillAsync("急な出勤");
        await page.GetByRole(AriaRole.Button, new() { Name = "保存" }).ClickAsync();
        await _fixture.WaitForWorkActualReasonAsync(employeeId, "急な出勤");

        // SCR-WRK-110-19: 確定ボタンと確定解除ボタンは、その操作を許可された役割がないときは非活性にする
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true })).ToBeDisabledAsync();
        await _fixture.ConfirmWorkActualAsync(employeeId);
        var ownPath = new Uri(page.Url).AbsolutePath;
        await OpenDirectlyAsync(page, _fixture.SpaUrl, ownPath, "user");
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("確定");
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "確定解除" })).ToBeDisabledAsync();

        // SCR-WRK-110-18: 明細と一緒に、理由も保存する
        await Expect(page.GetByLabel("理由")).ToHaveValueAsync("急な出勤");

        // 一覧には、条件を指定しなくても本人の実績だけが表示される
        await page.GetByRole(AriaRole.Link, new() { Name = "戻る" }).ClickAsync();
        await Expect(page.GetByTestId("total-count")).ToHaveTextAsync("1件");
        await Expect(page.GetByTestId("actual-row")).ToContainTextAsync("本人三郎");

        // URL を直接開いても、本人以外の実績は表示されない(読み込み直すとログイン画面を経由する)
        await OpenDirectlyAsync(page, _fixture.SpaUrl, $"/work-actuals/{otherActualId}", "user");

        // SCR-WRK-110/COM-SCR-001-02: 権限エラーのときは、操作する権限がないことを画面上部に表示する
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("この操作を行う権限がありません");
        await Expect(page.GetByTestId("employee")).ToHaveCountAsync(0);
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkActualTest))]
    public async ValueTask 登録できる従業員がいない人には登録を非活性にする()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();

        // test は、どの従業員とも結び付いていない
        await LoginAsync(page, _fixture.SpaUrl, "test", "test");
        await page.RunAndWaitForResponseAsync(
            () => page.GetByRole(AriaRole.Link, new() { Name = "勤務実績の登録" }).ClickAsync(),
            response => response.Url.EndsWith("/api/me/permissions", StringComparison.Ordinal) && response.Ok);

        // SCR-WRK-110/COM-SCR-002-07: 登録できる従業員がいない人(全従業員を対象にできる役割がなく、本人もいない人)には、登録ボタンを非活性にする
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "登録", Exact = true })).ToBeDisabledAsync();
        await page.RunAndWaitForResponseAsync(
            () => page.GetByRole(AriaRole.Link, new() { Name = "戻る" }).ClickAsync(),
            response => response.Url.EndsWith("/api/me/permissions", StringComparison.Ordinal) && response.Ok);

        // SCR-WRK-111/COM-SCR-003-10: 登録画面の登録ボタンが非活性になる人には、新規登録も非活性にする
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = "新規登録" })).ToBeDisabledAsync();
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkActualTest))]
    public async ValueTask 従業員を検索して選べ_選ばなければ登録しない()
    {
        var employeeId = await _fixture.CreateEmployeeAsync("実績選択太郎");
        var retiredId = await _fixture.CreateEmployeeAsync("実績選択花子");
        await _fixture.RetireEmployeeAsync(retiredId, new DateOnly(2026, 3, 31));

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();
        var options = page.GetByRole(AriaRole.Option);

        await LoginAsync(page, _fixture.SpaUrl, "admin", "admin");
        await page.GetByRole(AriaRole.Link, new() { Name = "勤務実績の登録" }).ClickAsync();
        await page.GetByLabel("勤務日").FillAsync("2026-04-20");
        await page.GetByRole(AriaRole.Button, new() { Name = "登録", Exact = true }).ClickAsync();

        // SCR-WRK-110/COM-SCR-002-04: 従業員を選んでいないときは、登録をせず、直す欄を示す
        await Expect(page.GetByText("従業員を選択してください")).ToBeVisibleAsync();
        Assert.EndsWith("/new", page.Url, StringComparison.Ordinal);

        await SearchEmployeeAsync(page, "実績選択");

        // SCR-WRK-110/COM-SCR-002-03: 退職した従業員は、「退職した従業員も含める」を選んだときだけ選択肢に表示する
        await Expect(options).ToHaveTextAsync([$"SPA-{employeeId} 実績選択太郎"]);
        await page.Keyboard.PressAsync("Escape");
        await page.GetByLabel("退職した従業員も含める").ClickAsync();
        await SearchEmployeeAsync(page, "実績選択");
        await Expect(options).ToHaveCountAsync(2);
        await Expect(options.Filter(new() { HasText = "実績選択花子" })).ToContainTextAsync("退職日 2026-03-31");

        // SCR-WRK-110/COM-SCR-002-02: 従業員は、従業員番号か氏名で検索して選ぶ。検索できるのは従業員を管理できる役割の人だけで、ほかの人は本人だけを選べる
        await options.Filter(new() { HasText = "実績選択太郎" }).ClickAsync();
        await Expect(EmployeeSelect(page)).ToHaveTextAsync($"SPA-{employeeId} 実績選択太郎");
        await Expect(page.GetByText("従業員を選択してください")).ToHaveCountAsync(0);
    }

    [Fact(Timeout = 240_000)]
    [Trait("Category", nameof(SpaWorkActualTest))]
    public async ValueTask 日をまたぐ実績を登録でき_時刻の書き方が違えば登録も保存もしない()
    {
        var employeeId = await _fixture.CreateEmployeeAsync("夜勤太郎");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(PlaywrightSettings.DefaultBrowserTypeLaunchOptions());
        await using var context = await browser.NewContextAsync(PlaywrightSettings.DefaultBrowserNewContextOptions());
        PlaywrightSettings.SetDefaultBrowserContext(context);
        var page = await context.NewPageAsync();
        var start = page.GetByLabel("開始時刻 1");
        var end = page.GetByLabel("終了時刻 1");
        var register = page.GetByRole(AriaRole.Button, new() { Name = "登録", Exact = true });

        await LoginAsync(page, _fixture.SpaUrl, "admin", "admin");
        await page.GetByRole(AriaRole.Link, new() { Name = "勤務実績の登録" }).ClickAsync();
        await SelectEmployeeAsync(page, employeeId);
        await page.GetByLabel("勤務日").FillAsync("2026-04-10");
        await page.GetByRole(AriaRole.Button, new() { Name = "行追加" }).ClickAsync();
        await start.FillAsync("22:00");
        await end.FillAsync("29時");
        await register.ClickAsync();

        // SCR-WRK-110/COM-SCR-002-06: 明細の時刻が「時:分」の形でないときは、登録と保存をせず、直す欄を示す
        await Expect(page.Locator("input:invalid")).ToHaveCountAsync(1);
        await Expect(end).ToBeFocusedAsync();
        Assert.EndsWith("/work-actuals/new", page.Url, StringComparison.Ordinal);

        await end.FillAsync("29:01");
        await register.ClickAsync();
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("終了時刻は29:00までにしてください");
        await end.FillAsync("29:00");
        await register.ClickAsync();

        // SCR-WRK-110/COM-SCR-002-05: 明細の時刻は、翌日の時刻を 24 時を超えて入力できる(例: 翌 5:00 は 29:00)
        await Expect(page.GetByTestId("status")).ToHaveTextAsync("入力中");
        await Expect(start).ToHaveValueAsync("22:00");
        await Expect(end).ToHaveValueAsync("29:00");

        await end.FillAsync("");
        await page.GetByRole(AriaRole.Button, new() { Name = "保存" }).ClickAsync();

        // SCR-WRK-110/COM-SCR-002-06: 明細の時刻が「時:分」の形でないときは、登録と保存をせず、直す欄を示す
        await Expect(end).ToBeFocusedAsync();
        await end.FillAsync("28:30");
        await page.GetByRole(AriaRole.Button, new() { Name = "保存" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "確定", Exact = true })).ToBeEnabledAsync();
        await Expect(end).ToHaveValueAsync("28:30");
    }

    /// <summary>
    /// 新規モードで 9:00-12:00 の実績を登録し、詳細モードが表示されるまで待つ。
    /// employeeId が null なら、最初から入っている従業員のまま登録する。
    /// </summary>
    private static async Task RegisterAsync(IPage page, int? employeeId, string workDate)
    {
        if (employeeId is { } id)
        {
            await SelectEmployeeAsync(page, id);
        }

        await page.GetByLabel("勤務日").FillAsync(workDate);
        await AddDetailAsync(page, 1, "09:00", "12:00");
        await page.GetByRole(AriaRole.Button, new() { Name = "登録", Exact = true }).ClickAsync();
        await page.WaitForURLAsync(new Regex(@"/work-actuals/\d+$"), new() { Timeout = 30000 });
    }

    private async Task OpenNewAsync(IPage page, string user = "admin")
    {
        await LoginAsync(page, _fixture.SpaUrl, user, user);
        await page.GetByRole(AriaRole.Link, new() { Name = "勤務実績の登録" }).ClickAsync();
        await WaitForMountAsync(page);
    }

    private static async Task AddDetailAsync(IPage page, int number, string start, string end)
    {
        await page.GetByRole(AriaRole.Button, new() { Name = "行追加" }).ClickAsync();
        await page.GetByLabel($"開始時刻 {number}").FillAsync(start);
        await page.GetByLabel($"終了時刻 {number}").FillAsync(end);
    }
}
