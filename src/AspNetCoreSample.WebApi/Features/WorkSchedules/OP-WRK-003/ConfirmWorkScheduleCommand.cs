namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-003 確定。
/// </summary>
public sealed record ConfirmWorkScheduleCommand(int Id, int RowVersion, string UserName);
