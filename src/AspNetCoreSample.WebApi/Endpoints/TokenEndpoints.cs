using AspNetCoreSample.WebApi.Models;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;

using FluentValidation;

namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// トークン関連エンドポイント（/api/Token）
/// </summary>
public static class TokenEndpoints
{
    public static IEndpointRouteBuilder MapTokenEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/Token").WithTags("Token");

        group.MapPost("/Auth", Auth).WithName("Token_Auth")
            .WithSummary("Keycloakによる認証を行う")
            .WithDescription("ユーザ名およびパスワードからAccessTokenおよびRefreshTokenを取得する");
        group.MapPost("/RefreshToken", RefreshToken).WithName("Token_RefreshToken")
            .WithSummary("RefreshTokenを使用してAccessTokenを更新する");
        group.MapPost("/RevokeToken", RevokeToken).WithName("Token_RevokeToken")
            .WithSummary("RefreshTokenを無効化する");

        return app;
    }

    private static async Task<IResult> Auth(
        TokenRequest request,
        IValidator<TokenRequest> validator,
        ITokenService tokenService,
        ILogger<TokenEndpointsMarker> logger,
        CancellationToken ct)
    {
        try
        {
            var result = await validator.ValidateAsync(request, ct);
            if (!result.IsValid)
            {
                return Results.BadRequest(new WebApiFailResponse(result));
            }
            return Results.Ok(await tokenService.AuthTokenAsync(request, ct));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Authentication failed");
            return Results.BadRequest(new WebApiFailResponse("Authentication failed"));
        }
    }

    private static async Task<IResult> RefreshToken(
        UpdateTokenRequest request,
        IValidator<UpdateTokenRequest> validator,
        ITokenService tokenService,
        ILogger<TokenEndpointsMarker> logger,
        CancellationToken ct)
    {
        try
        {
            var result = await validator.ValidateAsync(request, ct);
            if (!result.IsValid)
            {
                return Results.BadRequest(new WebApiFailResponse(result));
            }
            return Results.Ok(await tokenService.RefreshTokenAsync(request, ct));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Token refresh failed");
            return Results.BadRequest(new WebApiFailResponse("Token refresh failed"));
        }
    }

    private static async Task<IResult> RevokeToken(
        RevokeTokenRequest request,
        IValidator<RevokeTokenRequest> validator,
        ITokenService tokenService,
        ILogger<TokenEndpointsMarker> logger,
        CancellationToken ct)
    {
        try
        {
            var result = await validator.ValidateAsync(request, ct);
            if (!result.IsValid)
            {
                return Results.BadRequest(new WebApiFailResponse(result));
            }
            await tokenService.RevokeTokenAsync(request, ct);
            return Results.Ok();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Token revocation failed");
            return Results.BadRequest(new WebApiFailResponse("Token revocation failed"));
        }
    }
}

/// <summary>ILogger / ILocalizer のカテゴリ用マーカー（static class はジェネリクス引数にできないため）</summary>
public sealed class TokenEndpointsMarker;
