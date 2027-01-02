using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkSchedules;
using AspNetCoreSample.WebApi.Features.WorkTimes;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// 勤務予定テストの共通部品。各操作(Handler / Query)を実際の DB に対して実行する。
/// </summary>
public abstract class WorkScheduleTestBase
{
    protected const string User = "tester";

    /// <summary>操作した人として渡すユーザー名。操作ごとに変えると、更新者の記録を確かめられる。</summary>
    protected string Operator { get; set; } = User;

    protected static readonly DateOnly Date = new(2026, 4, 1);
    protected static readonly WorkScheduleDetailInput Morning = new(WorkTime.At(9, 0), WorkTime.At(12, 0));
    protected static readonly WorkScheduleDetailInput Afternoon = new(WorkTime.At(13, 0), WorkTime.At(18, 0));

    protected static readonly WorkScheduleDetailInput Night = new(WorkTime.At(22, 0), WorkTime.At(29, 0));

    private readonly DbFixture _fixture;

    protected WorkScheduleTestBase(DbFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>設定すると、以降に作る SampleContext の SQL を記録する(更新仕様の検証用)。</summary>
    protected TableAccessRecorder? Recorder { get; set; }

    /// <summary>設定すると、以降に作る SampleContext の書き込みを指定した位置で止める(同時実行の検証用)。</summary>
    protected CommandGate? Gate { get; set; }

    /// <summary>操作の対象にできる従業員の範囲。設定しなければ全従業員(管理者)として操作する。</summary>
    protected EmployeeScope Scope { get; set; } = EmployeeScope.All;

    protected SampleContext NewContext()
    {
        var options = new DbContextOptionsBuilder<SampleContext>().UseNpgsql(_fixture.DbConnectionString);
        if (Recorder is not null)
        {
            options.AddInterceptors(Recorder);
        }

        if (Gate is not null)
        {
            options.AddInterceptors(Gate);
        }

        return new SampleContext(options.Options);
    }

    protected async Task<int> CreateEmployeeAsync(string name = "テスト太郎", string? loginUserName = null)
    {
        await using var db = NewContext();
        var now = DateTime.Now;
        var employee = new Employee { EmployeeNumber = TestEmployeeNumber.Next(), RowVersion = 1, EmployeeName = name, LoginUserName = loginUserName, CreateAt = now, CreateUser = User, UpdateAt = now, UpdateUser = User };
        db.Employees.Add(employee);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return employee.Id;
    }

    /// <summary>従業員に退職日を設定する。従業員がいなければ何もしない。</summary>
    protected async Task RetireAsync(int employeeId, DateOnly retirementDate)
    {
        await using var db = NewContext();
        await db.Employees.Where(e => e.Id == employeeId).ExecuteUpdateAsync(
            s => s.SetProperty(e => e.RetirementDate, retirementDate), TestContext.Current.CancellationToken);
    }

    protected async Task<int> RegisterAsync(int employeeId, DateOnly date, params WorkScheduleDetailInput[] details)
    {
        await using var db = NewContext();
        var handler = new RegisterWorkScheduleHandler(
            new EmployeeScopeGuard(db), new RegisterWorkScheduleValidator(db), new WorkScheduleSaver(db), new EmployeeWorkLock(db), TimeProvider.System);
        return await handler.HandleAsync(
            new RegisterWorkScheduleCommand(employeeId, date, details, User, Scope), TestContext.Current.CancellationToken);
    }

    protected async Task<int> RowVersionAsync(int id)
    {
        await using var db = NewContext();
        return await db.WorkSchedules.Where(s => s.Id == id).Select(s => s.RowVersion)
            .SingleAsync(TestContext.Current.CancellationToken);
    }

    protected async Task ConfirmAsync(int id, int rowVersion)
    {
        await using var db = NewContext();
        var handler = new ConfirmWorkScheduleHandler(
            new ConfirmWorkScheduleValidator(db), new WorkScheduleLoader(db), new WorkScheduleSaver(db), TimeProvider.System);
        await handler.HandleAsync(new ConfirmWorkScheduleCommand(id, rowVersion, Operator), TestContext.Current.CancellationToken);
    }

    protected async Task UnconfirmAsync(int id, int rowVersion)
    {
        await using var db = NewContext();
        var handler = new UnconfirmWorkScheduleHandler(
            new UnconfirmWorkScheduleValidator(db), new WorkScheduleLoader(db), new WorkScheduleSaver(db),
            new WorkScheduleLock(db), TimeProvider.System);
        await handler.HandleAsync(new UnconfirmWorkScheduleCommand(id, rowVersion, Operator), TestContext.Current.CancellationToken);
    }

    protected async Task ChangeAsync(int id, int rowVersion, params WorkScheduleDetailInput[] details)
    {
        await using var db = NewContext();
        var handler = new ChangeWorkScheduleHandler(
            new EmployeeScopeGuard(db), new ChangeWorkScheduleValidator(db), new WorkScheduleLoader(db), new WorkScheduleSaver(db),
            new EmployeeWorkLock(db), TimeProvider.System);
        await handler.HandleAsync(
            new ChangeWorkScheduleCommand(id, rowVersion, details, Operator, Scope), TestContext.Current.CancellationToken);
    }

    /// <summary>更新に共通の決まりを確かめるための、保存済みの値。Content には、操作で変わりうる値をまとめて入れる。</summary>
    protected sealed record SavedRecord(
        string CreateUser, DateTime CreateAt, string UpdateUser, DateTime UpdateAt, int RowVersion, string Content);

    /// <summary>
    /// 登録した直後の記録を確かめてから、操作ごとに、古い ROW_VERSION では何も変わらないことと、正しい ROW_VERSION での記録を確かめる。
    /// </summary>
    protected async Task AssertCommonUpdateRulesAsync<TException>(
        Func<TException, string> errorCodeOf, string conflictCode, Func<Task> ageUpdateAt, Func<Task<SavedRecord>> load, params Func<int, Task>[] operations)
        where TException : Exception
    {
        var registered = await load();
        Assert.Equal((User, User, 1), (registered.CreateUser, registered.UpdateUser, registered.RowVersion));
        Assert.Equal(registered.CreateAt, registered.UpdateAt);
        Assert.InRange(TimeProvider.System.GetLocalNow().DateTime - registered.CreateAt, TimeSpan.Zero, TimeSpan.FromMinutes(5));

        for (var i = 0; i < operations.Length; i++)
        {
            await ageUpdateAt();
            var before = await load();
            Operator = $"operator-{i}";

            var exception = await Assert.ThrowsAsync<TException>(() => operations[i](before.RowVersion - 1));
            Assert.Equal(conflictCode, errorCodeOf(exception));
            Assert.Equal(before, await load());

            await operations[i](before.RowVersion);
            var after = await load();
            Assert.Equal((before.CreateUser, before.CreateAt), (after.CreateUser, after.CreateAt));
            Assert.Equal((Operator, before.RowVersion + 1), (after.UpdateUser, after.RowVersion));
            Assert.InRange(TimeProvider.System.GetLocalNow().DateTime - after.UpdateAt, TimeSpan.Zero, TimeSpan.FromMinutes(5));
            Assert.NotEqual(before.Content, after.Content);
        }
    }

    protected static readonly DateTime LongAgo = new(2000, 1, 1);
}
