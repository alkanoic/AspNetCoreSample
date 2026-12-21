namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-103 確定。差異区分が予定外・超過の場合は <paramref name="Reason"/> が必須(DT-WRK-102)。
/// </summary>
public sealed record ConfirmWorkActualCommand(int Id, int RowVersion, string? Reason, string UserName);
