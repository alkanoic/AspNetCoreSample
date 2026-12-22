using AspNetCoreSample.WebApi.Models;
using AspNetCoreSample.WebApi.Models.Keycloak;
using AspNetCoreSample.WebApi.Services.Keycloak.Admin;

using FluentValidation;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;

namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// Keycloak 管理系エンドポイント（/api/Keycloak、既定で <see cref="AdminPolicy"/> ポリシー必須）。
/// ロールの付与などはサーバーの管理者トークンで Keycloak を呼ぶため、呼び出し元の権限をここで確認する。
/// 例外は CreateUserAdmin だけで、MVC の自己登録デモ（KeycloakUser 画面）から匿名で呼ばれる
/// </summary>
public static class KeycloakEndpoints
{
    /// <summary>管理者のロールを要求するポリシー名（policies / role_policies テーブルで対応づける）</summary>
    public const string AdminPolicy = "Admin";

    public static IEndpointRouteBuilder MapKeycloakEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/Keycloak").WithTags("Keycloak").RequireAuthorization(AdminPolicy)
            .WithMetadata(
                new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(void)),
                new ProducesResponseTypeMetadata(StatusCodes.Status403Forbidden, typeof(void)));

        group.MapGet("/FetchUser", FetchUser).WithName("Keycloak_FetchUser");
        group.MapPost("/CreateUser", CreateUser).WithName("Keycloak_CreateUser");
        group.MapPost("/CreateUserAdmin", CreateUserAdmin).WithName("Keycloak_CreateUserAdmin").AllowAnonymous();
        group.MapPut("/UpdateUser", UpdateUser).WithName("Keycloak_UpdateUser");
        group.MapPut("/UpdateUserByUsername", UpdateUserByUsername).WithName("Keycloak_UpdateUserByUsername");
        group.MapPut("/ChangePassword", ChangePassword).WithName("Keycloak_ChangePassword");
        group.MapPut("/ChangePasswordByUsername", ChangePasswordByUsername).WithName("Keycloak_ChangePasswordByUsername");
        group.MapPut("/ResetPasswordByEmail", ResetPasswordByEmail).WithName("Keycloak_ResetPasswordByEmail");
        group.MapPut("/ResetPasswordByEmailByUsername", ResetPasswordByEmailByUsername).WithName("Keycloak_ResetPasswordByEmailByUsername");
        group.MapDelete("/DeleteUser/{userId}", DeleteUser).WithName("Keycloak_DeleteUser");
        group.MapDelete("/DeleteUserByUsername/{username}", DeleteUserByUsername).WithName("Keycloak_DeleteUserByUsername");
        group.MapGet("/FetchRoles", FetchRoles).WithName("Keycloak_FetchRoles");
        group.MapGet("/FetchUserRoleMappings", FetchUserRoleMappings).WithName("Keycloak_FetchUserRoleMappings");
        group.MapPost("/AddUserRoleMapping", AddUserRoleMapping).WithName("Keycloak_AddUserRoleMapping");
        group.MapDelete("/DeleteUserRoleMapping", DeleteUserRoleMapping).WithName("Keycloak_DeleteUserRoleMapping");
        group.MapGet("/FetchClients", FetchClients).WithName("Keycloak_FetchClients");
        group.MapGet("/FetchClient", FetchClient).WithName("Keycloak_FetchClient");
        group.MapGet("/FetchClientRoles", FetchClientRoles).WithName("Keycloak_FetchClientRoles");
        group.MapGet("/FetchUserClientRoles", FetchUserClientRoles).WithName("Keycloak_FetchUserClientRoles");
        group.MapPost("/AddUserClientRoleMappings", AddUserClientRoleMappings).WithName("Keycloak_AddUserClientRoleMappings");
        group.MapDelete("/DeleteUserClientRoleMapping", DeleteUserClientRoleMapping).WithName("Keycloak_DeleteUserClientRoleMapping");

        return app;
    }

    /// <summary>検証 + 共通の例外→HTTPステータス変換</summary>
    internal static async Task<Results<TOk, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> ValidateAndRun<TInput, TOk>(
        TInput input, IValidator<TInput> validator, ILogger logger, Func<Task<TOk>> func, CancellationToken ct)
        where TOk : IResult
    {
        try
        {
            var result = await validator.ValidateAsync(input, ct);
            if (!result.IsValid)
            {
                return TypedResults.BadRequest(new WebApiFailResponse(result));
            }

            return await func();
        }
        catch (Exception ex)
        {
            return ToErrorResult<TOk>(ex, logger);
        }
    }

    /// <summary>検証なしで共通の例外→HTTPステータス変換のみ行う</summary>
    internal static async Task<Results<TOk, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> Run<TOk>(
        ILogger logger, Func<Task<TOk>> func)
        where TOk : IResult
    {
        try
        {
            return await func();
        }
        catch (Exception ex)
        {
            return ToErrorResult<TOk>(ex, logger);
        }
    }

    internal static Results<TOk, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>> ToErrorResult<TOk>(Exception ex, ILogger logger)
        where TOk : IResult
    {
        switch (ex)
        {
            case UnauthorizedAccessException:
                return TypedResults.Unauthorized();
            case InvalidDataException:
                logger.LogWarning(ex, "Invalid data in KeycloakEndpoints");
                return TypedResults.BadRequest(new WebApiFailResponse("Invalid request data"));
            default:
                logger.LogError(ex, "Unexpected error in KeycloakEndpoints");
                return TypedResults.InternalServerError(new WebApiFailResponse("Internal server error"));
        }
    }

    private static string GetAccessToken(HttpContext context)
    {
        return context.Request.Headers.Authorization.ToString().Replace("Bearer ", "");
    }

    /// <summary>ユーザー情報を取得</summary>
    /// <param name="username">ユーザー名</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok<FetchUserResponse>, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> FetchUser(
        string username, HttpContext context,
        IKeycloakService keycloak,
        IValidator<FetchUserInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(new FetchUserInput { Username = username }, validator, logger, async () =>
        {
            var request = new FetchUserRequest { AccessToken = GetAccessToken(context), Username = username };
            return TypedResults.Ok(await keycloak.FetchUserAsync(request, ct));
        }, ct);
    }

    /// <summary>ユーザーを作成する（認証済みユーザー用）</summary>
    /// <param name="input">ユーザー情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok<CreateUserResponse>, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> CreateUser(
        CreateUserInput input,
        IKeycloakService keycloak,
        IValidator<CreateUserInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            return TypedResults.Ok(await keycloak.CreateUserAsync(new CreateUserRequest
            {
                Username = input.Username,
                FirstName = input.FirstName,
                LastName = input.LastName,
                Email = input.Email,
                Enabled = true,
                Credentials = [new Credential(input.Password)],
                Attributes = input.Attributes
            }, ct));
        }, ct);
    }

    /// <summary>ユーザーを作成する（管理者権限で実行・認証不要）</summary>
    /// <param name="input">ユーザー情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok<CreateUserResponse>, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> CreateUserAdmin(
        CreateUserInput input,
        IKeycloakService keycloak,
        IValidator<CreateUserInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            // 管理者トークンを取得してユーザー作成
            var adminToken = await keycloak.GetAdminAccessTokenAsync(ct);
            var response = await keycloak.CreateUserWithTokenAsync(new CreateUserRequest
            {
                Username = input.Username,
                FirstName = input.FirstName,
                LastName = input.LastName,
                Email = input.Email,
                Enabled = true,
                Credentials = [new Credential(input.Password)],
                Attributes = input.Attributes
            }, adminToken.AccessToken, ct);
            return TypedResults.Ok(response);
        }, ct);
    }

    /// <summary>ユーザー情報を更新する</summary>
    /// <param name="input">ユーザー情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> UpdateUser(
        UpdateUserInput input,
        IKeycloakService keycloak,
        IValidator<UpdateUserInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = new UpdateUserRequest
            {
                FirstName = input.FirstName,
                LastName = input.LastName,
                Email = input.Email,
                Attributes = input.Attributes
            };
            if (!string.IsNullOrWhiteSpace(input.Password))
            {
                request.Credentials = [new Credential(input.Password)];
            }
            await keycloak.UpdateUserAsync(input.UserId, request, ct);
            return TypedResults.Ok();
        }, ct);
    }

    /// <summary>ユーザー名でユーザー情報を更新する</summary>
    /// <param name="input">ユーザー情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> UpdateUserByUsername(
        UpdateUserByUsernameInput input,
        IKeycloakService keycloak,
        IValidator<UpdateUserByUsernameInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = new UpdateUserRequest
            {
                FirstName = input.FirstName,
                LastName = input.LastName,
                Email = input.Email,
                Attributes = input.Attributes
            };
            if (!string.IsNullOrWhiteSpace(input.Password))
            {
                request.Credentials = [new Credential(input.Password)];
            }
            await keycloak.UpdateUserByUsernameAsync(input.Username, request, ct);
            return TypedResults.Ok();
        }, ct);
    }

    /// <summary>ユーザーのパスワードを変更する</summary>
    /// <param name="input">パスワード情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> ChangePassword(
        ChangePasswordInput input,
        IKeycloakService keycloak,
        IValidator<ChangePasswordInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = new ChangePasswordRequest { Credential = new Credential(input.Password) };
            await keycloak.ChangePasswordAsync(input.UserId, request, ct);
            return TypedResults.Ok();
        }, ct);
    }

    /// <summary>ユーザー名でユーザーのパスワードを変更する</summary>
    /// <param name="input">パスワード情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> ChangePasswordByUsername(
        ChangePasswordByUsernameInput input,
        IKeycloakService keycloak,
        IValidator<ChangePasswordByUsernameInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = new ChangePasswordRequest { Credential = new Credential(input.Password) };
            await keycloak.ChangePasswordByUsernameAsync(input.Username, request, ct);
            return TypedResults.Ok();
        }, ct);
    }

    /// <summary>ユーザーのパスワードをリセットするためのメールを送信</summary>
    /// <param name="input">ユーザー情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> ResetPasswordByEmail(
        ResetPasswordByEmailInput input,
        IKeycloakService keycloak,
        IValidator<ResetPasswordByEmailInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            await keycloak.ResetPasswordByEmailAsync(input.UserId, new ResetPasswordByEmailRequest(), ct);
            return TypedResults.Ok();
        }, ct);
    }

    /// <summary>ユーザー名でパスワードをリセットするためのメールを送信</summary>
    /// <param name="input">ユーザー情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> ResetPasswordByEmailByUsername(
        ResetPasswordByEmailByUsernameInput input,
        IKeycloakService keycloak,
        IValidator<ResetPasswordByEmailByUsernameInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            await keycloak.ResetPasswordByEmailByUsernameAsync(input.Username, new ResetPasswordByEmailRequest(), ct);
            return TypedResults.Ok();
        }, ct);
    }

    /// <summary>ユーザーを削除する</summary>
    /// <param name="userId">ユーザーID</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> DeleteUser(
        string userId,
        IKeycloakService keycloak,
        IValidator<DeleteUserInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(new DeleteUserInput { UserId = userId }, validator, logger, async () =>
        {
            await keycloak.DeleteUserAsync(userId, new DeleteUserRequest(), ct);
            return TypedResults.Ok();
        }, ct);
    }

    /// <summary>ユーザー名でユーザーを削除する</summary>
    /// <param name="username">ユーザー名</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> DeleteUserByUsername(
        string username,
        IKeycloakService keycloak,
        IValidator<DeleteUserByUsernameInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(new DeleteUserByUsernameInput { Username = username }, validator, logger, async () =>
        {
            await keycloak.DeleteUserByUsernameAsync(username, new DeleteUserRequest(), ct);
            return TypedResults.Ok();
        }, ct);
    }

    /// <summary>Realmに登録されているロール一覧を取得</summary>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok<List<FetchRoleResponse>>, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> FetchRoles(
        IKeycloakService keycloak,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return Run(logger, async () =>
        {
            return TypedResults.Ok(await keycloak.FetchRolesAsync(ct));
        });
    }

    /// <summary>ユーザーに登録されているロール一覧を取得</summary>
    /// <param name="userId">ユーザーID</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok<List<FetchRoleResponse>>, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> FetchUserRoleMappings(
        string userId,
        IKeycloakService keycloak,
        IValidator<FetchUserRoleMappingsInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(new FetchUserRoleMappingsInput { UserId = userId }, validator, logger, async () =>
        {
            var request = new FetchUserRoleMappingsRequest { UserId = userId };
            return TypedResults.Ok(await keycloak.FetchUserRoleMappingsAsync(request, ct));
        }, ct);
    }

    /// <summary>ユーザーにロールをアタッチする</summary>
    /// <param name="input">ユーザーとロール情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> AddUserRoleMapping(
        AddUserRoleMappingInput input,
        IKeycloakService keycloak,
        IValidator<AddUserRoleMappingInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = (input.AddUserRoleMappingInputDetails ?? [])
                .Select(a => new AddUserRoleMappingsRequest { Id = a.RoleId, Name = a.RoleName })
                .ToList();
            await keycloak.AddUserRoleMappingAsync(input.UserId, request, ct);
            return TypedResults.Ok();
        }, ct);
    }

    /// <summary>ユーザーからロールをデタッチする</summary>
    /// <param name="input">ユーザーとロール情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> DeleteUserRoleMapping(
        [FromBody] DeleteUserRoleMappingInput input,
        IKeycloakService keycloak,
        IValidator<DeleteUserRoleMappingInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = (input.DeleteUserRoleMappingInputDetails ?? [])
                .Select(a => new DeleteUserRoleMappingsRequest { Id = a.RoleId, Name = a.RoleName })
                .ToList();
            await keycloak.DeleteUserRoleMappingAsync(input.UserId, request, ct);
            return TypedResults.Ok();
        }, ct);
    }

    /// <summary>Client一覧を取得する</summary>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok<List<KeycloakClientResponse>>, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> FetchClients(
        HttpContext context,
        IKeycloakService keycloak,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return Run(logger, async () =>
        {
            var request = new FetchClientsRequest { AccessToken = GetAccessToken(context) };
            return TypedResults.Ok(await keycloak.FetchClientsAsync(request, ct));
        });
    }

    /// <summary>ClientをClientIdで検索して取得する</summary>
    /// <param name="clientId">ClientId</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok<KeycloakClientResponse>, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> FetchClient(
        string clientId, HttpContext context,
        IKeycloakService keycloak,
        IValidator<FetchClientInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(new FetchClientInput { ClientId = clientId }, validator, logger, async () =>
        {
            var request = new FetchClientRequest { AccessToken = GetAccessToken(context), ClientId = clientId };
            return TypedResults.Ok(await keycloak.FetchClientAsync(request, ct));
        }, ct);
    }

    /// <summary>Client-Roleの一覧を取得する</summary>
    /// <param name="clientUuid">ClientのUUID</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok<List<FetchRoleResponse>>, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> FetchClientRoles(
        string clientUuid, HttpContext context,
        IKeycloakService keycloak,
        IValidator<FetchClientRolesInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(new FetchClientRolesInput { ClientUuid = clientUuid }, validator, logger, async () =>
        {
            var request = new FetchClientRolesRequest { AccessToken = GetAccessToken(context), ClientUuid = clientUuid };
            return TypedResults.Ok(await keycloak.FetchClientRolesAsync(request, ct));
        }, ct);
    }

    /// <summary>ユーザーに紐づくClient-Roleを取得する</summary>
    /// <param name="userId">ユーザーID</param>
    /// <param name="clientUuid">ClientのUUID</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok<List<FetchRoleResponse>>, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> FetchUserClientRoles(
        string userId, string clientUuid, HttpContext context,
        IKeycloakService keycloak,
        IValidator<FetchUserClientRolesInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(new FetchUserClientRolesInput { UserId = userId, ClientUuid = clientUuid }, validator, logger, async () =>
        {
            var request = new FetchUserClientRolesRequest
            {
                AccessToken = GetAccessToken(context),
                UserId = userId,
                ClientUuid = clientUuid
            };
            return TypedResults.Ok(await keycloak.FetchUserClientRolesAsync(request, ct));
        }, ct);
    }

    /// <summary>ユーザーにClient-Roleをアタッチする</summary>
    /// <param name="input">ユーザー・Client・ロール情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> AddUserClientRoleMappings(
        AddUserClientRoleMappingInput input,
        IKeycloakService keycloak,
        IValidator<AddUserClientRoleMappingInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = (input.AddUserRoleMappingInputDetails ?? [])
                .Select(a => new AddUserRoleMappingsRequest { Id = a.RoleId, Name = a.RoleName })
                .ToList();
            await keycloak.AddUserClientRoleMappingAsync(input.UserId, input.ClientUuid, request, ct);
            return TypedResults.Ok();
        }, ct);
    }

    /// <summary>ユーザーからClient-Roleをデタッチする</summary>
    /// <param name="input">ユーザー・Client・ロール情報</param>
    /// <returns>成功時は 200。入力不正は 400、認証エラーは 401、その他は 500</returns>
    internal static Task<Results<Ok, BadRequest<WebApiFailResponse>, UnauthorizedHttpResult, InternalServerError<WebApiFailResponse>>> DeleteUserClientRoleMapping(
        [FromBody] DeleteUserClientRoleMappingInput input,
        IKeycloakService keycloak,
        IValidator<DeleteUserClientRoleMappingInput> validator,
        ILogger<KeycloakEndpointsMarker> logger,
        CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = (input.DeleteUserRoleMappingInputDetails ?? [])
                .Select(a => new DeleteUserRoleMappingsRequest { Id = a.RoleId, Name = a.RoleName })
                .ToList();
            await keycloak.DeleteUserClientRoleMappingAsync(input.UserId, input.ClientUuid, request, ct);
            return TypedResults.Ok();
        }, ct);
    }
}

/// <summary>ILogger のカテゴリ用マーカー（static class はジェネリクス引数にできないため）</summary>
public sealed class KeycloakEndpointsMarker;
