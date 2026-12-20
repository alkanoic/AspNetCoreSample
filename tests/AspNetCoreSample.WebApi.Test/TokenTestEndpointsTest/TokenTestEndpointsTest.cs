using AspNetCoreSample.WebApi.Endpoints;

namespace AspNetCoreSample.WebApi.Test;

public sealed class TokenTestEndpointsTest
{
    [Fact]
    [Trait("Category", nameof(TokenTestEndpointsTest))]
    public async Task SampleReturnsInput()
    {
        var result = await TokenTestEndpoints.Sample("hello");

        Assert.Equal("hello", result);
    }

    [Fact]
    [Trait("Category", nameof(TokenTestEndpointsTest))]
    public async Task SampleUserReturnsInput()
    {
        var result = await TokenTestEndpoints.SampleUser("world");

        Assert.Equal("world", result);
    }

    [Fact]
    [Trait("Category", nameof(TokenTestEndpointsTest))]
    public async Task SampleAdminReturnsInput()
    {
        var result = await TokenTestEndpoints.SampleAdmin("admin-data");

        Assert.Equal("admin-data", result);
    }
}
