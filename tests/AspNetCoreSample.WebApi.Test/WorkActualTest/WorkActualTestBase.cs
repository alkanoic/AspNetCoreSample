using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkActuals;
using AspNetCoreSample.WebApi.Features.WorkSchedules;
using AspNetCoreSample.WebApi.Features.WorkTimes;

using Microsoft.EntityFrameworkCore;

using WorkScheduleTest = AspNetCoreSample.WebApi.Test.WorkScheduleTest;

namespace AspNetCoreSample.WebApi.Test.WorkActualTest;

/// <summary>
/// 勤務実績テストの共通部品。予定の用意には勤務予定テストの共通部品を使う。
/// </summary>
public abstract class WorkActualTestBase : WorkScheduleTest.WorkScheduleTestBase
{
    protected static readonly WorkActualDetailInput ActualMorning = new(WorkTime.At(9, 0), WorkTime.At(12, 0));
    protected static readonly WorkActualDetailInput ActualAfternoon = new(WorkTime.At(13, 0), WorkTime.At(18, 0));

    protected static readonly WorkActualDetailInput ActualNight = new(WorkTime.At(22, 0), WorkTime.At(29, 0));

    protected WorkActualTestBase(DbFixture fixture)
        : base(fixture)
    {
    }

    /// <summary>確定済みの予定(9-12 / 13-18 = 計 8 時間)を作る。</summary>
    protected async Task<int> CreateConfirmedScheduleAsync(int employeeId, DateOnly date)
    {
        var id = await RegisterAsync(employeeId, date, Morning, Afternoon);
        await ConfirmAsync(id, 1);
        return id;
    }

    protected async Task<int> RegisterActualAsync(int employeeId, DateOnly date, params WorkActualDetailInput[] details)
    {
        await using var db = NewContext();
        var handler = new RegisterWorkActualHandler(
            new EmployeeScopeGuard(db), new RegisterWorkActualValidator(db), new WorkActualDifferenceResolver(db), new WorkActualSaver(db),
            new WorkScheduleLock(db), new EmployeeWorkLock(db), TimeProvider.System);
        return await handler.HandleAsync(
            new RegisterWorkActualCommand(employeeId, date, details, User, Scope), TestContext.Current.CancellationToken);
    }

    protected Task ChangeActualAsync(int id, int rowVersion, params WorkActualDetailInput[] details) =>
        ChangeActualAsync(id, rowVersion, null, details);

    protected async Task ChangeActualAsync(int id, int rowVersion, string? reason, params WorkActualDetailInput[] details)
    {
        await using var db = NewContext();
        var handler = new ChangeWorkActualHandler(
            new EmployeeScopeGuard(db), new ChangeWorkActualValidator(db), new WorkActualLoader(db), new WorkActualDifferenceResolver(db),
            new WorkActualSaver(db), new WorkScheduleLock(db), new EmployeeWorkLock(db), TimeProvider.System);
        await handler.HandleAsync(
            new ChangeWorkActualCommand(id, rowVersion, details, reason, Operator, Scope), TestContext.Current.CancellationToken);
    }

    protected async Task ConfirmActualAsync(int id, int rowVersion, string? reason = null)
    {
        await using var db = NewContext();
        var handler = new ConfirmWorkActualHandler(
            new ConfirmWorkActualValidator(db, new WorkActualDifferenceResolver(db)), new WorkActualLoader(db),
            new WorkActualDifferenceResolver(db), new WorkActualSaver(db), new WorkScheduleLock(db), TimeProvider.System);
        await handler.HandleAsync(
            new ConfirmWorkActualCommand(id, rowVersion, reason, Operator), TestContext.Current.CancellationToken);
    }

    protected async Task UnconfirmActualAsync(int id, int rowVersion)
    {
        await using var db = NewContext();
        var handler = new UnconfirmWorkActualHandler(
            new UnconfirmWorkActualValidator(db), new WorkActualLoader(db), new WorkActualSaver(db), TimeProvider.System);
        await handler.HandleAsync(new UnconfirmWorkActualCommand(id, rowVersion, Operator), TestContext.Current.CancellationToken);
    }

    protected async Task<WorkActual> LoadActualAsync(int id)
    {
        await using var db = NewContext();
        return await db.WorkActuals.Include(a => a.WorkActualDetails)
            .SingleAsync(a => a.Id == id, TestContext.Current.CancellationToken);
    }
}
