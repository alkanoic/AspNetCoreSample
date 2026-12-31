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
            else if (WorkActualRules.IsReasonTooLong(command.Reason))
            {
                Fail(context, WorkActualErrors.ReasonTooLong, WorkActualErrors.ReasonTooLongMessage);
            }
            else if (string.IsNullOrWhiteSpace(command.Reason)
                && (await resolver.ResolveSavedAsync(command.Id, ct)).DifferenceType != WorkActualDifferenceType.None)
            {
                Fail(context, WorkActualErrors.ConfirmRequiresReason, WorkActualErrors.ConfirmRequiresReasonMessage);
            }
        });
    }

    private static void Fail(ValidationContext<ConfirmWorkActualCommand> context, string code, string message) =>
        context.AddFailure(new ValidationFailure(nameof(ConfirmWorkActualCommand.Id), message) { ErrorCode = code });
}
