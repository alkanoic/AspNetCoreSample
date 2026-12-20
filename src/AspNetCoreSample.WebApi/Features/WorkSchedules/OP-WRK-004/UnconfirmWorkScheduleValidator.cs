using AspNetCoreSample.DataModel.Models;

using FluentValidation;
using FluentValidation.Results;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// DT-WRK-003 確定解除可否。他塊(WORK_ACTUAL)は存在確認のみ参照する。
/// DT の行順どおり、状態が下書きなら実績の有無にかかわらず WRK-E015 を先に返す。
/// </summary>
public sealed class UnconfirmWorkScheduleValidator : AbstractValidator<UnconfirmWorkScheduleCommand>
{
    public UnconfirmWorkScheduleValidator(SampleContext db)
    {
        RuleFor(x => x.Id).CustomAsync(async (id, context, ct) =>
        {
            var status = await db.WorkSchedules
                .Where(s => s.Id == id)
                .Select(s => s.Status)
                .SingleOrDefaultAsync(ct);
            if (status is null)
            {
                return; // 存在しない場合は Loader が NotFound にする
            }

            if (status != WorkScheduleStatus.Confirmed)
            {
                Fail(context, WorkScheduleErrors.NotConfirmed, WorkScheduleErrors.NotConfirmedMessage);
            }
            else if (await db.WorkActuals.AnyAsync(a => a.WorkScheduleId == id, ct))
            {
                Fail(context, WorkScheduleErrors.UnconfirmBlockedByActual, WorkScheduleErrors.UnconfirmBlockedByActualMessage);
            }
        });
    }

    private static void Fail(ValidationContext<UnconfirmWorkScheduleCommand> context, string code, string message) =>
        context.AddFailure(new ValidationFailure(nameof(UnconfirmWorkScheduleCommand.Id), message) { ErrorCode = code });
}
