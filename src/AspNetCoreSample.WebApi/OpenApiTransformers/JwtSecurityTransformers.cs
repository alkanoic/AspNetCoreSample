using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace AspNetCoreSample.WebApi.OpenApiTransformers;

/// <summary>
/// ドキュメントに JWT Bearer のセキュリティスキームとタイトルを設定する
/// </summary>
public class JwtSecuritySchemeTransformer : IOpenApiDocumentTransformer
{
    public const string SchemeName = "JWT";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Info.Title = "AspNetCoreSample WebApi";
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[SchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = JwtBearerDefaults.AuthenticationScheme,
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Bearer {token}",
        };
        return Task.CompletedTask;
    }
}

/// <summary>
/// [Authorize] / RequireAuthorization() が付いた操作にセキュリティ要件を付与する。
/// 権限ポリシーを要求する操作は、要件の値にポリシー名を並べる(文書の API 一覧の生成元になる)
/// </summary>
public class JwtSecurityRequirementTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAuthorizeData>().Any() && !metadata.OfType<IAllowAnonymous>().Any())
        {
            var policies = metadata.OfType<IAuthorizeData>()
                .Select(a => a.Policy)
                .OfType<string>()
                .Distinct()
                .Order(StringComparer.Ordinal)
                .ToList();
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(JwtSecuritySchemeTransformer.SchemeName, context.Document)] = policies,
            });
        }
        return Task.CompletedTask;
    }
}
