using AspNetCoreSample.WebApi.Models;
using AspNetCoreSample.WebApi.Services.Keycloak.Token;

using FluentValidation;

using Microsoft.AspNetCore.Http.HttpResults;

namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// トークン関連エンドポイント（/api/Token）
/// </summary>
public static class TokenEndpoints
{
    public static IEndpointRouteBuilder MapTokenEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/Token").WithTags("Token");

        group.MapPost("/Auth", Auth).WithName("Token_Auth");
        group.MapPost("/RefreshToken", RefreshToken).WithName("Token_RefreshToken");
        group.MapPost("/RevokeToken", RevokeToken).WithName("Token_RevokeToken");

        return app;
    }

    /// <summary>Keycloakによる認証を行う</summary>
    /// <param name="request">ユーザ名およびパスワード</param>
    /// <returns>AccessTokenおよびRefreshToken。失敗時は 400</returns>
    internal static async Task<Results<Ok<TokenResponse>, BadRequest<WebApiFailResponse>>> Auth(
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
                return TypedResults.BadRequest(new WebApiFailResponse(result));
            }
            return TypedResults.Ok(await tokenService.AuthTokenAsync(request, ct));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Authentication failed");
            return TypedResults.BadRequest(new WebApiFailResponse("Authentication failed"));
        }
    }

    /// <summary>RefreshTokenを使用してAccessTokenを更新する</summary>
    /// <param name="request">RefreshToken</param>
    /// <returns>AccessTokenおよびRefreshToken。失敗時は 400</returns>
    internal static async Task<Results<Ok<TokenResponse>, BadRequest<WebApiFailResponse>>> RefreshToken(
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
                return TypedResults.BadRequest(new WebApiFailResponse(result));
            }
            return TypedResults.Ok(await tokenService.RefreshTokenAsync(request, ct));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Token refresh failed");
            return TypedResults.BadRequest(new WebApiFailResponse("Token refresh failed"));
        }
    }

    /// <summary>RefreshTokenを無効化する</summary>
    /// <param name="request">RefreshToken</param>
    /// <returns>なし（成功時は 200）。失敗時は 400</returns>
    internal static async Task<Results<Ok, BadRequest<WebApiFailResponse>>> RevokeToken(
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
                return TypedResults.BadRequest(new WebApiFailResponse(result));
            }
            await tokenService.RevokeTokenAsync(request, ct);
            return TypedResults.Ok();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Token revocation failed");
            return TypedResults.BadRequest(new WebApiFailResponse("Token revocation failed"));
        }
    }
}

/// <summary>ILogger / ILocalizer のカテゴリ用マーカー（static class はジェネリクス引数にできないため）</summary>
public sealed class TokenEndpointsMarker;
