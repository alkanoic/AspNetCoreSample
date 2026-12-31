namespace AspNetCoreSample.WebApi.Features.WorkActuals;

public static class WorkActualsServiceCollectionExtensions
{
    /// <summary>
    /// AGG-WRK-002 勤務実績の Handler / Query / Loader / Saver を登録する。
    /// Validator は Program.cs の AddValidatorsFromAssemblyContaining で登録済み。
    /// </summary>
    public static IServiceCollection AddWorkActuals(this IServiceCollection services)
    {
        services.AddScoped<WorkActualLoader>();
        services.AddScoped<WorkActualSaver>();
        services.AddScoped<WorkActualDifferenceResolver>();
        services.AddScoped<RegisterWorkActualHandler>();
        services.AddScoped<ChangeWorkActualHandler>();
        services.AddScoped<ConfirmWorkActualHandler>();
        services.AddScoped<UnconfirmWorkActualHandler>();
        services.AddScoped<GetWorkActualQuery>();
        services.AddScoped<ListWorkActualsQuery>();
        return services;
    }
}
