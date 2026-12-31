namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-104 確定解除。
/// </summary>
public sealed record UnconfirmWorkActualCommand(int Id, int RowVersion, string UserName);
