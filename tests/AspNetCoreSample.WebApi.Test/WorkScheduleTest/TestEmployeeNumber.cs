namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// テスト用の従業員番号。一意でなければならないため、テストごとに重ならない値を返す。
/// </summary>
public static class TestEmployeeNumber
{
    private static int _count;

    public static string Next() => $"T-{Interlocked.Increment(ref _count):D6}";
}
