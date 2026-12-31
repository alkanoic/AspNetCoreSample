using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkActuals;
using AspNetCoreSample.WebApi.Test.WorkScheduleTest;

namespace AspNetCoreSample.WebApi.Test.WorkActualTest;

/// <summary>
/// 設計書(AGG-WRK-002)の「データ更新仕様」(参照系は「取得内容」)の表と、操作が実際に触るテーブルの一致を検査する。
/// 一致の条件は <see cref="WorkScheduleTableAccessTest"/> と同じ。
/// </summary>
public sealed class WorkActualTableAccessTest : WorkActualTestBase, IClassFixture<DbFixture>
{
    private static readonly string[] WriteActions = ["INSERT", "UPDATE", "DELETE"];

    public WorkActualTableAccessTest(DbFixture fixture)
        : base(fixture)
    {
    }

    [Theory]
    [InlineData("OP-WRK-101")]
    [InlineData("OP-WRK-102")]
    [InlineData("OP-WRK-103")]
    [InlineData("OP-WRK-104")]
    [InlineData("OP-WRK-110")]
    [InlineData("OP-WRK-111")]
    public async Task 更新仕様の表と実際のテーブルアクセスが一致する(string operationId)
    {
        var recorder = await RunOperationAsync(operationId);

        var expected = AggregateDesignSpec.Load(operationId);
        var actual = recorder.Accesses;
        var message = $"{operationId}\n設計書: {Format(expected)}\n実際  : {Format(actual)}";

        Assert.True(recorder.Unparsed.Count == 0, $"EF Core が生成した SQL 以外(生 SQL など)が実行されました\n{string.Join('\n', recorder.Unparsed)}");
        Assert.True(expected.Keys.ToHashSet().SetEquals(actual.Keys), $"触れたテーブルが一致しません\n{message}");
        foreach (var (table, actions) in expected)
        {
            Assert.True(
                actions.Where(WriteActions.Contains).SequenceEqual(actual[table].Where(WriteActions.Contains)),
                $"{table} の更新操作が一致しません\n{message}");
            if (actions.Contains("SELECT"))
            {
                Assert.True(actual[table].Contains("SELECT"), $"{table} は SELECT と書かれていますが読まれていません\n{message}");
            }
        }
    }

    /// <summary>操作の前提データを(記録せずに)作ってから、対象の操作だけを記録しながら実行する。</summary>
    private async Task<TableAccessRecorder> RunOperationAsync(string operationId)
    {
        // 本人として操作し、本人かどうかの確認で EMPLOYEE を読むところまで記録する
        var loginUserName = $"table-{Guid.NewGuid():N}";
        Scope = EmployeeScope.Own(loginUserName);
        var employeeId = await CreateEmployeeAsync(loginUserName: loginUserName);
        await CreateConfirmedScheduleAsync(employeeId, Date); // 差異判定で予定の明細まで読まれるようにする
        var recorder = new TableAccessRecorder();

        switch (operationId)
        {
            case "OP-WRK-101":
                Recorder = recorder;
                await RegisterActualAsync(employeeId, Date, ActualMorning, ActualAfternoon);
                break;
            case "OP-WRK-102":
                var toChange = await RegisterActualAsync(employeeId, Date, ActualMorning);
                Recorder = recorder;
                await ChangeActualAsync(toChange, 1, ActualAfternoon);
                break;
            case "OP-WRK-103":
                var toConfirm = await RegisterActualAsync(employeeId, Date, ActualMorning, ActualAfternoon);
                Recorder = recorder;
                await ConfirmActualAsync(toConfirm, 1);
                break;
            case "OP-WRK-104":
                var toUnconfirm = await RegisterActualAsync(employeeId, Date, ActualMorning, ActualAfternoon);
                await ConfirmActualAsync(toUnconfirm, 1);
                Recorder = recorder;
                await UnconfirmActualAsync(toUnconfirm, 2);
                break;
            case "OP-WRK-110":
                var toGet = await RegisterActualAsync(employeeId, Date, ActualMorning, ActualAfternoon);
                Recorder = recorder;
                await using (var db = NewContext())
                {
                    await new GetWorkActualQuery(db, new WorkActualDifferenceResolver(db)).ExecuteAsync(toGet, Scope, TestContext.Current.CancellationToken);
                }

                break;
            case "OP-WRK-111":
                await RegisterActualAsync(employeeId, Date, ActualMorning);
                Recorder = recorder;
                await using (var db = NewContext())
                {
                    await new ListWorkActualsQuery(db).ExecuteAsync(
                        new WorkActualSearchCriteria(EmployeeId: employeeId), Scope, TestContext.Current.CancellationToken);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(operationId), operationId, null);
        }

        Recorder = null;
        return recorder;
    }

    private static string Format(IReadOnlyDictionary<string, SortedSet<string>> accesses) =>
        string.Join(", ", accesses.OrderBy(a => a.Key).Select(a => $"{a.Key}[{string.Join('/', a.Value)}]"));
}
