using AspNetCoreSample.WebApi.Hubs;
using AspNetCoreSample.WebApi.Models;

using Microsoft.AspNetCore.SignalR;

namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// QRコード通知エンドポイント（/api/QrCode）
/// </summary>
public static class QrCodeEndpoints
{
    public static IEndpointRouteBuilder MapQrCodeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/QrCode", Post).WithName("QrCode_Post").WithTags("QrCode");
        return app;
    }

    public static async Task<IResult> Post(QrCodeRequest model, IHubContext<QrCodeHub> hubContext)
    {
        await hubContext.Clients.All.SendAsync("ReceiveQRCodeData", model.QrCode);
        return Results.Ok();
    }
}
