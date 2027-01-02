namespace AspNetCoreSample.Mvc.Options;

/// <summary>
/// 一般利用者向け（BtoC）のサンプルが使う Keycloak の設定。社内向けの <see cref="KeycloakOptions"/> とは realm を分ける。
/// </summary>
public class ConsumerKeycloakOptions
{
    public const string Position = "ConsumerKeycloakOptions";

    public string Authority { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>接続先が設定されているか。Keycloak がない環境では設定せず、サンプルを使えない状態で表示する</summary>
    public bool IsConfigured => !string.IsNullOrEmpty(Authority) && !string.IsNullOrEmpty(ClientId);
}
