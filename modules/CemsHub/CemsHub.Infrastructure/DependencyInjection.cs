using CemsHub.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CemsHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCemsHubInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connStr = configuration["Features:CemsHub:ConnectionString"];
        if (string.IsNullOrWhiteSpace(connStr))
            connStr = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connStr))
            throw new InvalidOperationException("CemsHub requires ConnectionStrings:DefaultConnection or Features:CemsHub:ConnectionString.");

        var dataSource = NpgsqlDataSource.Create(connStr);
        services.AddKeyedSingleton("cems", dataSource);
        services.AddScoped<ICemsData>(sp => new PgCemsData(dataSource));
        services.AddScoped<ISubscriberService, SubscriberService>();

        var root = configuration["Features:CemsHub:Storage:Root"] ?? Path.Combine(AppContext.BaseDirectory, "App_Data", "cems");
        var key = configuration["Features:CemsHub:Storage:Key"];
        services.AddSingleton(new FileVault(root, key));

        return services;
    }
}
