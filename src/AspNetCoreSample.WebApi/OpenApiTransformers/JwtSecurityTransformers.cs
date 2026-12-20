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
/// [Authorize] / RequireAuthorization() が付いた操作にセキュリティ要件を付与する
/// </summary>
public class JwtSecurityRequirementTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAuthorizeData>().Any() && !metadata.OfType<IAllowAnonymous>().Any())
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(JwtSecuritySchemeTransformer.SchemeName, context.Document)] = [],
            });
        }
        return Task.CompletedTask;
    }
}
