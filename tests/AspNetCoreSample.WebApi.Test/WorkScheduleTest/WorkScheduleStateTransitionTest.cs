using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// 設計書(AGG-WRK-001)の状態遷移図と、操作の実際の動きの一致を検査する。
/// 図にある遷移は成功して遷移先の状態になり、図にない「状態 × 操作」の組は拒否されて状態が変わらないこと。
/// </summary>
public sealed class WorkScheduleStateTransitionTest : WorkScheduleTestBase, IClassFixture<DbFixture>
{
    private static readonly AggregateStateSpec Spec = AggregateStateSpec.Load("AGG-WRK-001");

    public WorkScheduleStateTransitionTest(DbFixture fixture)
        : base(fixture)
    {
    }

    public static TheoryData<string, string> Creations => new(Spec.Creations);

    public static TheoryData<string, string, string?> Matrix => new(Spec.Matrix);

    [Theory]
    [MemberData(nameof(Creations))]
    public async Task 作成した直後の状態が遷移図と一致する(string operationId, string to)
    {
        Assert.Equal("OP-WRK-001", operationId);

        Assert.Equal(to, await StatusAsync(await CreateAsync()));
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task 操作による状態の変化が遷移図と一致する(string operationId, string from, string? to)
    {
        var id = await CreateAsync();
        await using (var db = NewContext())
        {
            // ほかの操作に頼らず、状態だけを直接そろえる
            await db.WorkSchedules.Where(x => x.Id == id)
                .ExecuteUpdateAsync(x => x.SetProperty(p => p.Status, from), TestContext.Current.CancellationToken);
        }

        if (to is null)
        {
            await Assert.ThrowsAsync<ValidationException>(() => RunAsync(operationId, id));
        }
        else
        {
            await RunAsync(operationId, id);
        }

        Assert.Equal(to ?? from, await StatusAsync(id));
    }

    /// <summary>状態以外の条件(明細あり・実績なし)は、どの操作も成功する予定を作る。</summary>
    private async Task<int> CreateAsync() => await RegisterAsync(await CreateEmployeeAsync(), Date, Morning);

    private Task RunAsync(string operationId, int id) => operationId switch
    {
        "OP-WRK-002" => ChangeAsync(id, 1, Afternoon),
        "OP-WRK-003" => ConfirmAsync(id, 1),
        "OP-WRK-004" => UnconfirmAsync(id, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(operationId), operationId, "遷移図の操作を実行する処理を追加してください"),
    };

    private async Task<string> StatusAsync(int id)
    {
        await using var db = NewContext();
        return await db.WorkSchedules.Where(x => x.Id == id).Select(x => x.Status).SingleAsync(TestContext.Current.CancellationToken);
    }
}
