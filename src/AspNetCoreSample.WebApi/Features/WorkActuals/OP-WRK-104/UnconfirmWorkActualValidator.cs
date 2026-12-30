using AspNetCoreSample.DataModel.Models;

using FluentValidation;
using FluentValidation.Results;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// DT-WRK-104 確定解除可否。
/// </summary>
public sealed class UnconfirmWorkActualValidator : AbstractValidator<UnconfirmWorkActualCommand>
{
    public UnconfirmWorkActualValidator(SampleContext db)
    {
        RuleFor(x => x.Id).CustomAsync(async (id, context, ct) =>
        {
            var status = await db.WorkActuals
                .Where(a => a.Id == id)
                .Select(a => a.Status)
                .SingleOrDefaultAsync(ct);

            // 存在しない場合は Loader が NotFound にする
            if (status is not null && status != WorkActualStatus.Confirmed)
            {
                context.AddFailure(new ValidationFailure(nameof(UnconfirmWorkActualCommand.Id), WorkActualErrors.NotConfirmedMessage)
                {
                    ErrorCode = WorkActualErrors.NotConfirmed,
                });
            }
        });
    }
}
