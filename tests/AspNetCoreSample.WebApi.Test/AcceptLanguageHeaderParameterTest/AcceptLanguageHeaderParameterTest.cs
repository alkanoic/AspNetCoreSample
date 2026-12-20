using AspNetCoreSample.WebApi.OpenApiTransformers;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace AspNetCoreSample.WebApi.Test;

public sealed class AcceptLanguageHeaderParameterTest
{
    [Fact]
    [Trait("Category", nameof(AcceptLanguageHeaderParameterTest))]
    public async Task TransformAddsAcceptLanguageHeaderParameter()
    {
        var transformer = new AcceptLanguageHeaderParameter();
        var operation = new OpenApiOperation();
        var context = new OpenApiOperationTransformerContext
        {
            DocumentName = "v1",
            Description = new Microsoft.AspNetCore.Mvc.ApiExplorer.ApiDescription(),
            ApplicationServices = null!,
        };

        await transformer.TransformAsync(operation, context, TestContext.Current.CancellationToken);

        var parameter = Assert.Single(operation.Parameters!);
        Assert.Equal("Accept-Language", parameter.Name);
        Assert.Equal(ParameterLocation.Header, parameter.In);
        Assert.True(parameter.Required);
        Assert.Equal("ja-JP", parameter.Schema!.Default!.GetValue<string>());
        Assert.Contains(parameter.Schema.Enum!, e => e!.GetValue<string>() == "ja-JP");
        Assert.Contains(parameter.Schema.Enum!, e => e!.GetValue<string>() == "en-US");
    }
}
