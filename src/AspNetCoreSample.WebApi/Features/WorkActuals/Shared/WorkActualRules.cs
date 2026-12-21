using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// 明細に関する検証ルール。OP-WRK-101 / OP-WRK-102 で共有する。
/// </summary>
public static class WorkActualRules
{
    /// <summary>「開始&lt;終了」(WRK-E101)。明細ごとに判定する。</summary>
    public static IRuleBuilderOptions<T, WorkActualDetailInput> MustStartBeforeEnd<T>(
        this IRuleBuilder<T, WorkActualDetailInput> rule) =>
        rule.Must(d => d.StartTime < d.EndTime)
            .WithErrorCode(WorkActualErrors.StartMustBeBeforeEnd)
            .WithMessage(WorkActualErrors.StartMustBeBeforeEndMessage);

    /// <summary>「明細重複」(WRK-E103)。終了=開始の隣接は重複とみなさない。</summary>
    public static IRuleBuilderOptions<T, IReadOnlyList<WorkActualDetailInput>> MustNotOverlap<T>(
        this IRuleBuilder<T, IReadOnlyList<WorkActualDetailInput>> rule) =>
        rule.Must(details => !HasOverlap(details))
            .WithErrorCode(WorkActualErrors.OverlappedDetails)
            .WithMessage(WorkActualErrors.OverlappedDetailsMessage);

    public static bool HasOverlap(IReadOnlyList<WorkActualDetailInput> details)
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
