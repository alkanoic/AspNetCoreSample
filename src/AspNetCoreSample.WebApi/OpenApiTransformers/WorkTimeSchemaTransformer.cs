using AspNetCoreSample.WebApi.Features.WorkTimes;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace AspNetCoreSample.WebApi.OpenApiTransformers;

/// <summary>
/// 独自の変換で文字列にしている <see cref="WorkTime"/> を、OpenAPI でも文字列として表す
/// </summary>
public class WorkTimeSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.JsonTypeInfo.Type == typeof(WorkTime))
        {
            schema.Type = JsonSchemaType.String;
            schema.Pattern = WorkTime.Pattern;
            schema.Description = "勤務日の 0:00 から数えた時刻（時:分）。翌日の時刻は 24 時を超えて書く（翌 5:00 は 29:00）";
        }

        return Task.CompletedTask;
    }
}
