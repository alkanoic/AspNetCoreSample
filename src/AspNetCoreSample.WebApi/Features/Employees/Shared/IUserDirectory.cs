namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// ログインユーザーの問い合わせ先。従業員と結び付けるユーザーが存在することを確かめる。
/// </summary>
public interface IUserDirectory
{
    /// <summary>
    /// ユーザー名が一致するユーザーを探し、保存されている表記のユーザー名を返す。大文字と小文字は区別しない。
    /// いなければ null。問い合わせに失敗したときは例外にし、「いない」とは区別する。
    /// </summary>
    Task<string?> FindUserNameAsync(string userName, CancellationToken cancellationToken);
}
