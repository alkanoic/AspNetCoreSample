namespace AspNetCoreSample.WebApi.Features.Employees;

public static class EmployeesServiceCollectionExtensions
{
    /// <summary>
    /// AGG-EMP-001 従業員の Handler / Query / Loader / Saver を登録する。
    /// Validator は Program.cs の AddValidatorsFromAssemblyContaining で登録済み。
    /// <see cref="IUserDirectory"/> の実装は Program.cs で登録する。
    /// </summary>
    public static IServiceCollection AddEmployees(this IServiceCollection services)
    {
        services.AddScoped<EmployeeLoader>();
        services.AddScoped<EmployeeSaver>();
        services.AddScoped<RegisterEmployeeHandler>();
        services.AddScoped<ChangeEmployeeHandler>();
        services.AddScoped<LinkEmployeeUserHandler>();
        services.AddScoped<UnlinkEmployeeUserHandler>();
        services.AddScoped<GetEmployeeQuery>();
        services.AddScoped<ListEmployeesQuery>();
        return services;
    }
}
