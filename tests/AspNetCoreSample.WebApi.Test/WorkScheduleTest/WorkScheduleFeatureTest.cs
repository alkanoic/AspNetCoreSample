using System.Globalization;

using AspNetCoreSample.DataModel.Models;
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

    [Fact]
    public async Task OP_WRK_002_確定済みはWRK_E010()
    {
        var employeeId = await CreateEmployeeAsync();
        var id = await RegisterAsync(employeeId, Date, Morning);
        await ConfirmAsync(id, 1);

        await AssertSingleErrorAsync("WRK-E010", () => ChangeAsync(id, 2, Afternoon));
    }

    [Fact]
    public async Task OP_WRK_002_対象なしはNotFound()
    {
        await Assert.ThrowsAsync<WorkScheduleNotFoundException>(() => ChangeAsync(int.MaxValue, 1, Morning));
    }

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

    [Fact]
    public async Task OP_WRK_010_詳細取得は明細を開始時刻順に射影する()
    {
        var employeeId = await CreateEmployeeAsync("詳細花子");
        var id = await RegisterAsync(employeeId, Date, Afternoon, Morning);

        await using var db = NewContext();
        var view = await new GetWorkScheduleQuery(db).ExecuteAsync(id, Scope, TestContext.Current.CancellationToken);

        Assert.Equal("詳細花子", view.EmployeeName);
        Assert.Equal([Morning.StartTime, Afternoon.StartTime], view.Details.Select(d => d.StartTime));
        await Assert.ThrowsAsync<WorkScheduleNotFoundException>(
            () => new GetWorkScheduleQuery(db).ExecuteAsync(int.MaxValue, Scope, TestContext.Current.CancellationToken));
    }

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
}
