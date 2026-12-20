using AspNetCoreSample.WebApi.Models;
using AspNetCoreSample.WebApi.Models.Keycloak;
using AspNetCoreSample.WebApi.Services.Keycloak.Admin;

using FluentValidation;

using Microsoft.AspNetCore.Mvc;

namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// Keycloak 管理系エンドポイント（/api/Keycloak、既定で認証必須）
/// </summary>
public static class KeycloakEndpoints
{
    public static IEndpointRouteBuilder MapKeycloakEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/Keycloak").WithTags("Keycloak").RequireAuthorization();

        group.MapGet("/FetchUser", FetchUser).WithName("Keycloak_FetchUser").WithSummary("ユーザー情報を取得");
        group.MapPost("/CreateUser", CreateUser).WithName("Keycloak_CreateUser").WithSummary("ユーザーを作成する（認証済みユーザー用）");
        group.MapPost("/CreateUserAdmin", CreateUserAdmin).WithName("Keycloak_CreateUserAdmin")
            .WithSummary("ユーザーを作成する（管理者権限で実行・認証不要）")
            .AllowAnonymous();
        group.MapPut("/UpdateUser", UpdateUser).WithName("Keycloak_UpdateUser").WithSummary("ユーザー情報を更新する");
        group.MapPut("/UpdateUserByUsername", UpdateUserByUsername).WithName("Keycloak_UpdateUserByUsername").WithSummary("ユーザー名でユーザー情報を更新する");
        group.MapPut("/ChangePassword", ChangePassword).WithName("Keycloak_ChangePassword").WithSummary("ユーザーのパスワードを変更する");
        group.MapPut("/ChangePasswordByUsername", ChangePasswordByUsername).WithName("Keycloak_ChangePasswordByUsername").WithSummary("ユーザー名でパスワードを変更する");
        group.MapPut("/ResetPasswordByEmail", ResetPasswordByEmail).WithName("Keycloak_ResetPasswordByEmail").WithSummary("ユーザーのパスワードをリセットするためのメールを送信");
        group.MapPut("/ResetPasswordByEmailByUsername", ResetPasswordByEmailByUsername).WithName("Keycloak_ResetPasswordByEmailByUsername").WithSummary("ユーザー名でパスワードリセットメールを送信");
        group.MapDelete("/DeleteUser/{userId}", DeleteUser).WithName("Keycloak_DeleteUser").WithSummary("ユーザーを削除する");
        group.MapDelete("/DeleteUserByUsername/{username}", DeleteUserByUsername).WithName("Keycloak_DeleteUserByUsername").WithSummary("ユーザー名でユーザーを削除する");
        group.MapGet("/FetchRoles", FetchRoles).WithName("Keycloak_FetchRoles").WithSummary("Realmに登録されているロール一覧を取得");
        group.MapGet("/FetchUserRoleMappings", FetchUserRoleMappings).WithName("Keycloak_FetchUserRoleMappings").WithSummary("ユーザーに登録されているロール一覧を取得");
        group.MapPost("/AddUserRoleMapping", AddUserRoleMapping).WithName("Keycloak_AddUserRoleMapping").WithSummary("ユーザーにロールをアタッチする");
        group.MapDelete("/DeleteUserRoleMapping", DeleteUserRoleMapping).WithName("Keycloak_DeleteUserRoleMapping").WithSummary("ユーザーからロールをデタッチする");
        group.MapGet("/FetchClients", FetchClients).WithName("Keycloak_FetchClients").WithSummary("Client一覧を取得する");
        group.MapGet("/FetchClient", FetchClient).WithName("Keycloak_FetchClient").WithSummary("ClientをClientIdで検索して取得する");
        group.MapGet("/FetchClientRoles", FetchClientRoles).WithName("Keycloak_FetchClientRoles").WithSummary("Client-Roleの一覧を取得する");
        group.MapGet("/FetchUserClientRoles", FetchUserClientRoles).WithName("Keycloak_FetchUserClientRoles").WithSummary("ユーザーに紐づくClient-Roleを取得する");
        group.MapPost("/AddUserClientRoleMappings", AddUserClientRoleMappings).WithName("Keycloak_AddUserClientRoleMappings").WithSummary("ユーザーにClient-Roleをアタッチする");
        group.MapDelete("/DeleteUserClientRoleMapping", DeleteUserClientRoleMapping).WithName("Keycloak_DeleteUserClientRoleMapping").WithSummary("ユーザーからClient-Roleをデタッチする");

        return app;
    }

    /// <summary>検証 + 共通の例外→HTTPステータス変換</summary>
    private static async Task<IResult> ValidateAndRun<T>(
        T input, IValidator<T> validator, ILogger logger, Func<Task<IResult>> func, CancellationToken ct)
    {
        try
        {
            var result = await validator.ValidateAsync(input, ct);
            if (!result.IsValid)
            {
                return Results.BadRequest(new WebApiFailResponse(result));
            }

            return await func();
        }
        catch (Exception ex)
        {
            return ToErrorResult(ex, logger);
        }
    }

    private static IResult ToErrorResult(Exception ex, ILogger logger)
    {
        switch (ex)
        {
            case UnauthorizedAccessException:
                return Results.Unauthorized();
            case InvalidDataException:
                logger.LogWarning(ex, "Invalid data in KeycloakEndpoints");
                return Results.BadRequest(new WebApiFailResponse("Invalid request data"));
            default:
                logger.LogError(ex, "Unexpected error in KeycloakEndpoints");
                return Results.Json(new WebApiFailResponse("Internal server error"), statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    private static string GetAccessToken(HttpContext context)
    {
        return context.Request.Headers.Authorization.ToString().Replace("Bearer ", "");
    }

    private static Task<IResult> FetchUser(
        string username, HttpContext context, IKeycloakService keycloak,
        IValidator<FetchUserInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(new FetchUserInput { Username = username }, validator, logger, async () =>
        {
            var request = new FetchUserRequest { AccessToken = GetAccessToken(context), Username = username };
            return Results.Ok(await keycloak.FetchUserAsync(request, ct));
        }, ct);
    }

    private static CreateUserRequest ToCreateUserRequest(CreateUserInput input) => new()
    {
        Username = input.Username,
        FirstName = input.FirstName,
        LastName = input.LastName,
        Email = input.Email,
        Enabled = true,
        Credentials = new List<Credential> { new(input.Password) },
        Attributes = input.Attributes
    };

    private static Task<IResult> CreateUser(
        CreateUserInput input, IKeycloakService keycloak,
        IValidator<CreateUserInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
            Results.Ok(await keycloak.CreateUserAsync(ToCreateUserRequest(input), ct)), ct);
    }

    private static Task<IResult> CreateUserAdmin(
        CreateUserInput input, IKeycloakService keycloak,
        IValidator<CreateUserInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            // 管理者トークンを取得してユーザー作成
            var adminToken = await keycloak.GetAdminAccessTokenAsync(ct);
            var response = await keycloak.CreateUserWithTokenAsync(ToCreateUserRequest(input), adminToken.AccessToken, ct);
            return Results.Ok(response);
        }, ct);
    }

    private static Task<IResult> UpdateUser(
        UpdateUserInput input, IKeycloakService keycloak,
        IValidator<UpdateUserInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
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
            return Results.Ok();
        }, ct);
    }

    private static Task<IResult> UpdateUserByUsername(
        UpdateUserByUsernameInput input, IKeycloakService keycloak,
        IValidator<UpdateUserByUsernameInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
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
            return Results.Ok();
        }, ct);
    }

    private static Task<IResult> ChangePassword(
        ChangePasswordInput input, IKeycloakService keycloak,
        IValidator<ChangePasswordInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = new ChangePasswordRequest { Credential = new Credential(input.Password) };
            await keycloak.ChangePasswordAsync(input.UserId, request, ct);
            return Results.Ok();
        }, ct);
    }

    private static Task<IResult> ChangePasswordByUsername(
        ChangePasswordByUsernameInput input, IKeycloakService keycloak,
        IValidator<ChangePasswordByUsernameInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = new ChangePasswordRequest { Credential = new Credential(input.Password) };
            await keycloak.ChangePasswordByUsernameAsync(input.Username, request, ct);
            return Results.Ok();
        }, ct);
    }

    private static Task<IResult> ResetPasswordByEmail(
        ResetPasswordByEmailInput input, IKeycloakService keycloak,
        IValidator<ResetPasswordByEmailInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            await keycloak.ResetPasswordByEmailAsync(input.UserId, new ResetPasswordByEmailRequest(), ct);
            return Results.Ok();
        }, ct);
    }

    private static Task<IResult> ResetPasswordByEmailByUsername(
        ResetPasswordByEmailByUsernameInput input, IKeycloakService keycloak,
        IValidator<ResetPasswordByEmailByUsernameInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            await keycloak.ResetPasswordByEmailByUsernameAsync(input.Username, new ResetPasswordByEmailRequest(), ct);
            return Results.Ok();
        }, ct);
    }

    private static Task<IResult> DeleteUser(
        string userId, IKeycloakService keycloak,
        IValidator<DeleteUserInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(new DeleteUserInput { UserId = userId }, validator, logger, async () =>
        {
            await keycloak.DeleteUserAsync(userId, new DeleteUserRequest(), ct);
            return Results.Ok();
        }, ct);
    }

    private static Task<IResult> DeleteUserByUsername(
        string username, IKeycloakService keycloak,
        IValidator<DeleteUserByUsernameInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(new DeleteUserByUsernameInput { Username = username }, validator, logger, async () =>
        {
            await keycloak.DeleteUserByUsernameAsync(username, new DeleteUserRequest(), ct);
            return Results.Ok();
        }, ct);
    }

    private static async Task<IResult> FetchRoles(
        IKeycloakService keycloak, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        try
        {
            return Results.Ok(await keycloak.FetchRolesAsync(ct));
        }
        catch (Exception ex) when (ex is not UnauthorizedAccessException)
        {
            return ToErrorResult(ex, logger);
        }
    }

    private static Task<IResult> FetchUserRoleMappings(
        string userId, IKeycloakService keycloak,
        IValidator<FetchUserRoleMappingsInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(new FetchUserRoleMappingsInput { UserId = userId }, validator, logger, async () =>
        {
            var request = new FetchUserRoleMappingsRequest { UserId = userId };
            return Results.Ok(await keycloak.FetchUserRoleMappingsAsync(request, ct));
        }, ct);
    }

    private static Task<IResult> AddUserRoleMapping(
        AddUserRoleMappingInput input, IKeycloakService keycloak,
        IValidator<AddUserRoleMappingInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = (input.AddUserRoleMappingInputDetails ?? [])
                .Select(a => new AddUserRoleMappingsRequest { Id = a.RoleId, Name = a.RoleName })
                .ToList();
            await keycloak.AddUserRoleMappingAsync(input.UserId, request, ct);
            return Results.Ok();
        }, ct);
    }

    private static Task<IResult> DeleteUserRoleMapping(
        [FromBody] DeleteUserRoleMappingInput input, IKeycloakService keycloak,
        IValidator<DeleteUserRoleMappingInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = (input.DeleteUserRoleMappingInputDetails ?? [])
                .Select(a => new DeleteUserRoleMappingsRequest { Id = a.RoleId, Name = a.RoleName })
                .ToList();
            await keycloak.DeleteUserRoleMappingAsync(input.UserId, request, ct);
            return Results.Ok();
        }, ct);
    }

    private static async Task<IResult> FetchClients(
        HttpContext context, IKeycloakService keycloak, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        try
        {
            var request = new FetchClientsRequest { AccessToken = GetAccessToken(context) };
            return Results.Ok(await keycloak.FetchClientsAsync(request, ct));
        }
        catch (Exception ex)
        {
            return ToErrorResult(ex, logger);
        }
    }

    private static Task<IResult> FetchClient(
        string clientId, HttpContext context, IKeycloakService keycloak,
        IValidator<FetchClientInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(new FetchClientInput { ClientId = clientId }, validator, logger, async () =>
        {
            var request = new FetchClientRequest { AccessToken = GetAccessToken(context), ClientId = clientId };
            return Results.Ok(await keycloak.FetchClientAsync(request, ct));
        }, ct);
    }

    private static Task<IResult> FetchClientRoles(
        string clientUuid, HttpContext context, IKeycloakService keycloak,
        IValidator<FetchClientRolesInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(new FetchClientRolesInput { ClientUuid = clientUuid }, validator, logger, async () =>
        {
            var request = new FetchClientRolesRequest { AccessToken = GetAccessToken(context), ClientUuid = clientUuid };
            return Results.Ok(await keycloak.FetchClientRolesAsync(request, ct));
        }, ct);
    }

    private static Task<IResult> FetchUserClientRoles(
        string userId, string clientUuid, HttpContext context, IKeycloakService keycloak,
        IValidator<FetchUserClientRolesInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(new FetchUserClientRolesInput { UserId = userId, ClientUuid = clientUuid }, validator, logger, async () =>
        {
            var request = new FetchUserClientRolesRequest
            {
                AccessToken = GetAccessToken(context),
                UserId = userId,
                ClientUuid = clientUuid
            };
            return Results.Ok(await keycloak.FetchUserClientRolesAsync(request, ct));
        }, ct);
    }

    private static Task<IResult> AddUserClientRoleMappings(
        AddUserClientRoleMappingInput input, IKeycloakService keycloak,
        IValidator<AddUserClientRoleMappingInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = (input.AddUserRoleMappingInputDetails ?? [])
                .Select(a => new AddUserRoleMappingsRequest { Id = a.RoleId, Name = a.RoleName })
                .ToList();
            await keycloak.AddUserClientRoleMappingAsync(input.UserId, input.ClientUuid, request, ct);
            return Results.Ok();
        }, ct);
    }

    private static Task<IResult> DeleteUserClientRoleMapping(
        [FromBody] DeleteUserClientRoleMappingInput input, IKeycloakService keycloak,
        IValidator<DeleteUserClientRoleMappingInput> validator, ILogger<KeycloakEndpointsMarker> logger, CancellationToken ct)
    {
        return ValidateAndRun(input, validator, logger, async () =>
        {
            var request = (input.DeleteUserRoleMappingInputDetails ?? [])
                .Select(a => new DeleteUserRoleMappingsRequest { Id = a.RoleId, Name = a.RoleName })
                .ToList();
            await keycloak.DeleteUserClientRoleMappingAsync(input.UserId, input.ClientUuid, request, ct);
            return Results.Ok();
        }, ct);
    }
}

/// <summary>ILogger のカテゴリ用マーカー（static class はジェネリクス引数にできないため）</summary>
public sealed class KeycloakEndpointsMarker;
