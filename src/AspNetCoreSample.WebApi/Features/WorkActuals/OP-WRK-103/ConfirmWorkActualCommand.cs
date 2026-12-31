namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-103 確定。差異区分が「なし」でない場合は <paramref name="Reason"/> が必須(DT-WRK-102)。
/// </summary>
public sealed record ConfirmWorkActualCommand(int Id, int RowVersion, string? Reason, string UserName);
