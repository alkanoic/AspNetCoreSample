using System.Globalization;

using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.WorkActuals;
using AspNetCoreSample.WebApi.Features.WorkTimes;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Test.WorkActualTest;

/// <summary>
/// AGG-WRK-002 勤務実績の通しテスト。設計書のディシジョンテーブルの各行を 1 ケースとして検証する。
/// 従業員ごとに独立したデータを作るため、テスト間でデータは干渉しない。
/// </summary>
public sealed class WorkActualFeatureTest : WorkActualTestBase, IClassFixture<DbFixture>
{
    public WorkActualFeatureTest(DbFixture fixture)
        : base(fixture)
    {
    }

    private static async Task AssertSingleErrorAsync(string expectedCode, Func<Task> action)
    {
        var ex = await Assert.ThrowsAsync<ValidationException>(action);
        var error = Assert.Single(ex.Errors);
        Assert.Equal(expectedCode, error.ErrorCode);
    }

    // DT-WRK-103 登録可否。優先順(E101 → E105 → E104 → E107 → E102 → E103 → E106)を、他の条件も不成立側にして確かめる
    [Theory]
    // DT-WRK-103: N | - | - | - | - | - | - | 不可 | WRK-E101
    [InlineData(false, false, true, true, true, true, true, "WRK-E101")]
    // DT-WRK-103: Y | N | - | - | - | - | - | 不可 | WRK-E105
    [InlineData(true, false, false, true, false, true, false, "WRK-E105")]
    // DT-WRK-103: Y | Y | N | - | - | - | - | 不可 | WRK-E104
    [InlineData(true, true, false, true, false, true, false, "WRK-E104")]
    // DT-WRK-103: Y | Y | Y | Y | - | - | - | 不可 | WRK-E107
    [InlineData(true, true, true, true, true, true, true, "WRK-E107")]
    // DT-WRK-103: Y | Y | Y | N | Y | - | - | 不可 | WRK-E102
    [InlineData(true, true, true, false, true, true, true, "WRK-E102")]
    // DT-WRK-103: Y | Y | Y | N | N | Y | - | 不可 | WRK-E103
    [InlineData(true, true, true, false, false, true, true, "WRK-E103")]
    // DT-WRK-103: Y | Y | Y | N | N | N | Y | 不可 | WRK-E106
    [InlineData(true, true, true, false, false, false, true, "WRK-E106")]
    // DT-WRK-103: Y | Y | Y | N | N | N | N | 可 | -
    [InlineData(true, true, true, false, false, false, false, null)]
    public async Task DT_WRK_103_登録可否(
        bool startBeforeEnd, bool endsByLatest, bool employeeExists, bool afterRetirement, bool sameDayExists, bool overlapped, bool overlapsAdjacentDay,
        string? expectedCode)
    {
        var employeeId = employeeExists ? await CreateEmployeeAsync() : int.MaxValue;
        if (sameDayExists)
        {
            await RegisterActualAsync(employeeId, Date, ActualMorning);
        }

        if (overlapsAdjacentDay)
        {
            await RegisterActualAsync(employeeId, Date.AddDays(-1), new WorkActualDetailInput(WorkTime.At(22, 0), WorkTime.At(29, 0)));
        }

        var details = new List<WorkActualDetailInput>
        {
            startBeforeEnd ? ActualMorning : new(WorkTime.At(10, 0), WorkTime.At(9, 0)),
            new(WorkTime.At(overlapped ? 11 : 13, 0), endsByLatest ? WorkTime.At(18, 0) : WorkTime.At(29, 1)),
        };
        if (overlapsAdjacentDay)
        {
            details.Add(new WorkActualDetailInput(WorkTime.At(4, 0), WorkTime.At(6, 0)));
        }

        await RetireAsync(employeeId, afterRetirement ? Date.AddDays(-1) : Date);
        Task<int> Act() => RegisterActualAsync(employeeId, Date, [.. details]);

        if (expectedCode is null)
        {
            var saved = await LoadActualAsync(await Act());
            Assert.Equal(WorkActualStatus.InProgress, saved.Status);
            Assert.Equal(1, saved.RowVersion);
            Assert.Equal(2, saved.WorkActualDetails.Count);
        }
        else
        {
            await AssertSingleErrorAsync(expectedCode, Act);
        }
    }

    [Fact]
    public async Task 同時登録による一意制約違反はWRK_E102に変換される()
    {
        var employeeId = await CreateEmployeeAsync();
        await RegisterActualAsync(employeeId, Date, ActualMorning);

        // Validator をすり抜けた(同時実行を模した)状態で Saver を直接呼ぶ
        await using var db = NewContext();
        var now = DateTime.Now;
        var duplicated = new WorkActual
        {
            EmployeeId = employeeId,
            WorkDate = Date,
            Status = WorkActualStatus.InProgress,
            DifferenceType = WorkActualDifferenceType.Unscheduled,
            RowVersion = 1,
            CreateAt = now,
            CreateUser = User,
            UpdateAt = now,
            UpdateUser = User,
        };
        var ex = await Assert.ThrowsAsync<WorkActualRuleException>(
            () => new WorkActualSaver(db).InsertAsync(duplicated, TestContext.Current.CancellationToken));
        Assert.Equal("WRK-E102", ex.ErrorCode);
    }

    // DT-WRK-101 差異区分の判定(予定は 9-12 / 13-18 の計 8 時間)
    // DT-WRK-101: N | - | - | 予定外
    [Fact]
    public async Task DT_WRK_101_予定なしは予定外()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);

        var saved = await LoadActualAsync(id);
        Assert.Equal(WorkActualDifferenceType.Unscheduled, saved.DifferenceType);
        Assert.Null(saved.WorkScheduleId);
    }

    // DT-WRK-101: N | - | - | 予定外
    [Fact]
    public async Task DT_WRK_101_下書きの予定は対象にならず予定外()
    {
        var employeeId = await CreateEmployeeAsync();
        await RegisterAsync(employeeId, Date, Morning, Afternoon);

        var saved = await LoadActualAsync(await RegisterActualAsync(employeeId, Date, ActualMorning, ActualAfternoon));

        Assert.Equal(WorkActualDifferenceType.Unscheduled, saved.DifferenceType);
        Assert.Null(saved.WorkScheduleId);
    }

    [Theory]
    // DT-WRK-101: Y | N | N | なし
    [InlineData(9, 12, 13, 18, WorkActualDifferenceType.None)]
    // DT-WRK-101: Y | Y | - | 超過
    [InlineData(9, 12, 13, 19, WorkActualDifferenceType.Over)]
    [InlineData(10, 13, 14, 19, WorkActualDifferenceType.Over)]
    [InlineData(11, 12, 17, 19, WorkActualDifferenceType.Over)]
    // DT-WRK-101: Y | N | Y | 不足
    [InlineData(9, 12, 13, 17, WorkActualDifferenceType.Insufficient)]
    public async Task DT_WRK_101_予定ありの差異区分(int s1, int e1, int s2, int e2, string expected)
    {
        var employeeId = await CreateEmployeeAsync();
        var scheduleId = await CreateConfirmedScheduleAsync(employeeId, Date);

        var id = await RegisterActualAsync(
            employeeId,
            Date,
            new WorkActualDetailInput(WorkTime.At(s1, 0), WorkTime.At(e1, 0)),
            new WorkActualDetailInput(WorkTime.At(s2, 0), WorkTime.At(e2, 0)));

        var saved = await LoadActualAsync(id);
        Assert.Equal(expected, saved.DifferenceType);
        Assert.Equal(scheduleId, saved.WorkScheduleId);
    }

    // EX-WRK-101: 前提: 確定した予定が 9:00〜12:00 と 13:00〜18:00 の、合計 8 時間のとき
    [Theory]
    // EX-WRK-101: 9:00〜12:00 と 13:00〜18:00 | なし | いいえ
    [InlineData("9:00-12:00 13:00-18:00", WorkActualDifferenceType.None, false)]
    // EX-WRK-101: 9:00〜12:00 と 13:00〜18:05 | なし | いいえ
    [InlineData("9:00-12:00 13:00-18:05", WorkActualDifferenceType.None, false)]
    // EX-WRK-101: 9:00〜12:00 と 13:00〜18:06 | 超過 | はい
    [InlineData("9:00-12:00 13:00-18:06", WorkActualDifferenceType.Over, true)]
    // EX-WRK-101: 8:55〜12:00 と 13:00〜18:05 | 超過 | はい
    [InlineData("8:55-12:00 13:00-18:05", WorkActualDifferenceType.Over, true)]
    // EX-WRK-101: 9:00〜12:00 と 13:00〜17:55 | なし | いいえ
    [InlineData("9:00-12:00 13:00-17:55", WorkActualDifferenceType.None, false)]
    // EX-WRK-101: 9:00〜12:00 と 13:00〜17:54 | 不足 | はい
    [InlineData("9:00-12:00 13:00-17:54", WorkActualDifferenceType.Insufficient, true)]
    // EX-WRK-101: 9:05〜12:00 と 13:00〜18:05 | なし | いいえ
    [InlineData("9:05-12:00 13:00-18:05", WorkActualDifferenceType.None, false)]
    // EX-WRK-101: 10:00〜12:00 と 13:00〜19:00 | 超過 | はい
    [InlineData("10:00-12:00 13:00-19:00", WorkActualDifferenceType.Over, true)]
    // EX-WRK-101: 8:00〜12:00 と 13:00〜17:00 | 超過 | はい
    [InlineData("8:00-12:00 13:00-17:00", WorkActualDifferenceType.Over, true)]
    // EX-WRK-101: 9:00〜18:00 | 超過 | はい
    [InlineData("9:00-18:00", WorkActualDifferenceType.Over, true)]
    // EX-WRK-101: 9:00〜10:00 と 10:00〜12:00 と 13:00〜18:00 | なし | いいえ
    [InlineData("9:00-10:00 10:00-12:00 13:00-18:00", WorkActualDifferenceType.None, false)]
    public async Task OP_WRK_101_具体例(string input, string differenceType, bool requiresReason)
    {
        var employeeId = await CreateEmployeeAsync();
        await CreateConfirmedScheduleAsync(employeeId, Date);
        await AssertExampleAsync(employeeId, input, differenceType, requiresReason);
    }

    // EX-WRK-102: 前提: 確定した予定が、日をまたぐ 22:00〜29:00 のとき
    [Theory]
    // EX-WRK-102: 22:00〜29:00 | なし | いいえ
    [InlineData("22:00-29:00", WorkActualDifferenceType.None, false)]
    // EX-WRK-102: 21:54〜29:00 | 超過 | はい
    [InlineData("21:54-29:00", WorkActualDifferenceType.Over, true)]
    // EX-WRK-102: 22:00〜28:54 | 不足 | はい
    [InlineData("22:00-28:54", WorkActualDifferenceType.Insufficient, true)]
    public async Task OP_WRK_101_具体例_日をまたぐ予定(string input, string differenceType, bool requiresReason)
    {
        var employeeId = await CreateEmployeeAsync();
        await ConfirmAsync(await RegisterAsync(employeeId, Date, Night), 1);

        await AssertExampleAsync(employeeId, input, differenceType, requiresReason);
    }

    /// <summary>実績を登録し、差異区分と、確定に理由が必要かどうかを確かめる。</summary>
    private async Task AssertExampleAsync(int employeeId, string input, string differenceType, bool requiresReason)
    {
        var details = input.Split(' ')
            .Select(range => range.Split('-'))
            .Select(times => new WorkActualDetailInput(WorkTime.Parse(times[0]), WorkTime.Parse(times[1])))
            .ToArray();

        var id = await RegisterActualAsync(employeeId, Date, details);

        Assert.Equal(differenceType, (await LoadActualAsync(id)).DifferenceType);
        if (requiresReason)
        {
            await AssertSingleErrorAsync("WRK-E113", () => ConfirmActualAsync(id, 1));
        }
        else
        {
            await ConfirmActualAsync(id, 1);
        }
    }

    // OP-WRK-101/COM-UPD-001-01: 作成者と更新者に、操作した人のユーザー名を記録する。作成日時と更新日時に、登録した日時を記録する
    // OP-WRK-101/COM-UPD-001-02: ROW_VERSION は 1 にする
    // OP-WRK-102/COM-UPD-002-01: 更新者に操作した人のユーザー名を、更新日時に操作した日時を記録する。作成者と作成日時は変えない
    // OP-WRK-102/COM-UPD-002-02: ROW_VERSION に 1 を加える
    // OP-WRK-102/COM-UPD-002-03: 利用者が開いたときの ROW_VERSION と、保存するときの値が違えば、排他エラーにして何も変えない
    // OP-WRK-103/COM-UPD-002-01: 更新者に操作した人のユーザー名を、更新日時に操作した日時を記録する。作成者と作成日時は変えない
    // OP-WRK-103/COM-UPD-002-02: ROW_VERSION に 1 を加える
    // OP-WRK-103/COM-UPD-002-03: 利用者が開いたときの ROW_VERSION と、保存するときの値が違えば、排他エラーにして何も変えない
    // OP-WRK-104/COM-UPD-002-01: 更新者に操作した人のユーザー名を、更新日時に操作した日時を記録する。作成者と作成日時は変えない
    // OP-WRK-104/COM-UPD-002-02: ROW_VERSION に 1 を加える
    // OP-WRK-104/COM-UPD-002-03: 利用者が開いたときの ROW_VERSION と、保存するときの値が違えば、排他エラーにして何も変えない
    [Fact]
    public async Task 登録と更新は_共通の決まりに従う()
    {
        var employeeId = await CreateEmployeeAsync();
        var id = await RegisterActualAsync(employeeId, Date, ActualMorning);

        await AssertCommonUpdateRulesAsync<WorkActualRuleException>(
            ex => ex.ErrorCode,
            "WRK-E111",
            async () =>
            {
                await using var db = NewContext();
                await db.WorkActuals.Where(x => x.Id == id).ExecuteUpdateAsync(
                    s => s.SetProperty(x => x.UpdateAt, LongAgo), TestContext.Current.CancellationToken);
            },
            async () =>
            {
                await using var db = NewContext();
                var saved = await db.WorkActuals.AsNoTracking().Include(x => x.WorkActualDetails)
                    .SingleAsync(x => x.Id == id, TestContext.Current.CancellationToken);
                return new SavedRecord(
                    saved.CreateUser, saved.CreateAt, saved.UpdateUser, saved.UpdateAt, saved.RowVersion,
                    $"{saved.Status} {saved.ConfirmedBy} {saved.ConfirmedAt} {string.Join(',', saved.WorkActualDetails.Select(d => d.StartMinutes).Order())}");
            },
            version => ChangeActualAsync(id, version, ActualAfternoon),
            version => ConfirmActualAsync(id, version, "急な出勤"),
            version => UnconfirmActualAsync(id, version));
    }

    [Fact]
    public async Task 次の日の実績と重なる登録と変更はWRK_E106()
    {
        var employeeId = await CreateEmployeeAsync();
        await RegisterActualAsync(employeeId, Date.AddDays(1), new WorkActualDetailInput(WorkTime.At(4, 0), WorkTime.At(12, 0)));

        await AssertSingleErrorAsync("WRK-E106", () => RegisterActualAsync(employeeId, Date, ActualNight));
        var id = await RegisterActualAsync(employeeId, Date, ActualMorning);
        await AssertSingleErrorAsync("WRK-E105", () => ChangeActualAsync(id, 1, new WorkActualDetailInput(WorkTime.At(22, 0), WorkTime.At(29, 1))));
        await AssertSingleErrorAsync("WRK-E106", () => ChangeActualAsync(id, 1, ActualNight));

        // 予定どうし・実績どうしだけを比べる
        await RegisterAsync(employeeId, Date, Night);
    }

    [Fact]
    public async Task OP_WRK_102_変更は明細を全置換し差異区分を再判定しRowVersionを進める()
    {
        var employeeId = await CreateEmployeeAsync();
        await CreateConfirmedScheduleAsync(employeeId, Date);
        var id = await RegisterActualAsync(employeeId, Date, ActualMorning, ActualAfternoon);
        Assert.Equal(WorkActualDifferenceType.None, (await LoadActualAsync(id)).DifferenceType);

        await ChangeActualAsync(id, 1, ActualMorning);

        var saved = await LoadActualAsync(id);
        Assert.Equal(2, saved.RowVersion);
        Assert.Equal(WorkActualDifferenceType.Insufficient, saved.DifferenceType);
        var detail = Assert.Single(saved.WorkActualDetails);
        Assert.Equal(ActualMorning.StartTime.Minutes, detail.StartMinutes);
    }

    [Fact]
    public async Task OP_WRK_102_RowVersion不一致はWRK_E111で何も更新されない()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);
        await ChangeActualAsync(id, 1, ActualAfternoon); // 別ユーザーが先に更新(RowVersion=2)

        var ex = await Assert.ThrowsAsync<WorkActualRuleException>(() => ChangeActualAsync(id, 1, ActualMorning));

        Assert.Equal("WRK-E111", ex.ErrorCode);
        var saved = await LoadActualAsync(id);
        Assert.Equal(ActualAfternoon.StartTime.Minutes, Assert.Single(saved.WorkActualDetails).StartMinutes); // 先の更新内容のまま
    }

    [Fact]
    public async Task OP_WRK_102_理由を保存し_前後の空白は除き_空なら消す()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);

        await ChangeActualAsync(id, 1, " 急な出勤 ", ActualMorning);
        Assert.Equal("急な出勤", (await LoadActualAsync(id)).Reason);

        await ChangeActualAsync(id, 2, "  ", ActualMorning);
        Assert.Null((await LoadActualAsync(id)).Reason);
    }

    [Fact]
    public async Task OP_WRK_102_理由は200文字までで_超えるとWRK_E115()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);
        var longest = string.Concat(Enumerable.Repeat("😀", 200));

        await ChangeActualAsync(id, 1, $" {longest} ", ActualMorning);
        Assert.Equal(longest, (await LoadActualAsync(id)).Reason);
        await AssertSingleErrorAsync("WRK-E115", () => ChangeActualAsync(id, 2, longest + "あ", ActualMorning));
    }

    [Fact]
    public async Task OP_WRK_102_確定済みはWRK_E110()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);
        await ConfirmActualAsync(id, 1, "理由");

        await AssertSingleErrorAsync("WRK-E110", () => ChangeActualAsync(id, 2, ActualAfternoon));
    }

    [Fact]
    public async Task OP_WRK_102_明細の検証はWRK_E101とWRK_E103()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);

        await AssertSingleErrorAsync(
            "WRK-E101", () => ChangeActualAsync(id, 1, new WorkActualDetailInput(WorkTime.At(10, 0), WorkTime.At(9, 0))));
        await AssertSingleErrorAsync(
            "WRK-E103",
            () => ChangeActualAsync(id, 1, ActualMorning, new WorkActualDetailInput(WorkTime.At(11, 0), WorkTime.At(15, 0))));
    }

    [Fact]
    public async Task OP_WRK_102_対象なしはNotFound()
    {
        await Assert.ThrowsAsync<WorkActualNotFoundException>(() => ChangeActualAsync(int.MaxValue, 1, ActualMorning));
    }

    // DT-WRK-102: 入力中 | Y | 予定外・超過・不足 | 200文字以内 | 可 | -
    [Fact]
    public async Task DT_WRK_102_予定外は理由があれば確定できる()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);

        await ConfirmActualAsync(id, 1, "  急な出勤  ");

        var saved = await LoadActualAsync(id);
        Assert.Equal(WorkActualStatus.Confirmed, saved.Status);
        Assert.Equal("急な出勤", saved.Reason);
        Assert.Equal(User, saved.ConfirmedBy);
        Assert.NotNull(saved.ConfirmedAt);
        Assert.Equal(2, saved.RowVersion);
    }

    // DT-WRK-102: 入力中 | Y | 予定外・超過・不足 | なし | 不可 | WRK-E113
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task DT_WRK_102_予定外は理由なしだとWRK_E113(string? reason)
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);

        await AssertSingleErrorAsync("WRK-E113", () => ConfirmActualAsync(id, 1, reason));
    }

    // DT-WRK-102: 入力中 | Y | - | 201文字以上 | 不可 | WRK-E115
    // 境界値。前後の空白は保存しないため数えない。DB と同じ数え方で、絵文字も 1 文字と数える
    [Theory]
    [InlineData("あ", 200, "", true)]
    [InlineData("あ", 200, "  ", true)]
    [InlineData("😀", 200, "", true)]
    [InlineData("あ", 201, "", false)]
    [InlineData("😀", 201, "", false)]
    public async Task DT_WRK_102_理由は200文字まで(string character, int length, string padding, bool accepted)
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);
        var reason = string.Concat(Enumerable.Repeat(character, length));

        if (accepted)
        {
            await ConfirmActualAsync(id, 1, padding + reason + padding);
            Assert.Equal(reason, (await LoadActualAsync(id)).Reason);
        }
        else
        {
            await AssertSingleErrorAsync("WRK-E115", () => ConfirmActualAsync(id, 1, padding + reason + padding));
        }
    }

    // DT-WRK-102: 入力中 | Y | 予定外・超過・不足 | なし | 不可 | WRK-E113
    // DT-WRK-102: 入力中 | Y | 予定外・超過・不足 | 200文字以内 | 可 | -
    [Theory]
    [InlineData(20, WorkActualDifferenceType.Over)]
    [InlineData(17, WorkActualDifferenceType.Insufficient)]
    public async Task DT_WRK_102_超過と不足は理由がなければWRK_E113で_あれば確定できる(int endHour, string differenceType)
    {
        var employeeId = await CreateEmployeeAsync();
        await CreateConfirmedScheduleAsync(employeeId, Date);
        var id = await RegisterActualAsync(
            employeeId, Date, ActualMorning, new WorkActualDetailInput(WorkTime.At(13, 0), WorkTime.At(endHour, 0)));

        await AssertSingleErrorAsync("WRK-E113", () => ConfirmActualAsync(id, 1));
        await ConfirmActualAsync(id, 1, "事情あり");

        var saved = await LoadActualAsync(id);
        Assert.Equal(differenceType, saved.DifferenceType);
        Assert.Equal(WorkActualStatus.Confirmed, saved.Status);
        Assert.Equal("事情あり", saved.Reason);
    }

    // DT-WRK-102: 入力中 | Y | なし | なし・200文字以内 | 可 | -
    [Theory]
    [InlineData(null)]
    [InlineData("記録のため")]
    public async Task DT_WRK_102_差異なしは理由がなくてもあっても確定できる(string? reason)
    {
        var employeeId = await CreateEmployeeAsync();
        await CreateConfirmedScheduleAsync(employeeId, Date);
        var id = await RegisterActualAsync(employeeId, Date, ActualMorning, ActualAfternoon);

        await ConfirmActualAsync(id, 1, reason);

        var saved = await LoadActualAsync(id);
        Assert.Equal(WorkActualStatus.Confirmed, saved.Status);
        Assert.Equal(reason, saved.Reason);
    }

    // DT-WRK-102: 入力中 | Y | なし | なし・200文字以内 | 可 | -
    [Fact]
    public async Task OP_WRK_103_登録後に予定が確定されたら差異区分を再判定して確定する()
    {
        var employeeId = await CreateEmployeeAsync();
        var id = await RegisterActualAsync(employeeId, Date, ActualMorning, ActualAfternoon);
        var scheduleId = await CreateConfirmedScheduleAsync(employeeId, Date);

        // 登録時は予定外だったが、確定時は予定どおりのため、理由は要らない
        await ConfirmActualAsync(id, 1);

        var saved = await LoadActualAsync(id);
        Assert.Equal(WorkActualDifferenceType.None, saved.DifferenceType);
        Assert.Equal(scheduleId, saved.WorkScheduleId);
    }

    // DT-WRK-102: 入力中 | N | - | - | 不可 | WRK-E112
    [Fact]
    public async Task DT_WRK_102_明細なしはWRK_E112()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date);

        await AssertSingleErrorAsync("WRK-E112", () => ConfirmActualAsync(id, 1, "理由"));
    }

    // DT-WRK-102: 確定 | - | - | - | 不可 | WRK-E114
    [Fact]
    public async Task DT_WRK_102_確定済みはWRK_E114()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);
        await ConfirmActualAsync(id, 1, "理由");

        await AssertSingleErrorAsync("WRK-E114", () => ConfirmActualAsync(id, 2, "理由"));
    }

    [Fact]
    public async Task OP_WRK_103_RowVersion不一致はWRK_E111()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);

        var ex = await Assert.ThrowsAsync<WorkActualRuleException>(() => ConfirmActualAsync(id, 99, "理由"));

        Assert.Equal("WRK-E111", ex.ErrorCode);
        Assert.Equal(WorkActualStatus.InProgress, (await LoadActualAsync(id)).Status);
    }

    [Fact]
    public async Task 予定は実績の登録で更新されず_実績登録後は予定の確定解除ができない()
    {
        var employeeId = await CreateEmployeeAsync();
        var scheduleId = await CreateConfirmedScheduleAsync(employeeId, Date);
        var before = await RowVersionAsync(scheduleId);

        await RegisterActualAsync(employeeId, Date, ActualMorning, ActualAfternoon);

        Assert.Equal(before, await RowVersionAsync(scheduleId));
        var ex = await Assert.ThrowsAsync<ValidationException>(() => UnconfirmAsync(scheduleId, before));
        Assert.Equal("WRK-E014", Assert.Single(ex.Errors).ErrorCode); // DT-WRK-003
    }

    // DT-WRK-104: 確定 | 可 | -
    [Fact]
    public async Task DT_WRK_104_確定は解除でき_直してもう一度確定できる()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);
        await ConfirmActualAsync(id, 1, "急な出勤");

        await UnconfirmActualAsync(id, 2);

        var unconfirmed = await LoadActualAsync(id);
        Assert.Equal(WorkActualStatus.InProgress, unconfirmed.Status);
        Assert.Null(unconfirmed.ConfirmedAt);
        Assert.Null(unconfirmed.ConfirmedBy);
        Assert.Equal("急な出勤", unconfirmed.Reason);
        Assert.Single(unconfirmed.WorkActualDetails);
        Assert.Equal(3, unconfirmed.RowVersion);

        await ChangeActualAsync(id, 3, ActualAfternoon);
        await ConfirmActualAsync(id, 4, "急な出勤(午後)");

        var confirmed = await LoadActualAsync(id);
        Assert.Equal(WorkActualStatus.Confirmed, confirmed.Status);
        Assert.Equal("急な出勤(午後)", confirmed.Reason);
        Assert.Equal(ActualAfternoon.StartTime.Minutes, Assert.Single(confirmed.WorkActualDetails).StartMinutes);
    }

    // DT-WRK-104: 入力中 | 不可 | WRK-E116
    [Fact]
    public async Task DT_WRK_104_入力中はWRK_E116()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);

        await AssertSingleErrorAsync("WRK-E116", () => UnconfirmActualAsync(id, 1));
    }

    [Fact]
    public async Task OP_WRK_104_RowVersion不一致はWRK_E111で確定のまま()
    {
        var id = await RegisterActualAsync(await CreateEmployeeAsync(), Date, ActualMorning);
        await ConfirmActualAsync(id, 1, "急な出勤");

        var ex = await Assert.ThrowsAsync<WorkActualRuleException>(() => UnconfirmActualAsync(id, 1));

        Assert.Equal("WRK-E111", ex.ErrorCode);
        Assert.Equal(WorkActualStatus.Confirmed, (await LoadActualAsync(id)).Status);
    }

    [Fact]
    public async Task OP_WRK_104_存在しない実績はNotFound() =>
        await Assert.ThrowsAsync<WorkActualNotFoundException>(() => UnconfirmActualAsync(int.MaxValue, 1));

    [Fact]
    public async Task OP_WRK_110_詳細取得は予定の時間帯と対比できる()
    {
        var employeeId = await CreateEmployeeAsync("対比花子");
        await CreateConfirmedScheduleAsync(employeeId, Date);
        var withSchedule = await RegisterActualAsync(employeeId, Date, ActualAfternoon, ActualMorning);
        var withoutSchedule = await RegisterActualAsync(employeeId, Date.AddDays(1), ActualMorning);

        await using var db = NewContext();
        var query = new GetWorkActualQuery(db, new WorkActualDifferenceResolver(db));

        var view = await query.ExecuteAsync(withSchedule, Scope, TestContext.Current.CancellationToken);
        Assert.Equal("対比花子", view.EmployeeName);
        Assert.Equal(WorkActualDifferenceType.None, view.DifferenceType);
        Assert.Equal([ActualMorning.StartTime, ActualAfternoon.StartTime], view.Details.Select(d => d.StartTime));
        Assert.Equal([Morning.StartTime, Afternoon.StartTime], view.ScheduledDetails.Select(d => d.StartTime));

        var unscheduled = await query.ExecuteAsync(withoutSchedule, Scope, TestContext.Current.CancellationToken);
        Assert.Empty(unscheduled.ScheduledDetails);

        await Assert.ThrowsAsync<WorkActualNotFoundException>(
            () => query.ExecuteAsync(int.MaxValue, Scope, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OP_WRK_110_入力中の差異区分は現在の予定から判定し_確定後は保存済みの値を返す()
    {
        var employeeId = await CreateEmployeeAsync();
        var inProgress = await RegisterActualAsync(employeeId, Date, ActualMorning);
        var confirmed = await RegisterActualAsync(employeeId, Date.AddDays(1), ActualMorning);
        await ConfirmActualAsync(confirmed, 1, "急な出勤");

        // どちらも、実績の登録より後に予定が確定される
        await CreateConfirmedScheduleAsync(employeeId, Date);
        await CreateConfirmedScheduleAsync(employeeId, Date.AddDays(1));

        await using var db = NewContext();
        var query = new GetWorkActualQuery(db, new WorkActualDifferenceResolver(db));
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal(WorkActualDifferenceType.Insufficient, (await query.ExecuteAsync(inProgress, Scope, ct)).DifferenceType);
        Assert.Equal(WorkActualDifferenceType.Unscheduled, (await query.ExecuteAsync(confirmed, Scope, ct)).DifferenceType);
    }

    [Fact]
    public async Task OP_WRK_111_一覧取得は条件で絞り込み勤務日降順でページングする()
    {
        var employeeId = await CreateEmployeeAsync("一覧三郎");
        foreach (var day in new[] { 1, 2, 3 })
        {
            await RegisterActualAsync(employeeId, new DateOnly(2026, 5, day), ActualMorning, ActualAfternoon);
        }

        var page1 = await ListAsync(new WorkActualSearchCriteria(EmployeeId: employeeId, PageSize: 2));
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal([new DateOnly(2026, 5, 3), new DateOnly(2026, 5, 2)], page1.Items.Select(i => i.WorkDate));
        Assert.All(page1.Items, i => Assert.Equal((2, "一覧三郎"), (i.DetailCount, i.EmployeeName)));

        var page2 = await ListAsync(new WorkActualSearchCriteria(EmployeeId: employeeId, Page: 2, PageSize: 2));
        Assert.Equal([new DateOnly(2026, 5, 1)], page2.Items.Select(i => i.WorkDate));

        var day2 = new DateOnly(2026, 5, 2);
        Assert.Equal(1, (await ListAsync(new WorkActualSearchCriteria(day2, day2, employeeId, WorkActualStatus.InProgress))).TotalCount);
        Assert.Equal(0, (await ListAsync(new WorkActualSearchCriteria(day2, day2, employeeId, WorkActualStatus.Confirmed))).TotalCount);
    }

    [Fact]
    public async Task OP_WRK_111_差異区分は確定した実績だけを対象にする()
    {
        var employeeId = await CreateEmployeeAsync();
        await RegisterActualAsync(employeeId, Date, ActualMorning);
        var confirmed = await RegisterActualAsync(employeeId, Date.AddDays(1), ActualMorning);
        await ConfirmActualAsync(confirmed, 1, "急な出勤");

        // どちらも保存されている差異区分は「予定外」だが、入力中の方は確定時に変わりうるため返さない
        var all = await ListAsync(new WorkActualSearchCriteria(EmployeeId: employeeId));
        Assert.Equal([WorkActualDifferenceType.Unscheduled, null], all.Items.Select(i => i.DifferenceType));

        var unscheduled = await ListAsync(
            new WorkActualSearchCriteria(EmployeeId: employeeId, DifferenceType: WorkActualDifferenceType.Unscheduled));
        Assert.Equal([confirmed], unscheduled.Items.Select(i => i.Id));
        Assert.Equal(
            0, (await ListAsync(new WorkActualSearchCriteria(EmployeeId: employeeId, DifferenceType: WorkActualDifferenceType.Over))).TotalCount);
    }

    private async Task<WorkActualListResult> ListAsync(WorkActualSearchCriteria criteria)
    {
        await using var db = NewContext();
        return await new ListWorkActualsQuery(db).ExecuteAsync(criteria, Scope, TestContext.Current.CancellationToken);
    }
}
