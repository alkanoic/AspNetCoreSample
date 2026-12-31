using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkSchedules;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// 設計書の「データ更新仕様」(参照系は「取得内容」)の表と、操作が実際に触るテーブルの一致を検査する。
/// 一致の条件:
/// <list type="bullet">
/// <item>触れたテーブルの集合 = 表のテーブルの集合</item>
/// <item>各テーブルの更新操作(INSERT / UPDATE / DELETE)が表と完全一致</item>
/// <item>表に SELECT と書いたテーブルは、実際に読まれている(更新対象のテーブルの追加の読み取りは許容)</item>
/// </list>
/// </summary>
public sealed class WorkScheduleTableAccessTest : WorkScheduleTestBase, IClassFixture<DbFixture>
{
    private static readonly string[] WriteActions = ["INSERT", "UPDATE", "DELETE"];

    public WorkScheduleTableAccessTest(DbFixture fixture)
        : base(fixture)
    {
    }

    [Theory]
    [InlineData("OP-WRK-001")]
    [InlineData("OP-WRK-002")]
    [InlineData("OP-WRK-003")]
    [InlineData("OP-WRK-004")]
    [InlineData("OP-WRK-010")]
    [InlineData("OP-WRK-011")]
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
        var ct = TestContext.Current.CancellationToken;
        // 本人として操作し、本人かどうかの確認で EMPLOYEE を読むところまで記録する
        var loginUserName = $"table-{Guid.NewGuid():N}";
        Scope = EmployeeScope.Own(loginUserName);
        var employeeId = await CreateEmployeeAsync(loginUserName: loginUserName);
        var recorder = new TableAccessRecorder();

        switch (operationId)
        {
            case "OP-WRK-001":
                Recorder = recorder;
                await RegisterAsync(employeeId, Date, Morning, Afternoon);
                break;
            case "OP-WRK-002":
                var toChange = await RegisterAsync(employeeId, Date, Morning);
                Recorder = recorder;
                await ChangeAsync(toChange, 1, Afternoon);
                break;
            case "OP-WRK-003":
                var toConfirm = await RegisterAsync(employeeId, Date, Morning);
                Recorder = recorder;
                await ConfirmAsync(toConfirm, 1);
                break;
            case "OP-WRK-004":
                var toUnconfirm = await RegisterAsync(employeeId, Date, Morning);
                await ConfirmAsync(toUnconfirm, 1);
                Recorder = recorder;
                await UnconfirmAsync(toUnconfirm, 2);
                break;
            case "OP-WRK-010":
                var toGet = await RegisterAsync(employeeId, Date, Morning);
                Recorder = recorder;
                await using (var db = NewContext())
                {
                    await new GetWorkScheduleQuery(db).ExecuteAsync(toGet, Scope, ct);
                }

                break;
            case "OP-WRK-011":
                await RegisterAsync(employeeId, Date, Morning);
                Recorder = recorder;
                await using (var db = NewContext())
                {
                    await new ListWorkSchedulesQuery(db).ExecuteAsync(new WorkScheduleSearchCriteria(EmployeeId: employeeId), Scope, ct);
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
