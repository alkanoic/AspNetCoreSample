using System.Globalization;

using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkActuals;
using AspNetCoreSample.WebApi.Features.WorkSchedules;
using AspNetCoreSample.WebApi.Features.WorkTimes;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// AGG-WRK-001 勤務予定の通しテスト。設計書のディシジョンテーブルの各行を 1 ケースとして検証する。
/// 従業員ごとに独立したデータを作るため、テスト間でデータは干渉しない。
/// </summary>
public sealed class WorkScheduleFeatureTest : WorkScheduleTestBase, IClassFixture<DbFixture>
{
    public WorkScheduleFeatureTest(DbFixture fixture)
        : base(fixture)
    {
    }

    private static async Task AssertSingleErrorAsync(string expectedCode, Func<Task> action)
    {
        var ex = await Assert.ThrowsAsync<ValidationException>(action);
        var error = Assert.Single(ex.Errors);
        Assert.Equal(expectedCode, error.ErrorCode);
    }

    // DT-WRK-001 登録可否。"-" の列は、データを作れる範囲で他の条件も不成立側にして優先順位を確かめる
    // (存在しない従業員の予定は FK 制約で作れないため、E004 の行のみ「同一日の予定あり」は false)。
    [Theory]
    // DT-WRK-001: N | - | - | - | - | - | - | 不可 | WRK-E001
    [InlineData(false, false, true, true, true, true, true, "WRK-E001")]
    // DT-WRK-001: Y | N | - | - | - | - | - | 不可 | WRK-E005
    [InlineData(true, false, false, true, false, true, false, "WRK-E005")]
    // DT-WRK-001: Y | Y | N | - | - | - | - | 不可 | WRK-E004
    [InlineData(true, true, false, true, false, true, false, "WRK-E004")]
    // DT-WRK-001: Y | Y | Y | Y | - | - | - | 不可 | WRK-E007
    [InlineData(true, true, true, true, true, true, true, "WRK-E007")]
    // DT-WRK-001: Y | Y | Y | N | Y | - | - | 不可 | WRK-E002
    [InlineData(true, true, true, false, true, true, true, "WRK-E002")]
    // DT-WRK-001: Y | Y | Y | N | N | Y | - | 不可 | WRK-E003
    [InlineData(true, true, true, false, false, true, true, "WRK-E003")]
    // DT-WRK-001: Y | Y | Y | N | N | N | Y | 不可 | WRK-E006
    [InlineData(true, true, true, false, false, false, true, "WRK-E006")]
    // DT-WRK-001: Y | Y | Y | N | N | N | N | 可 | -
    [InlineData(true, true, true, false, false, false, false, null)]
    public async Task DT_WRK_001_登録可否(
        bool startBeforeEnd, bool endsByLatest, bool employeeExists, bool afterRetirement, bool sameDayExists, bool overlapped, bool overlapsAdjacentDay,
        string? expectedCode)
    {
        var employeeId = employeeExists ? await CreateEmployeeAsync() : int.MaxValue;
        if (sameDayExists)
        {
            await RegisterAsync(employeeId, Date, Morning);
        }

        if (overlapsAdjacentDay)
        {
            await RegisterAsync(employeeId, Date.AddDays(-1), new WorkScheduleDetailInput(WorkTime.At(22, 0), WorkTime.At(29, 0)));
        }

        var details = new List<WorkScheduleDetailInput>
        {
            startBeforeEnd ? Morning : new(WorkTime.At(10, 0), WorkTime.At(9, 0)),
            new(WorkTime.At(overlapped ? 11 : 13, 0), endsByLatest ? WorkTime.At(18, 0) : WorkTime.At(29, 1)),
        };
        if (overlapsAdjacentDay)
        {
            details.Add(new WorkScheduleDetailInput(WorkTime.At(4, 0), WorkTime.At(6, 0)));
        }

        await RetireAsync(employeeId, afterRetirement ? Date.AddDays(-1) : Date);
        Task<int> Act() => RegisterAsync(employeeId, Date, [.. details]);

        if (expectedCode is null)
        {
            var id = await Act();
            await using var db = NewContext();
            var saved = await db.WorkSchedules.Include(s => s.WorkScheduleDetails).SingleAsync(s => s.Id == id, TestContext.Current.CancellationToken);
            Assert.Equal(WorkScheduleStatus.Draft, saved.Status);
            Assert.Equal(1, saved.RowVersion);
            Assert.Equal(2, saved.WorkScheduleDetails.Count);
        }
        else
        {
            await AssertSingleErrorAsync(expectedCode, Act);
        }
    }

    // OP-WRK-001: 日をまたぐ勤務は、始まった日の 1 件に、24 時を超える時刻で書く(例: 翌 5:00 は 29:00)。書けるのは翌日の 5:00(29:00)まで
    [Theory]
    // EX-WRK-001: 9:00〜12:00 と 12:00〜15:00 | 登録できる
    [InlineData("9:00-12:00 12:00-15:00", null)]
    // EX-WRK-001: 9:00〜12:00 と 11:00〜15:00 | 登録できない
    [InlineData("9:00-12:00 11:00-15:00", "WRK-E003")]
    // EX-WRK-001: 9:00〜9:00 | 登録できない
    [InlineData("9:00-9:00", "WRK-E001")]
    // EX-WRK-001: 22:00〜29:00 | 登録できる
    [InlineData("22:00-29:00", null)]
    // EX-WRK-001: 22:00〜25:00 と 26:00〜29:00 | 登録できる
    [InlineData("22:00-25:00 26:00-29:00", null)]
    // EX-WRK-001: 22:00〜29:01 | 登録できない
    [InlineData("22:00-29:01", "WRK-E005")]
    // EX-WRK-001: 22:00〜5:00 | 登録できない
    [InlineData("22:00-5:00", "WRK-E001")]
    // EX-WRK-001: なし | 登録できる
    [InlineData("", null)]
    public async Task OP_WRK_001_具体例(string input, string? expectedCode)
    {
        var employeeId = await CreateEmployeeAsync();
        var details = ParseDetails(input);

        if (expectedCode is null)
        {
            Assert.True(await RegisterAsync(employeeId, Date, details) > 0);
        }
        else
        {
            await AssertSingleErrorAsync(expectedCode, () => RegisterAsync(employeeId, Date, details));
        }
    }

    // EX-WRK-002: 前提: 4 月 1 日に 22:00〜29:00 の予定があるとき
    [Theory]
    // EX-WRK-002: 5:00〜12:00 | 登録できる
    [InlineData("5:00-12:00", null)]
    // EX-WRK-002: 4:00〜12:00 | 登録できない
    [InlineData("4:00-12:00", "WRK-E006")]
    public async Task OP_WRK_001_具体例_前の日の予定と重なる(string input, string? expectedCode)
    {
        var employeeId = await CreateEmployeeAsync();
        await RegisterAsync(employeeId, Date, Night);
        Task<int> Act() => RegisterAsync(employeeId, Date.AddDays(1), ParseDetails(input));

        if (expectedCode is null)
        {
            Assert.True(await Act() > 0);
        }
        else
        {
            await AssertSingleErrorAsync(expectedCode, Act);
        }
    }

    private static WorkScheduleDetailInput[] ParseDetails(string input) =>
        input.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(range => range.Split('-'))
            .Select(times => new WorkScheduleDetailInput(WorkTime.Parse(times[0]), WorkTime.Parse(times[1])))
            .ToArray();

    // OP-WRK-001/COM-UPD-001-01: 作成者と更新者に、操作した人のユーザー名を記録する。作成日時と更新日時に、登録した日時を記録する
    // OP-WRK-001/COM-UPD-001-02: ROW_VERSION は 1 にする
    // OP-WRK-002/COM-UPD-002-01: 更新者に操作した人のユーザー名を、更新日時に操作した日時を記録する。作成者と作成日時は変えない
    // OP-WRK-002/COM-UPD-002-02: ROW_VERSION に 1 を加える
    // OP-WRK-002/COM-UPD-002-03: 利用者が開いたときの ROW_VERSION と、保存するときの値が違えば、排他エラーにして何も変えない
    // OP-WRK-003/COM-UPD-002-01: 更新者に操作した人のユーザー名を、更新日時に操作した日時を記録する。作成者と作成日時は変えない
    // OP-WRK-003/COM-UPD-002-02: ROW_VERSION に 1 を加える
    // OP-WRK-003/COM-UPD-002-03: 利用者が開いたときの ROW_VERSION と、保存するときの値が違えば、排他エラーにして何も変えない
    // OP-WRK-004/COM-UPD-002-01: 更新者に操作した人のユーザー名を、更新日時に操作した日時を記録する。作成者と作成日時は変えない
    // OP-WRK-004/COM-UPD-002-02: ROW_VERSION に 1 を加える
    // OP-WRK-004/COM-UPD-002-03: 利用者が開いたときの ROW_VERSION と、保存するときの値が違えば、排他エラーにして何も変えない
    [Fact]
    public async Task 登録と更新は_共通の決まりに従う()
    {
        var employeeId = await CreateEmployeeAsync();
        var id = await RegisterAsync(employeeId, Date, Morning);

        await AssertCommonUpdateRulesAsync<WorkScheduleRuleException>(
            ex => ex.ErrorCode,
            "WRK-E011",
            async () =>
            {
                await using var db = NewContext();
                await db.WorkSchedules.Where(x => x.Id == id).ExecuteUpdateAsync(
                    s => s.SetProperty(x => x.UpdateAt, LongAgo), TestContext.Current.CancellationToken);
            },
            async () =>
            {
                await using var db = NewContext();
                var saved = await db.WorkSchedules.AsNoTracking().Include(x => x.WorkScheduleDetails)
                    .SingleAsync(x => x.Id == id, TestContext.Current.CancellationToken);
                return new SavedRecord(
                    saved.CreateUser, saved.CreateAt, saved.UpdateUser, saved.UpdateAt, saved.RowVersion,
                    $"{saved.Status} {saved.ConfirmedBy} {saved.ConfirmedAt} {string.Join(',', saved.WorkScheduleDetails.Select(d => d.StartMinutes).Order())}");
            },
            version => ChangeAsync(id, version, Afternoon),
            version => ConfirmAsync(id, version),
            version => UnconfirmAsync(id, version));
    }

    // OP-WRK-001: 同じ人の予定は、前の日や次の日の予定とも、時間帯が重ならないようにする
    [Fact]
    public async Task 次の日の予定と重なる登録と変更はWRK_E006()
    {
        var employeeId = await CreateEmployeeAsync();
        var early = new WorkScheduleDetailInput(WorkTime.At(4, 0), WorkTime.At(12, 0));
        await RegisterAsync(employeeId, Date.AddDays(1), early);

        await AssertSingleErrorAsync("WRK-E006", () => RegisterAsync(employeeId, Date, Night));
        var id = await RegisterAsync(employeeId, Date, Morning);
        await AssertSingleErrorAsync("WRK-E005", () => ChangeAsync(id, 1, new WorkScheduleDetailInput(WorkTime.At(22, 0), WorkTime.At(29, 1))));
        await AssertSingleErrorAsync("WRK-E006", () => ChangeAsync(id, 1, Night));
        await ChangeAsync(id, 1, new WorkScheduleDetailInput(WorkTime.At(22, 0), WorkTime.At(28, 0)));

        // 2 日離れた日と、ほかの従業員の予定とは比べない
        await RegisterAsync(employeeId, Date.AddDays(3), early);
        await RegisterAsync(await CreateEmployeeAsync(), Date, Night);
    }

    [Theory]
    [InlineData("0001-01-01")]
    [InlineData("9999-12-31")]
    public async Task 前後の日がない勤務日でも登録できる(string date)
    {
        Assert.True(await RegisterAsync(await CreateEmployeeAsync(), DateOnly.Parse(date, CultureInfo.InvariantCulture), Morning) > 0);
    }

    [Fact]
    public async Task 明細が隣接しているだけなら重複とみなさない()
    {
        var employeeId = await CreateEmployeeAsync();
        var id = await RegisterAsync(employeeId, Date,
            new WorkScheduleDetailInput(WorkTime.At(9, 0), WorkTime.At(12, 0)),
            new WorkScheduleDetailInput(WorkTime.At(12, 0), WorkTime.At(15, 0)));
        Assert.True(id > 0);
    }

    [Fact]
    public async Task 同時登録による一意制約違反はWRK_E002に変換される()
    {
        var employeeId = await CreateEmployeeAsync();
        await RegisterAsync(employeeId, Date, Morning);

        // Validator をすり抜けた(同時実行を模した)状態で Saver を直接呼ぶ
        await using var db = NewContext();
        var now = DateTime.Now;
        var duplicated = new WorkSchedule
        {
            EmployeeId = employeeId,
            WorkDate = Date,
            Status = WorkScheduleStatus.Draft,
            RowVersion = 1,
            CreateAt = now,
            CreateUser = User,
            UpdateAt = now,
            UpdateUser = User,
        };
        var ex = await Assert.ThrowsAsync<WorkScheduleRuleException>(
            () => new WorkScheduleSaver(db).InsertAsync(duplicated, TestContext.Current.CancellationToken));
        Assert.Equal("WRK-E002", ex.ErrorCode);
    }

    [Fact]
    public async Task OP_WRK_002_変更は明細を全置換しRowVersionを進める()
    {
        var employeeId = await CreateEmployeeAsync();
        var id = await RegisterAsync(employeeId, Date, Morning, Afternoon);

        await ChangeAsync(id, 1, new WorkScheduleDetailInput(WorkTime.At(10, 0), WorkTime.At(16, 0)));

        await using var db = NewContext();
        var saved = await db.WorkSchedules.Include(s => s.WorkScheduleDetails).SingleAsync(s => s.Id == id, TestContext.Current.CancellationToken);
        Assert.Equal(2, saved.RowVersion);
        var detail = Assert.Single(saved.WorkScheduleDetails);
        Assert.Equal(WorkTime.At(10, 0).Minutes, detail.StartMinutes);
    }

    [Fact]
    public async Task OP_WRK_002_RowVersion不一致はWRK_E011で何も更新されない()
    {
        var employeeId = await CreateEmployeeAsync();
        var id = await RegisterAsync(employeeId, Date, Morning);
        await ChangeAsync(id, 1, Afternoon); // 別ユーザーが先に更新(RowVersion=2)

        var ex = await Assert.ThrowsAsync<WorkScheduleRuleException>(() => ChangeAsync(id, 1, Morning));

        Assert.Equal("WRK-E011", ex.ErrorCode);
        await using var db = NewContext();
        var detail = await db.WorkScheduleDetails.SingleAsync(d => d.WorkScheduleId == id, TestContext.Current.CancellationToken);
        Assert.Equal(WorkTime.At(13, 0).Minutes, detail.StartMinutes); // 先の更新内容のまま(全置換がロールバックされている)
    }

    // OP-WRK-002: 変更できるのは下書きの予定だけ。確定した予定は変更できない → WRK-E010
    [Fact]
    public async Task OP_WRK_002_確定済みはWRK_E010()
    {
        var employeeId = await CreateEmployeeAsync();
        var id = await RegisterAsync(employeeId, Date, Morning);
        await ConfirmAsync(id, 1);

        await AssertSingleErrorAsync("WRK-E010", () => ChangeAsync(id, 2, Afternoon));
    }

    // OP-WRK-002: 変更できるのは明細だけ。従業員と勤務日は変更できない。退職日より後の予定が残っているときも、明細を変更できる
    [Fact]
    public async Task OP_WRK_002_退職日より後の予定も_明細だけを変更できる()
    {
        var employeeId = await CreateEmployeeAsync();
        var id = await RegisterAsync(employeeId, Date, Morning);
        await RetireAsync(employeeId, Date.AddDays(-1));

        await ChangeAsync(id, 1, Afternoon);

        await using var db = NewContext();
        var saved = await db.WorkSchedules.Include(s => s.WorkScheduleDetails).SingleAsync(s => s.Id == id, TestContext.Current.CancellationToken);
        Assert.Equal((employeeId, Date), (saved.EmployeeId, saved.WorkDate));
        Assert.Equal(Afternoon.StartTime.Minutes, Assert.Single(saved.WorkScheduleDetails).StartMinutes);
    }

    // OP-WRK-002: 明細の条件は登録と同じ → WRK-E001、WRK-E003、WRK-E005、WRK-E006
    [Theory]
    [InlineData("12:00-9:00", "WRK-E001")]
    [InlineData("9:00-12:00 11:00-15:00", "WRK-E003")]
    [InlineData("22:00-29:01", "WRK-E005")]
    [InlineData("22:00-29:00", "WRK-E006")]
    public async Task OP_WRK_002_明細の条件は登録と同じ(string input, string expectedCode)
    {
        var employeeId = await CreateEmployeeAsync();
        await RegisterAsync(employeeId, Date.AddDays(1), new WorkScheduleDetailInput(WorkTime.At(4, 0), WorkTime.At(12, 0)));
        var id = await RegisterAsync(employeeId, Date, Morning);

        await AssertSingleErrorAsync(expectedCode, () => ChangeAsync(id, 1, ParseDetails(input)));
    }

    [Fact]
    public async Task OP_WRK_002_対象なしはNotFound()
    {
        await Assert.ThrowsAsync<WorkScheduleNotFoundException>(() => ChangeAsync(int.MaxValue, 1, Morning));
    }

    // OP-WRK-003: 確定すると、確定した日時と人を記録する
    // DT-WRK-002: 下書き | Y | 可 | -
    [Fact]
    public async Task DT_WRK_002_下書きで明細ありは確定できる()
    {
        var id = await RegisterAsync(await CreateEmployeeAsync(), Date, Morning);

        await ConfirmAsync(id, 1);

        await using var db = NewContext();
        var saved = await db.WorkSchedules.SingleAsync(s => s.Id == id, TestContext.Current.CancellationToken);
        Assert.Equal(WorkScheduleStatus.Confirmed, saved.Status);
        Assert.Equal(User, saved.ConfirmedBy);
        Assert.NotNull(saved.ConfirmedAt);
        Assert.Equal(2, saved.RowVersion);
    }

    // OP-WRK-001: 明細がなくても登録できる(確定はできない)
    // DT-WRK-002: 下書き | N | 不可 | WRK-E012
    [Fact]
    public async Task DT_WRK_002_下書きで明細なしはWRK_E012()
    {
        var id = await RegisterAsync(await CreateEmployeeAsync(), Date);

        await AssertSingleErrorAsync("WRK-E012", () => ConfirmAsync(id, 1));
    }

    // DT-WRK-002: 確定 | - | 不可 | WRK-E013
    [Fact]
    public async Task DT_WRK_002_確定済みはWRK_E013()
    {
        var id = await RegisterAsync(await CreateEmployeeAsync(), Date, Morning);
        await ConfirmAsync(id, 1);

        await AssertSingleErrorAsync("WRK-E013", () => ConfirmAsync(id, 2));
    }

    // OP-WRK-004: 確定解除すると、確定した日時と人の記録は消える
    // DT-WRK-003: 確定 | N | 可 | -
    [Fact]
    public async Task DT_WRK_003_確定で実績なしは解除できる()
    {
        var id = await RegisterAsync(await CreateEmployeeAsync(), Date, Morning);
        await ConfirmAsync(id, 1);

        await UnconfirmAsync(id, 2);

        await using var db = NewContext();
        var saved = await db.WorkSchedules.SingleAsync(s => s.Id == id, TestContext.Current.CancellationToken);
        Assert.Equal(WorkScheduleStatus.Draft, saved.Status);
        Assert.Null(saved.ConfirmedAt);
        Assert.Null(saved.ConfirmedBy);
        Assert.Equal(3, saved.RowVersion);
    }

    // DT-WRK-003: 確定 | Y | 不可 | WRK-E014
    [Fact]
    public async Task DT_WRK_003_確定で実績ありはWRK_E014()
    {
        var employeeId = await CreateEmployeeAsync();
        var id = await RegisterAsync(employeeId, Date, Morning);
        await ConfirmAsync(id, 1);
        await using (var db = NewContext())
        {
            var now = DateTime.Now;
            db.WorkActuals.Add(new WorkActual
            {
                EmployeeId = employeeId,
                WorkDate = Date,
                WorkScheduleId = id,
                Status = WorkActualStatus.InProgress,
                DifferenceType = WorkActualDifferenceType.None,
                RowVersion = 1,
                CreateAt = now,
                CreateUser = User,
                UpdateAt = now,
                UpdateUser = User,
            });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await AssertSingleErrorAsync("WRK-E014", () => UnconfirmAsync(id, 2));
    }

    // DT-WRK-003: 下書き | - | 不可 | WRK-E015
    [Fact]
    public async Task DT_WRK_003_下書きはWRK_E015()
    {
        var id = await RegisterAsync(await CreateEmployeeAsync(), Date, Morning);

        await AssertSingleErrorAsync("WRK-E015", () => UnconfirmAsync(id, 1));
    }

    // OP-WRK-010: 1 件の予定の、従業員・勤務日・状態・明細(開始時刻の早い順)・確定した人を見られる
    [Fact]
    public async Task OP_WRK_010_詳細取得は明細を開始時刻順に射影する()
    {
        var employeeId = await CreateEmployeeAsync("詳細花子");
        var id = await RegisterAsync(employeeId, Date, Afternoon, Morning);
        await ConfirmAsync(id, 1);

        await using var db = NewContext();
        var view = await new GetWorkScheduleQuery(db).ExecuteAsync(id, Scope, TestContext.Current.CancellationToken);

        Assert.Equal(
            (employeeId, "詳細花子", Date, WorkScheduleStatus.Confirmed, User),
            (view.EmployeeId, view.EmployeeName, view.WorkDate, view.Status, view.ConfirmedBy));
        Assert.Equal(
            [(Morning.StartTime, Morning.EndTime), (Afternoon.StartTime, Afternoon.EndTime)],
            view.Details.Select(d => (d.StartTime, d.EndTime)));
        await Assert.ThrowsAsync<WorkScheduleNotFoundException>(
            () => new GetWorkScheduleQuery(db).ExecuteAsync(int.MaxValue, Scope, TestContext.Current.CancellationToken));
    }

    // OP-WRK-011: 勤務日の新しい順に並べる
    [Fact]
    public async Task OP_WRK_011_一覧取得は条件で絞り込み勤務日降順でページングする()
    {
        var employeeId = await CreateEmployeeAsync("一覧次郎");
        foreach (var day in new[] { 1, 2, 3 })
        {
            await RegisterAsync(employeeId, new DateOnly(2026, 5, day), Morning, Afternoon);
        }

        await using var db = NewContext();
        var query = new ListWorkSchedulesQuery(db);

        var page1 = await query.ExecuteAsync(new WorkScheduleSearchCriteria(EmployeeId: employeeId, PageSize: 2), Scope, TestContext.Current.CancellationToken);
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal([new DateOnly(2026, 5, 3), new DateOnly(2026, 5, 2)], page1.Items.Select(i => i.WorkDate));
        Assert.All(page1.Items, i => Assert.Equal(2, i.DetailCount));
        Assert.All(page1.Items, i => Assert.Equal("一覧次郎", i.EmployeeName));

        var page2 = await query.ExecuteAsync(new WorkScheduleSearchCriteria(EmployeeId: employeeId, Page: 2, PageSize: 2), Scope, TestContext.Current.CancellationToken);
        Assert.Equal([new DateOnly(2026, 5, 1)], page2.Items.Select(i => i.WorkDate));

        var ranged = await query.ExecuteAsync(
            new WorkScheduleSearchCriteria(new DateOnly(2026, 5, 2), new DateOnly(2026, 5, 2), employeeId, WorkScheduleStatus.Draft),
            Scope, TestContext.Current.CancellationToken);
        Assert.Equal(1, ranged.TotalCount);
    }

    // OP-WRK-011: 期間・従業員・状態で絞り込める。条件を指定しなければ、見られる予定をすべて表示する
    [Fact]
    public async Task OP_WRK_011_期間と従業員と状態で絞り込める()
    {
        // 条件を指定しない場合も件数が決まるよう、この従業員の本人として見る
        var loginUserName = Guid.NewGuid().ToString("N");
        var employeeId = await CreateEmployeeAsync(loginUserName: loginUserName);
        var ids = new List<int>();
        foreach (var day in new[] { 1, 2, 3 })
        {
            ids.Add(await RegisterAsync(employeeId, new DateOnly(2026, 5, day), Morning));
        }

        await ConfirmAsync(ids[0], 1);
        var otherId = await RegisterAsync(await CreateEmployeeAsync(), new DateOnly(2026, 5, 1), Morning);

        await using var db = NewContext();
        async Task<int[]> ListAsync(WorkScheduleSearchCriteria criteria, EmployeeScope scope) =>
            (await new ListWorkSchedulesQuery(db).ExecuteAsync(criteria, scope, TestContext.Current.CancellationToken))
                .Items.Select(i => i.Id).Order().ToArray();
        var own = EmployeeScope.Own(loginUserName);

        Assert.Equal(ids, await ListAsync(new WorkScheduleSearchCriteria(), own));
        Assert.Equal(ids[1..], await ListAsync(new WorkScheduleSearchCriteria(From: new DateOnly(2026, 5, 2)), own));
        Assert.Equal(ids[..2], await ListAsync(new WorkScheduleSearchCriteria(To: new DateOnly(2026, 5, 2)), own));
        Assert.Equal([ids[0]], await ListAsync(new WorkScheduleSearchCriteria(Status: WorkScheduleStatus.Confirmed), own));
        Assert.Equal(ids[1..], await ListAsync(new WorkScheduleSearchCriteria(Status: WorkScheduleStatus.Draft), own));

        var filtered = await ListAsync(new WorkScheduleSearchCriteria(EmployeeId: employeeId), EmployeeScope.All);
        Assert.Equal(ids, filtered);
        Assert.DoesNotContain(otherId, filtered);
    }
}
