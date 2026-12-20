using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// DT-WRK-001(登録可否)のうち明細に関するルール。OP-WRK-001 / OP-WRK-002 で共有する。
/// </summary>
public static class WorkScheduleRules
{
    /// <summary>「開始&lt;終了」(WRK-E001)。明細ごとに判定する。</summary>
    public static IRuleBuilderOptions<T, WorkScheduleDetailInput> MustStartBeforeEnd<T>(
        this IRuleBuilder<T, WorkScheduleDetailInput> rule) =>
        rule.Must(d => d.StartTime < d.EndTime)
            .WithErrorCode(WorkScheduleErrors.StartMustBeBeforeEnd)
            .WithMessage(WorkScheduleErrors.StartMustBeBeforeEndMessage);

    /// <summary>「明細重複」(WRK-E003)。終了=開始の隣接は重複とみなさない。</summary>
    public static IRuleBuilderOptions<T, IReadOnlyList<WorkScheduleDetailInput>> MustNotOverlap<T>(
        this IRuleBuilder<T, IReadOnlyList<WorkScheduleDetailInput>> rule) =>
        rule.Must(details => !HasOverlap(details))
            .WithErrorCode(WorkScheduleErrors.OverlappedDetails)
            .WithMessage(WorkScheduleErrors.OverlappedDetailsMessage);

    public static bool HasOverlap(IReadOnlyList<WorkScheduleDetailInput> details)
    {
        var sorted = details.OrderBy(d => d.StartTime).ToList();
        for (var i = 1; i < sorted.Count; i++)
        {
            if (sorted[i].StartTime < sorted[i - 1].EndTime)
            {
                return true;
            }
        }

        return false;
    }
}
