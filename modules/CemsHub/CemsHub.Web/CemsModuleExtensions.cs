using CemsHub.Application;
using CemsHub.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CemsHub.Web;

public class CemsCurrentUser(IHttpContextAccessor http) : ICemsCurrentUser
{
    public string Name =>
        http.HttpContext?.Request.Cookies["user_name"]
        ?? http.HttpContext?.User.Identity?.Name
        ?? "System";
}

/// <summary>
/// Single plug-and-play entry point for the CEMS Hub module.
/// Toggle via appsettings.json -> "Features:CemsHub:Enabled": true|false
/// </summary>
public static class CemsModuleExtensions
{
    public static bool IsCemsHubEnabled(this IConfiguration configuration) =>
        configuration.GetValue("Features:CemsHub:Enabled", true);

    public static IServiceCollection AddCemsHubModule(this IServiceCollection services, IConfiguration configuration)
    {
        if (!configuration.IsCemsHubEnabled())
            return services;

        services.AddScoped<ICemsCurrentUser, CemsCurrentUser>();
        services.AddCemsHubInfrastructure(configuration);
        return services;
    }

    public static async Task<WebApplication> MapCemsHubModuleAsync(this WebApplication app)
    {
        if (!app.Configuration.IsCemsHubEnabled())
            return app;

        try
        {
            using var scope = app.Services.CreateScope();
            var data = scope.ServiceProvider.GetRequiredService<ICemsData>();
            await data.SeedIfEmptyAsync(Seeder.Create());
        }
        catch (Exception ex)
        {
            app.Logger.LogWarning(ex, "CemsHub seed skipped (verify cems.* schema is installed).");
        }
        return app;
    }
}
