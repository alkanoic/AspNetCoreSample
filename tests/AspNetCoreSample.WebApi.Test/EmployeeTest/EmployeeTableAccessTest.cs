using AspNetCoreSample.WebApi.Features.Employees;
using AspNetCoreSample.WebApi.Test.WorkScheduleTest;

namespace AspNetCoreSample.WebApi.Test.EmployeeTest;

/// <summary>
/// 設計書の「データ更新仕様」(参照系は「取得内容」)の表と、操作が実際に触るテーブルの一致を検査する。
/// 一致の条件:
/// <list type="bullet">
/// <item>触れたテーブルの集合 = 表のテーブルの集合</item>
/// <item>各テーブルの更新操作(INSERT / UPDATE / DELETE)が表と完全一致</item>
/// <item>表に SELECT と書いたテーブルは、実際に読まれている(更新対象のテーブルの追加の読み取りは許容)</item>
/// </list>
/// </summary>
public sealed class EmployeeTableAccessTest : EmployeeTestBase, IClassFixture<DbFixture>
{
    private static readonly string[] WriteActions = ["INSERT", "UPDATE", "DELETE"];

    public EmployeeTableAccessTest(DbFixture fixture)
        : base(fixture)
    {
    }

    [Theory]
    [InlineData("OP-EMP-001")]
    [InlineData("OP-EMP-002")]
    [InlineData("OP-EMP-003")]
    [InlineData("OP-EMP-004")]
    [InlineData("OP-EMP-010")]
    [InlineData("OP-EMP-011")]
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
        var number = TestEmployeeNumber.Next();
        var user = $"table-{Guid.NewGuid():N}";
        var id = operationId == "OP-EMP-001" ? 0 : await RegisterEmployeeAsync(number);
        if (operationId == "OP-EMP-004")
        {
            await LinkUserAsync(id, 1, user, user);
        }

        var recorder = new TableAccessRecorder();
        Recorder = recorder;
        await using var db = NewContext();
        await (operationId switch
        {
            "OP-EMP-001" => RegisterEmployeeAsync(number),
            "OP-EMP-002" => ChangeEmployeeAsync(id, 1, number, retirementDate: Date),
            "OP-EMP-003" => LinkUserAsync(id, 1, user, user),
            "OP-EMP-004" => UnlinkUserAsync(id, 2),
            "OP-EMP-010" => new GetEmployeeQuery(db).ExecuteAsync(id, Ct),
            "OP-EMP-011" => new ListEmployeesQuery(db, TimeProvider.System).ExecuteAsync(new EmployeeSearchCriteria(number), Ct),
            _ => throw new ArgumentOutOfRangeException(nameof(operationId), operationId, null),
        });
        Recorder = null;
        return recorder;
    }

    private static string Format(IReadOnlyDictionary<string, SortedSet<string>> accesses) =>
        string.Join(", ", accesses.OrderBy(a => a.Key).Select(a => $"{a.Key}[{string.Join('/', a.Value)}]"));
}
