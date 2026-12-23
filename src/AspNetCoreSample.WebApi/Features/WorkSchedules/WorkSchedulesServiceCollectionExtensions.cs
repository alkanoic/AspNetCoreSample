namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

public static class WorkSchedulesServiceCollectionExtensions
{
    /// <summary>
    /// AGG-WRK-001 勤務予定の Handler / Query / Loader / Saver を登録する。
    /// Validator は Program.cs の AddValidatorsFromAssemblyContaining で登録済み。
    /// </summary>
    public static IServiceCollection AddWorkSchedules(this IServiceCollection services)
    {
        services.AddScoped<WorkScheduleLoader>();
        services.AddScoped<WorkScheduleSaver>();
        services.AddScoped<WorkScheduleLock>();
        services.AddScoped<RegisterWorkScheduleHandler>();
        services.AddScoped<ChangeWorkScheduleHandler>();
        services.AddScoped<ConfirmWorkScheduleHandler>();
        services.AddScoped<UnconfirmWorkScheduleHandler>();
        services.AddScoped<GetWorkScheduleQuery>();
        services.AddScoped<ListWorkSchedulesQuery>();
        return services;
    }
}
