using AspNetCoreSample.WebApi.Features.WorkActuals;
using AspNetCoreSample.WebApi.Features.WorkSchedules;
using AspNetCoreSample.WebApi.Features.WorkTimes;
using AspNetCoreSample.WebApi.Test.WorkScheduleTest;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Test.WorkActualTest;

/// <summary>
/// 設計書の不変条件(INV-WRK-xxx)の検証。操作ごとのテストでは見つからない、操作の順序や同時実行による矛盾を探す。
/// </summary>
public sealed class WorkActualInvariantTest : WorkActualTestBase, IClassFixture<DbFixture>
{
    private const int SequenceCount = 60;
    private const int StepCount = 14;

    /// <summary>差異区分の全種類が出るように、予定と実績で同じ候補を使う。</summary>
    private static readonly (int Start, int End)[][] DetailChoices =
    [
        [],
        [(9, 12)],
        [(10, 13)],
        [(9, 12), (13, 18)],
    ];

    public WorkActualInvariantTest(DbFixture fixture)
        : base(fixture)
    {
    }

    private enum Operation
    {
        RegisterSchedule,
        ChangeSchedule,
        ConfirmSchedule,
        UnconfirmSchedule,
        RegisterActual,
        ChangeActual,
        ConfirmActual,
        UnconfirmActual,
    }

    // INV-WRK-001: 実績が参照する予定は、確定している
    // INV-WRK-002: 実績を確定した時点で、差異区分と比べた予定は、その時点の確定済みの予定と明細から判定した結果に一致する
    [Fact]
    public async Task 操作をどの順に実行しても不変条件を満たす()
    {
        var succeeded = new Dictionary<Operation, int>();
        for (var seed = 0; seed < SequenceCount; seed++)
        {
            // 乱数の種を固定し、失敗を再現できるようにする
            var random = new Random(seed);
            var employeeId = await CreateEmployeeAsync();
            var history = new List<string>();
            for (var step = 0; step < StepCount; step++)
            {
                var operation = random.GetItems(Enum.GetValues<Operation>(), 1)[0];
                var details = random.GetItems(DetailChoices, 1)[0];
                var reason = random.Next(2) == 0 ? null : "理由";
                var error = await TryAsync(() => ExecuteAsync(operation, employeeId, details, reason));
                history.Add($"{operation} [{string.Join(", ", details)}] {reason}: {error ?? "成功"}");

                var context = $"seed={seed}\n{string.Join("\n", history)}";
                await AssertReferencedScheduleIsConfirmedAsync(employeeId, context);
                if (error is null)
                {
                    succeeded[operation] = succeeded.GetValueOrDefault(operation) + 1;
                    if (operation == Operation.ConfirmActual)
                    {
                        await AssertDifferenceIsCurrentAsync(employeeId, context);
                    }
                }
            }
        }

        // 失敗する操作ばかりでは何も確かめたことにならないため、どの操作も成功していることを確かめる
        Assert.All(Enum.GetValues<Operation>(), o => Assert.True(succeeded.GetValueOrDefault(o) >= 5, $"{o} の成功が少なすぎます"));
    }

    // INV-WRK-001: 実績が参照する予定は、確定している
    [Theory]
    [InlineData(nameof(Operation.RegisterActual), "INSERT INTO work_actual ")]
    [InlineData(nameof(Operation.ChangeActual), "UPDATE work_actual ")]
    [InlineData(nameof(Operation.ConfirmActual), "UPDATE work_actual ")]
    public async Task 実績の保存の直前に予定の確定解除が割り込んでも不変条件を満たす(string operationName, string gateSql)
    {
        var (operation, employeeId) = await PrepareAsync(operationName);

        await RunInterleavedAsync(
            gateSql,
            () => ExecuteAsync(operation, employeeId, DetailChoices[1], "理由"),
            () => ExecuteAsync(Operation.UnconfirmSchedule, employeeId, [], null));

        await AssertReferencedScheduleIsConfirmedAsync(employeeId, operationName);
    }

    // INV-WRK-001: 実績が参照する予定は、確定している
    [Theory]
    [InlineData(nameof(Operation.RegisterActual))]
    [InlineData(nameof(Operation.ChangeActual))]
    [InlineData(nameof(Operation.ConfirmActual))]
    public async Task 予定の確定解除の直前に実績の保存が割り込んでも不変条件を満たす(string operationName)
    {
        var (operation, employeeId) = await PrepareAsync(operationName);

        await RunInterleavedAsync(
            "UPDATE work_schedule ",
            () => ExecuteAsync(Operation.UnconfirmSchedule, employeeId, [], null),
            () => ExecuteAsync(operation, employeeId, DetailChoices[1], "理由"));

        await AssertReferencedScheduleIsConfirmedAsync(employeeId, operationName);
    }

    // INV-WRK-003: 同じ従業員の予定の時間帯は、別の日の予定の時間帯とも重ならない
    // INV-WRK-004: 同じ従業員の実績の時間帯は、別の日の実績の時間帯とも重ならない
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task 隣り合う日の登録や変更が同時に走っても時間帯は重ならない(bool isActual, bool isChange)
    {
        var employeeId = await CreateEmployeeAsync();
        var nextDay = Date.AddDays(1);
        var id = isChange
            ? await (isActual ? RegisterActualAsync(employeeId, Date, ActualMorning) : RegisterAsync(employeeId, Date, Morning))
            : 0;
        var gateSql = (isChange ? "UPDATE " : "INSERT INTO ") + (isActual ? "work_actual " : "work_schedule ");

        // 1 日目の 29:00 までの勤務を保存する直前に、2 日目の 4:00 からの勤務を登録する
        await RunInterleavedAsync(
            gateSql,
            () => (isActual, isChange) switch
            {
                (false, false) => RegisterAsync(employeeId, Date, Night),
                (false, true) => ChangeAsync(id, 1, Night),
                (true, false) => RegisterActualAsync(employeeId, Date, ActualNight),
                (true, true) => ChangeActualAsync(id, 1, ActualNight),
            },
            () => isActual
                ? RegisterActualAsync(employeeId, nextDay, new WorkActualDetailInput(WorkTime.At(4, 0), WorkTime.At(12, 0)))
                : RegisterAsync(employeeId, nextDay, new WorkScheduleDetailInput(WorkTime.At(4, 0), WorkTime.At(12, 0))));

        await using var db = NewContext();
        var ct = TestContext.Current.CancellationToken;
        var days = isActual
            ? await db.WorkActuals.Where(a => a.EmployeeId == employeeId).Select(a => a.WorkDate).ToListAsync(ct)
            : await db.WorkSchedules.Where(s => s.EmployeeId == employeeId).Select(s => s.WorkDate).ToListAsync(ct);
        Assert.Equal([Date], days); // 後から来た 2 日目の登録は、待ってから重なりのエラーになる
    }

    /// <summary>確定済みの予定を用意する。変更と確定の対象になる実績は、予定の確定より前に(予定外で)登録しておく。</summary>
    private async Task<(Operation Operation, int EmployeeId)> PrepareAsync(string operationName)
    {
        var operation = Enum.Parse<Operation>(operationName);
        var employeeId = await CreateEmployeeAsync();
        if (operation != Operation.RegisterActual)
        {
            await RegisterActualAsync(employeeId, Date, ActualMorning);
        }

        await CreateConfirmedScheduleAsync(employeeId, Date);
        return (operation, employeeId);
    }

    /// <summary>first を gateSql の直前で止め、second を進められるところまで進めてから、first を再開する。</summary>
    private async Task RunInterleavedAsync(string gateSql, Func<Task> first, Func<Task> second)
    {
        var ct = TestContext.Current.CancellationToken;
        var gate = new CommandGate(gateSql);
        Gate = gate;
        var firstTask = TryAsync(first);
        await Task.WhenAny(gate.Reached, firstTask).WaitAsync(TimeSpan.FromSeconds(30), ct);
        Assert.True(gate.Reached.IsCompleted, $"{gateSql} に達する前に終わりました");
        Gate = null;

        var secondTask = TryAsync(second);
        while (!secondTask.IsCompleted && !await IsWaitingForLockAsync())
        {
            await Task.Delay(20, ct);
        }

        gate.Open();
        var results = await Task.WhenAll(firstTask, secondTask).WaitAsync(TimeSpan.FromSeconds(30), ct);
        Assert.Contains(results, r => r is null); // 両方とも失敗したら、割り込みを確かめたことにならない
    }

    private async Task<bool> IsWaitingForLockAsync()
    {
        await using var db = NewContext();
        return await db.Database
            .SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE wait_event_type = 'Lock'")
            .SingleAsync(TestContext.Current.CancellationToken) > 0;
    }

    /// <summary>業務ルールによる失敗だけを結果として返す。それ以外の例外はテストの失敗にする。</summary>
    private static async Task<string?> TryAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (ValidationException ex)
        {
            return string.Join(",", ex.Errors.Select(e => e.ErrorCode));
        }
        catch (Exception ex) when (ex is WorkScheduleRuleException or WorkActualRuleException
            or WorkScheduleNotFoundException or WorkActualNotFoundException)
        {
            return ex.Message;
        }
    }

    private async Task ExecuteAsync(Operation operation, int employeeId, (int Start, int End)[] details, string? reason)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = NewContext();
        var schedule = await db.WorkSchedules.Where(s => s.EmployeeId == employeeId)
            .Select(s => new { s.Id, s.RowVersion }).SingleOrDefaultAsync(ct);
        var actual = await db.WorkActuals.Where(a => a.EmployeeId == employeeId)
            .Select(a => new { a.Id, a.RowVersion }).SingleOrDefaultAsync(ct);
        var scheduleDetails = details.Select(d => new WorkScheduleDetailInput(WorkTime.At(d.Start, 0), WorkTime.At(d.End, 0))).ToArray();
        var actualDetails = details.Select(d => new WorkActualDetailInput(WorkTime.At(d.Start, 0), WorkTime.At(d.End, 0))).ToArray();

        // 対象がまだないときは存在しない ID で呼び、NotFound になることも確かめる
        await (operation switch
        {
            Operation.RegisterSchedule => RegisterAsync(employeeId, Date, scheduleDetails),
            Operation.ChangeSchedule => ChangeAsync(schedule?.Id ?? 0, schedule?.RowVersion ?? 0, scheduleDetails),
            Operation.ConfirmSchedule => ConfirmAsync(schedule?.Id ?? 0, schedule?.RowVersion ?? 0),
            Operation.UnconfirmSchedule => UnconfirmAsync(schedule?.Id ?? 0, schedule?.RowVersion ?? 0),
            Operation.RegisterActual => RegisterActualAsync(employeeId, Date, actualDetails),
            Operation.ChangeActual => ChangeActualAsync(actual?.Id ?? 0, actual?.RowVersion ?? 0, actualDetails),
            Operation.ConfirmActual => ConfirmActualAsync(actual?.Id ?? 0, actual?.RowVersion ?? 0, reason),
            Operation.UnconfirmActual => UnconfirmActualAsync(actual?.Id ?? 0, actual?.RowVersion ?? 0),
            _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
        });
    }

    private async Task AssertReferencedScheduleIsConfirmedAsync(int employeeId, string context)
    {
        await using var db = NewContext();
        var violated = await db.WorkActuals
            .Where(a => a.EmployeeId == employeeId && a.WorkScheduleId != null)
            .Join(db.WorkSchedules, a => a.WorkScheduleId, s => s.Id, (a, s) => s.Status)
            .AnyAsync(status => status != WorkScheduleStatus.Confirmed, TestContext.Current.CancellationToken);
        Assert.False(violated, $"INV-WRK-001: 実績が参照する予定が確定していません\n{context}");
    }

    private async Task AssertDifferenceIsCurrentAsync(int employeeId, string context)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = NewContext();
        var actual = await db.WorkActuals.Include(a => a.WorkActualDetails).SingleAsync(a => a.EmployeeId == employeeId, ct);
        var schedule = await db.WorkSchedules.Include(s => s.WorkScheduleDetails)
            .SingleOrDefaultAsync(s => s.EmployeeId == employeeId && s.Status == WorkScheduleStatus.Confirmed, ct);

        // 実装の判定を使うと同じ誤りを見逃すため、DT-WRK-101 をここで書き直して比べる(候補の時刻は 1 時間単位のため、5 分までの許容は結果に影響しない)
        var worked = actual.WorkActualDetails.SelectMany(d => Hours(d.StartMinutes, d.EndMinutes)).ToHashSet();
        var planned = schedule?.WorkScheduleDetails.SelectMany(d => Hours(d.StartMinutes, d.EndMinutes)).ToHashSet();
        var expected = planned switch
        {
            null => WorkActualDifferenceType.Unscheduled,
            _ when !worked.IsSubsetOf(planned) => WorkActualDifferenceType.Over,
            _ when !planned.IsSubsetOf(worked) => WorkActualDifferenceType.Insufficient,
            _ => WorkActualDifferenceType.None,
        };
        Assert.True(
            (expected, schedule?.Id) == (actual.DifferenceType, actual.WorkScheduleId),
            $"INV-WRK-002: 期待 {expected}/{schedule?.Id}、実際 {actual.DifferenceType}/{actual.WorkScheduleId}\n{context}");
    }

    private static IEnumerable<int> Hours(int startMinutes, int endMinutes) =>
        Enumerable.Range(startMinutes / 60, (endMinutes - startMinutes) / 60);
}
