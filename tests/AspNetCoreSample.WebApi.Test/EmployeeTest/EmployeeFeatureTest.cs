using AspNetCoreSample.WebApi.Features.Employees;
using AspNetCoreSample.WebApi.Test.WorkScheduleTest;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Test.EmployeeTest;

/// <summary>
/// AGG-EMP-001 従業員の通しテスト。設計書のディシジョンテーブルの各行を 1 ケースとして検証する。
/// </summary>
public sealed class EmployeeFeatureTest : EmployeeTestBase, IClassFixture<DbFixture>
{
    public EmployeeFeatureTest(DbFixture fixture)
        : base(fixture)
    {
    }

    private static async Task AssertSingleErrorAsync(string expectedCode, Func<Task> action)
    {
        var ex = await Assert.ThrowsAsync<ValidationException>(action);
        Assert.Equal(expectedCode, Assert.Single(ex.Errors).ErrorCode);
    }

    private static async Task AssertRuleErrorAsync(string expectedCode, Func<Task> action) =>
        Assert.Equal(expectedCode, (await Assert.ThrowsAsync<EmployeeRuleException>(action)).ErrorCode);

    private static string NewUserName() => $"user-{Guid.NewGuid():N}";

    // DT-EMP-001 登録可否。"-" の列は不成立側にして優先順位を確かめる
    // (書き方が正しくない番号の従業員は作れないため、E001 の行の「同じ従業員番号」は false)
    [Theory]
    // DT-EMP-001: N | - | - | 不可 | EMP-E001
    [InlineData(false, false, false, "EMP-E001")]
    // DT-EMP-001: Y | N | - | 不可 | EMP-E002
    [InlineData(true, false, true, "EMP-E002")]
    // DT-EMP-001: Y | Y | Y | 不可 | EMP-E003
    [InlineData(true, true, true, "EMP-E003")]
    // DT-EMP-001: Y | Y | N | 可 | -
    [InlineData(true, true, false, null)]
    public async Task DT_EMP_001_登録可否(bool validNumber, bool validName, bool numberExists, string? expectedCode)
    {
        var number = validNumber ? TestEmployeeNumber.Next() : "a-1";
        if (numberExists)
        {
            await RegisterEmployeeAsync(number);
        }

        Task<int> Act() => RegisterEmployeeAsync(number, validName ? " 山田 太郎 " : "  ");

        if (expectedCode is not null)
        {
            await AssertSingleErrorAsync(expectedCode, Act);
            return;
        }

        var saved = await LoadEmployeeAsync(await Act());
        Assert.Equal((number, "山田 太郎", 1, User), (saved.EmployeeNumber, saved.EmployeeName, saved.RowVersion, saved.CreateUser));
        Assert.Null(saved.RetirementDate);
        Assert.Null(saved.LoginUserName);
    }

    // 設計書の具体例に、長さの境界と書き方の誤りを加える
    [Theory]
    // EX-EMP-001: 0012 | 登録できる
    [InlineData("0012", true)]
    [InlineData("12", true)]
    // EX-EMP-001: A-0012 | 登録できる
    [InlineData("A-0012", true)]
    // EX-EMP-001: a-0012 | 登録できない
    [InlineData("a-0012", false)]
    // EX-EMP-001: 空欄 | 登録できない
    [InlineData("", false)]
    [InlineData("12345678901234567890", true)]
    [InlineData("123456789012345678901", false)]
    [InlineData("１２", false)]
    [InlineData("13\n", false)]
    public async Task OP_EMP_001_具体例(string number, bool expected)
    {
        if (expected)
        {
            Assert.True(await RegisterEmployeeAsync(number) > 0);
        }
        else
        {
            await AssertSingleErrorAsync("EMP-E001", () => RegisterEmployeeAsync(number));
        }
    }

    [Fact]
    public async Task 氏名は100文字まで()
    {
        Assert.True(await RegisterEmployeeAsync(TestEmployeeNumber.Next(), new string('あ', 100)) > 0);
        await AssertSingleErrorAsync("EMP-E002", () => RegisterEmployeeAsync(TestEmployeeNumber.Next(), new string('あ', 101)));
    }

    [Fact]
    public async Task OP_EMP_002_番号と氏名と退職日を変更し_空欄で退職日を消せる()
    {
        var id = await RegisterEmployeeAsync(TestEmployeeNumber.Next());
        await LinkUserAsync(id, 1, "x-user", "x-user");
        var number = TestEmployeeNumber.Next();

        await ChangeEmployeeAsync(id, 2, number, "改名", Date);
        var saved = await LoadEmployeeAsync(id);
        Assert.Equal((number, "改名", Date, 3), (saved.EmployeeNumber, saved.EmployeeName, saved.RetirementDate, saved.RowVersion));
        Assert.Equal("x-user", saved.LoginUserName);

        // 番号を変えない変更は、自分自身との重複にならない
        await ChangeEmployeeAsync(id, 3, number, "改名");
        Assert.Null((await LoadEmployeeAsync(id)).RetirementDate);
    }

    [Fact]
    public async Task OP_EMP_002_入力の条件は登録と同じ()
    {
        var other = TestEmployeeNumber.Next();
        await RegisterEmployeeAsync(other);
        var number = TestEmployeeNumber.Next();
        var id = await RegisterEmployeeAsync(number);

        await AssertSingleErrorAsync("EMP-E001", () => ChangeEmployeeAsync(id, 1, "a", ""));
        await AssertSingleErrorAsync("EMP-E002", () => ChangeEmployeeAsync(id, 1, other, ""));
        await AssertSingleErrorAsync("EMP-E003", () => ChangeEmployeeAsync(id, 1, other));
        Assert.Equal(number, (await LoadEmployeeAsync(id)).EmployeeNumber);
    }

    [Fact]
    public async Task OP_EMP_002_退職日より後の勤務があっても退職日を登録でき_勤務は残る()
    {
        var number = TestEmployeeNumber.Next();
        var id = await RegisterEmployeeAsync(number);
        var scheduleId = await RegisterAsync(id, Date, Morning);

        await ChangeEmployeeAsync(id, 1, number, retirementDate: Date.AddDays(-1));

        // 残った予定は変更できる
        await ChangeAsync(scheduleId, 1);
        Assert.Equal(2, await RowVersionAsync(scheduleId));
    }

    [Fact]
    public async Task ほかの人が更新していたらEMP_E010で何も更新されない()
    {
        var number = TestEmployeeNumber.Next();
        var id = await RegisterEmployeeAsync(number);
        var user = NewUserName();
        await LinkUserAsync(id, 1, user, user);

        await AssertRuleErrorAsync("EMP-E010", () => ChangeEmployeeAsync(id, 1, number, "上書き"));
        await AssertRuleErrorAsync("EMP-E010", () => LinkUserAsync(id, 1, "other", "other"));
        await AssertRuleErrorAsync("EMP-E010", () => UnlinkUserAsync(id, 1));

        var saved = await LoadEmployeeAsync(id);
        Assert.Equal(("テスト太郎", user, 2), (saved.EmployeeName, saved.LoginUserName, saved.RowVersion));
    }

    // OP-EMP-001/COM-UPD-001-01: 作成者と更新者に、操作した人のユーザー名を記録する。作成日時と更新日時に、登録した日時を記録する
    // OP-EMP-001/COM-UPD-001-02: ROW_VERSION は 1 にする
    // OP-EMP-002/COM-UPD-002-01: 更新者に操作した人のユーザー名を、更新日時に操作した日時を記録する。作成者と作成日時は変えない
    // OP-EMP-002/COM-UPD-002-02: ROW_VERSION に 1 を加える
    // OP-EMP-002/COM-UPD-002-03: 利用者が開いたときの ROW_VERSION と、保存するときの値が違えば、排他エラーにして何も変えない
    // OP-EMP-003/COM-UPD-002-01: 更新者に操作した人のユーザー名を、更新日時に操作した日時を記録する。作成者と作成日時は変えない
    // OP-EMP-003/COM-UPD-002-02: ROW_VERSION に 1 を加える
    // OP-EMP-003/COM-UPD-002-03: 利用者が開いたときの ROW_VERSION と、保存するときの値が違えば、排他エラーにして何も変えない
    // OP-EMP-004/COM-UPD-002-01: 更新者に操作した人のユーザー名を、更新日時に操作した日時を記録する。作成者と作成日時は変えない
    // OP-EMP-004/COM-UPD-002-02: ROW_VERSION に 1 を加える
    // OP-EMP-004/COM-UPD-002-03: 利用者が開いたときの ROW_VERSION と、保存するときの値が違えば、排他エラーにして何も変えない
    [Fact]
    public async Task 登録と更新は_共通の決まりに従う()
    {
        var number = TestEmployeeNumber.Next();
        var id = await RegisterEmployeeAsync(number);
        var user = NewUserName();

        await AssertCommonUpdateRulesAsync<EmployeeRuleException>(
            ex => ex.ErrorCode,
            "EMP-E010",
            async () =>
            {
                await using var db = NewContext();
                await db.Employees.Where(x => x.Id == id).ExecuteUpdateAsync(
                    s => s.SetProperty(x => x.UpdateAt, LongAgo), TestContext.Current.CancellationToken);
            },
            async () =>
            {
                await using var db = NewContext();
                var saved = await db.Employees.AsNoTracking().SingleAsync(x => x.Id == id, TestContext.Current.CancellationToken);
                return new SavedRecord(
                    saved.CreateUser, saved.CreateAt, saved.UpdateUser, saved.UpdateAt, saved.RowVersion,
                    $"{saved.EmployeeNumber} {saved.EmployeeName} {saved.RetirementDate} {saved.LoginUserName}");
            },
            version => ChangeEmployeeAsync(id, version, number, "改名"),
            version => LinkUserAsync(id, version, user, user),
            version => UnlinkUserAsync(id, version));
    }

    [Fact]
    public async Task 対象なしはNotFound()
    {
        await Assert.ThrowsAsync<EmployeeNotFoundException>(() => ChangeEmployeeAsync(int.MaxValue, 1, "1"));
        await Assert.ThrowsAsync<EmployeeNotFoundException>(() => LinkUserAsync(int.MaxValue, 1, "a", "a"));
        await Assert.ThrowsAsync<EmployeeNotFoundException>(() => UnlinkUserAsync(int.MaxValue, 1));
        await using var db = NewContext();
        await Assert.ThrowsAsync<EmployeeNotFoundException>(() => new GetEmployeeQuery(db).ExecuteAsync(int.MaxValue, Ct));
    }

    [Theory]
    // DT-EMP-002: N | - | 不可 | EMP-E011
    [InlineData(false, true, "EMP-E011")]
    // DT-EMP-002: Y | Y | 不可 | EMP-E012
    [InlineData(true, true, "EMP-E012")]
    // DT-EMP-002: Y | N | 可 | -
    [InlineData(true, false, null)]
    public async Task DT_EMP_002_結び付け可否(bool userExists, bool linkedToAnother, string? expectedCode)
    {
        var user = NewUserName();
        if (linkedToAnother)
        {
            await LinkUserAsync(await RegisterEmployeeAsync(TestEmployeeNumber.Next()), 1, user, user);
        }

        var id = await RegisterEmployeeAsync(TestEmployeeNumber.Next());

        // 大文字で入力しても、保存されている表記で結び付く
        Task Act() => LinkUserAsync(id, 1, $" {user.ToUpperInvariant()} ", userExists ? user : null);

        if (expectedCode is null)
        {
            await Act();
            Assert.Equal(user, (await LoadEmployeeAsync(id)).LoginUserName);
        }
        else
        {
            await AssertSingleErrorAsync(expectedCode, Act);
            Assert.Null((await LoadEmployeeAsync(id)).LoginUserName);
        }
    }

    [Fact]
    public async Task 結び付けは置き換えと解除ができ_解除したユーザーは別の従業員に結び付けられる()
    {
        var (first, second) = (NewUserName(), NewUserName());
        var id = await RegisterEmployeeAsync(TestEmployeeNumber.Next());
        await LinkUserAsync(id, 1, first, first);
        await LinkUserAsync(id, 2, second, second);
        Assert.Equal(second, (await LoadEmployeeAsync(id)).LoginUserName);

        await UnlinkUserAsync(id, 3);
        Assert.Null((await LoadEmployeeAsync(id)).LoginUserName);
        await AssertSingleErrorAsync("EMP-E013", () => UnlinkUserAsync(id, 4));

        await LinkUserAsync(await RegisterEmployeeAsync(TestEmployeeNumber.Next()), 1, second, second);
    }

    // INV-EMP-001: 同じ従業員番号の従業員は、1 人だけ
    [Fact]
    public async Task 同時に同じ番号を登録しても1人だけ登録される()
    {
        var number = TestEmployeeNumber.Next();
        Gate = new CommandGate("INSERT INTO employee");
        var delayed = RegisterEmployeeAsync(number);
        await Gate.Reached.WaitAsync(Ct);

        var gate = Gate;
        Gate = null;
        await RegisterEmployeeAsync(number);
        gate.Open();

        await AssertRuleErrorAsync("EMP-E003", () => delayed);
    }

    // INV-EMP-002: 1 つのユーザー名に結び付く従業員は、1 人だけ
    [Fact]
    public async Task 同時に同じユーザーを結び付けても1人だけ結び付く()
    {
        var user = NewUserName();
        var first = await RegisterEmployeeAsync(TestEmployeeNumber.Next());
        var second = await RegisterEmployeeAsync(TestEmployeeNumber.Next());
        Gate = new CommandGate("UPDATE employee");
        var delayed = LinkUserAsync(first, 1, user, user);
        await Gate.Reached.WaitAsync(Ct);

        var gate = Gate;
        Gate = null;
        await LinkUserAsync(second, 1, user, user);
        gate.Open();

        await AssertRuleErrorAsync("EMP-E012", () => delayed);
        Assert.Null((await LoadEmployeeAsync(first)).LoginUserName);
    }

    [Fact]
    public async Task OP_EMP_011_番号か氏名で絞り込み_退職した従業員は指定したときだけ含める()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var key = $"L{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var active = await RegisterEmployeeAsync($"{key}-3", "在籍");
        var lastDay = await RegisterEmployeeAsync($"{key}-2", "今日が退職日");
        await RetireAsync(lastDay, today);
        var retired = await RegisterEmployeeAsync($"{key}-1", "退職済み");
        await RetireAsync(retired, today.AddDays(-1));
        var byName = await RegisterEmployeeAsync(TestEmployeeNumber.Next(), $"氏名{key}");

        async Task<EmployeeListResult> ListAsync(EmployeeSearchCriteria criteria)
        {
            await using var db = NewContext();
            return await new ListEmployeesQuery(db, TimeProvider.System).ExecuteAsync(criteria, Ct);
        }

        Assert.Equal([lastDay, active, byName], (await ListAsync(new(key))).Items.Select(e => e.Id));
        Assert.Equal([retired, lastDay, active, byName], (await ListAsync(new(key, IncludeRetired: true))).Items.Select(e => e.Id));

        var page = await ListAsync(new(key, IncludeRetired: true, Page: 2, PageSize: 3));
        Assert.Equal(4, page.TotalCount);
        Assert.Equal(byName, Assert.Single(page.Items).Id);

        // 検索の記号は、文字として扱う
        Assert.Equal(0, (await ListAsync(new($"{key}%"))).TotalCount);
        Assert.Equal(0, (await ListAsync(new($"{key}_"))).TotalCount);
    }
}
