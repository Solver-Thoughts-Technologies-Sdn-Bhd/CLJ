using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TemplateHub.Application;
using TemplateHub.Infrastructure;

namespace TemplateHub.Web;

public class TemplateHubCurrentUser(IHttpContextAccessor http) : ITemplateCurrentUser
{
    public string Name =>
        http.HttpContext?.Request.Cookies["user_name"]
        ?? http.HttpContext?.User.Identity?.Name
        ?? "System";
}

/// <summary>
/// Single plug-and-play entry point for the TemplateHub module.
/// Toggle via appsettings.json -> "Features:TemplateHub:Enabled": true|false
/// </summary>
public static class TemplateHubModuleExtensions
{
    public static bool IsTemplateHubEnabled(this IConfiguration configuration) =>
        configuration.GetValue("Features:TemplateHub:Enabled", true);

    public static IServiceCollection AddTemplateHubModule(this IServiceCollection services, IConfiguration configuration)
    {
        if (!configuration.IsTemplateHubEnabled())
            return services;

        services.AddScoped<ITemplateCurrentUser, TemplateHubCurrentUser>();
        services.AddTemplateHubInfrastructure(configuration);
        return services;
    }

    public static async Task<WebApplication> MapTemplateHubModuleAsync(this WebApplication app)
    {
        if (!app.Configuration.IsTemplateHubEnabled())
            return app;

        try
        {
            using var scope = app.Services.CreateScope();
            var data = scope.ServiceProvider.GetRequiredService<ITemplateData>();
            await data.SeedIfEmptyAsync(
                TemplateSeedData.Templates(),
                TemplateSeedData.SavedViews(),
                TemplateSeedData.Scenarios());
        }
        catch (Exception ex)
        {
            app.Logger.LogWarning(ex, "TemplateHub seed skipped (verify templatehub.* schema is installed).");
        }
        return app;
    }
}
