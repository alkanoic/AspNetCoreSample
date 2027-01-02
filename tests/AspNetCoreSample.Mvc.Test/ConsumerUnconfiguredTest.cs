using System.Net;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AspNetCoreSample.Mvc.Test;

/// <summary>一般利用者向けのサンプルの、Keycloak の接続先がない環境での検査。コンテナは使わない。</summary>
public sealed class ConsumerUnconfiguredTest : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory =
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
    private readonly HttpClient _client;

    public ConsumerUnconfiguredTest()
    {
        _client = _factory.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task ボタンを押せない状態で表示する()
    {
        var html = WebUtility.HtmlDecode(await _client.GetStringAsync("/Consumer", TestContext.Current.CancellationToken));

        Assert.Contains("disabled>新規登録</button>", html);
        Assert.Contains("disabled>ログイン</button>", html);
        Assert.Contains("この環境では使えません", html);
        Assert.DoesNotContain("/Consumer/Register", html);
        Assert.DoesNotContain("/Consumer/MyPage", html);
    }

    [Theory]
    [InlineData("/Consumer/Register")]
    [InlineData("/Consumer/MyPage")]
    public async Task URLを直接開いてもトップに戻る(string path)
    {
        var response = await _client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Consumer", new Uri(_client.BaseAddress!, response.Headers.Location!).AbsolutePath);
    }

    [Fact]
    public async Task ほかのページは表示できる()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/", TestContext.Current.CancellationToken)).StatusCode);
    }
}
