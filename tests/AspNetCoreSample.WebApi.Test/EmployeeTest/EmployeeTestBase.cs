using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.Employees;
using AspNetCoreSample.WebApi.Test.WorkScheduleTest;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Test.EmployeeTest;

/// <summary>
/// 従業員テストの共通部品。各操作(Handler / Query)を実際の DB に対して実行する。
/// ユーザーの問い合わせ先は差し替える(Keycloak との接続は EmployeeHttpTest で確かめる)。
/// </summary>
public abstract class EmployeeTestBase : WorkScheduleTestBase
{
    protected EmployeeTestBase(DbFixture fixture)
        : base(fixture)
    {
    }

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected async Task<int> RegisterEmployeeAsync(string number, string name = "テスト太郎")
    {
        await using var db = NewContext();
        return await new RegisterEmployeeHandler(new RegisterEmployeeValidator(db), new EmployeeSaver(db), TimeProvider.System)
            .HandleAsync(new RegisterEmployeeCommand(number, name, User), Ct);
    }

    protected async Task ChangeEmployeeAsync(
        int id, int rowVersion, string number, string name = "テスト太郎", DateOnly? retirementDate = null)
    {
        await using var db = NewContext();
        await new ChangeEmployeeHandler(
                new ChangeEmployeeValidator(db), new EmployeeLoader(db), new EmployeeSaver(db), TimeProvider.System)
            .HandleAsync(new ChangeEmployeeCommand(id, rowVersion, number, name, retirementDate, Operator), Ct);
    }

    /// <summary>ユーザーを結び付ける。existingUser に渡した名前のユーザーだけが存在することにする。</summary>
    protected async Task LinkUserAsync(int id, int rowVersion, string input, string? existingUser)
    {
        await using var db = NewContext();
        await new LinkEmployeeUserHandler(
                new StubUserDirectory(existingUser), new LinkEmployeeUserValidator(db), new EmployeeLoader(db), new EmployeeSaver(db), TimeProvider.System)
            .HandleAsync(new LinkEmployeeUserCommand(id, rowVersion, input, Operator), Ct);
    }

    protected async Task UnlinkUserAsync(int id, int rowVersion)
    {
        await using var db = NewContext();
        await new UnlinkEmployeeUserHandler(
                new UnlinkEmployeeUserValidator(db), new EmployeeLoader(db), new EmployeeSaver(db), TimeProvider.System)
            .HandleAsync(new UnlinkEmployeeUserCommand(id, rowVersion, Operator), Ct);
    }

    protected async Task<Employee> LoadEmployeeAsync(int id)
    {
        await using var db = NewContext();
        return await db.Employees.AsNoTracking().SingleAsync(e => e.Id == id, Ct);
    }

    private sealed class StubUserDirectory(string? existingUser) : IUserDirectory
    {
        public Task<string?> FindUserNameAsync(string userName, CancellationToken cancellationToken) =>
            Task.FromResult(string.Equals(userName, existingUser, StringComparison.OrdinalIgnoreCase) ? existingUser : null);
    }
}
