using System.Text.Json.Nodes;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace AspNetCoreSample.WebApi.OpenApiTransformers;

/// <summary>
/// OpenAPI で Accept-Language を切り替えるためのヘッダーパラメータを全操作に追加する
/// </summary>
public class AcceptLanguageHeaderParameter : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "Accept-Language",
            In = ParameterLocation.Header,
            Description = "Language preference for the response.",
            Required = true,
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Default = JsonValue.Create("ja-JP"),
                Enum = [JsonValue.Create("ja-JP"), JsonValue.Create("en-US")],
            },
        });
        return Task.CompletedTask;
    }
}
