using System.Text.RegularExpressions;

using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// DT-EMP-001(登録可否)のうち入力だけで決まるルール。OP-EMP-001 / OP-EMP-002 で共有する。
/// </summary>
public static partial class EmployeeRules
{
    public const int MaxNameLength = 100;

    /// <summary>「従業員番号の書き方が正しい」(EMP-E001)。JSON で省略されると null になる。</summary>
    public static IRuleBuilderOptions<T, string> MustBeEmployeeNumber<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(number => number is not null && EmployeeNumber().IsMatch(number))
            .WithErrorCode(EmployeeErrors.InvalidNumber)
            .WithMessage(EmployeeErrors.InvalidNumberMessage);

    /// <summary>「氏名の長さが正しい」(EMP-E002)。</summary>
    public static IRuleBuilderOptions<T, string> MustBeEmployeeName<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(name => name.Length is > 0 and <= MaxNameLength)
            .WithErrorCode(EmployeeErrors.InvalidName)
            .WithMessage(EmployeeErrors.InvalidNameMessage);

    [GeneratedRegex(@"\A[0-9A-Z-]{1,20}\z")]
    private static partial Regex EmployeeNumber();
}
