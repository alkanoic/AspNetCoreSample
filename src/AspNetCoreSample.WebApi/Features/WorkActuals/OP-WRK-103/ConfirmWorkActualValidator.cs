using AspNetCoreSample.DataModel.Models;

using FluentValidation;
using FluentValidation.Results;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// DT-WRK-102 確定可否。差異区分は保存済みの値ではなく、その時点の予定から再判定した結果(DT-WRK-101)を使う。
/// 行の優先順は「確定済み → 明細なし → 理由が長すぎる → 理由なし」。
/// </summary>
public sealed class ConfirmWorkActualValidator : AbstractValidator<ConfirmWorkActualCommand>
{
    private const int MaxReasonLength = 200;

    public ConfirmWorkActualValidator(SampleContext db, WorkActualDifferenceResolver resolver)
    {
        RuleFor(x => x).CustomAsync(async (command, context, ct) =>
        {
            var state = await db.WorkActuals
                .Where(a => a.Id == command.Id)
                .Select(a => new { a.Status, DetailCount = a.WorkActualDetails.Count })
                .SingleOrDefaultAsync(ct);
            if (state is null)
            {
                return; // 存在しない場合は Loader が NotFound にする
            }

            if (state.Status == WorkActualStatus.Confirmed)
            {
                Fail(context, WorkActualErrors.AlreadyConfirmed, WorkActualErrors.AlreadyConfirmedMessage);
            }
            else if (state.DetailCount < 1)
            {
                Fail(context, WorkActualErrors.ConfirmRequiresDetail, WorkActualErrors.ConfirmRequiresDetailMessage);
            }
            else if (LengthOf(command.Reason) > MaxReasonLength)
            {
                Fail(context, WorkActualErrors.ReasonTooLong, WorkActualErrors.ReasonTooLongMessage);
            }
            else if (string.IsNullOrWhiteSpace(command.Reason)
                && RequiresReason((await resolver.ResolveSavedAsync(command.Id, ct)).DifferenceType))
            {
                Fail(context, WorkActualErrors.ConfirmRequiresReason, WorkActualErrors.ConfirmRequiresReasonMessage);
            }
        });
    }

    /// <summary>保存する理由(前後の空白を除く)の文字数。DB の varchar と同じく、絵文字も 1 文字と数える。</summary>
    private static int LengthOf(string? reason) => reason?.Trim().EnumerateRunes().Count() ?? 0;

    /// <summary>確定に理由が必要な差異区分(予定外・超過)か。</summary>
    private static bool RequiresReason(string differenceType) =>
        differenceType is WorkActualDifferenceType.Unscheduled or WorkActualDifferenceType.Over;

    private static void Fail(ValidationContext<ConfirmWorkActualCommand> context, string code, string message) =>
        context.AddFailure(new ValidationFailure(nameof(ConfirmWorkActualCommand.Id), message) { ErrorCode = code });
}
