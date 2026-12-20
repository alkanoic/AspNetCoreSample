namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-004 確定解除。
/// </summary>
public sealed record UnconfirmWorkScheduleCommand(int Id, int RowVersion, string UserName);
