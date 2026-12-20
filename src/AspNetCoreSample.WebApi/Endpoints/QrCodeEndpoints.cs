using AspNetCoreSample.WebApi.Hubs;
using AspNetCoreSample.WebApi.Models;

using Microsoft.AspNetCore.Http.HttpResults;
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

    /// <summary>QRコードのデータを接続中の全クライアントへ通知する</summary>
    /// <param name="model">QRコードのデータ</param>
    /// <param name="hubContext">SignalR ハブ</param>
    public static async Task<Ok> Post(QrCodeRequest model, IHubContext<QrCodeHub> hubContext)
    {
        await hubContext.Clients.All.SendAsync("ReceiveQRCodeData", model.QrCode);
        return TypedResults.Ok();
    }
}
