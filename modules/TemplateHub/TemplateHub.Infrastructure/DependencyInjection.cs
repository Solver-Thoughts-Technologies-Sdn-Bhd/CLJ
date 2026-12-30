using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TemplateHub.Application;

namespace TemplateHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddTemplateHubInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connStr = configuration["Features:TemplateHub:ConnectionString"];
        if (string.IsNullOrWhiteSpace(connStr))
            connStr = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connStr))
            throw new InvalidOperationException("TemplateHub requires ConnectionStrings:DefaultConnection or Features:TemplateHub:ConnectionString.");

        var dataSource = NpgsqlDataSource.Create(connStr);
        services.AddKeyedSingleton("templatehub", dataSource);
        services.AddScoped<ITemplateData>(_ => new PgTemplateData(dataSource));
        services.AddSingleton<ITemplateStarterFactory, TemplateSeedFactory>();
        services.AddScoped<ITemplateService, TemplateService>();
        return services;
    }
}
