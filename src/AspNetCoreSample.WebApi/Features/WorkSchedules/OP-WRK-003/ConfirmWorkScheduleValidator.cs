using AspNetCoreSample.DataModel.Models;

using FluentValidation;
using FluentValidation.Results;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// DT-WRK-002 確定可否。状態と明細件数の組で結果が決まるため 1 回の問い合わせで判定する。
/// </summary>
public sealed class ConfirmWorkScheduleValidator : AbstractValidator<ConfirmWorkScheduleCommand>
{
    public ConfirmWorkScheduleValidator(SampleContext db)
    {
        RuleFor(x => x.Id).CustomAsync(async (id, context, ct) =>
        {
            var state = await db.WorkSchedules
                .Where(s => s.Id == id)
                .Select(s => new { s.Status, DetailCount = s.WorkScheduleDetails.Count })
                .SingleOrDefaultAsync(ct);
            if (state is null)
            {
                return; // 存在しない場合は Loader が NotFound にする
            }

            if (state.Status == WorkScheduleStatus.Confirmed)
            {
                Fail(context, WorkScheduleErrors.AlreadyConfirmed, WorkScheduleErrors.AlreadyConfirmedMessage);
            }
            else if (state.DetailCount < 1)
            {
                Fail(context, WorkScheduleErrors.ConfirmRequiresDetail, WorkScheduleErrors.ConfirmRequiresDetailMessage);
            }
        });
    }

    private static void Fail(ValidationContext<ConfirmWorkScheduleCommand> context, string code, string message) =>
        context.AddFailure(new ValidationFailure(nameof(ConfirmWorkScheduleCommand.Id), message) { ErrorCode = code });
}
