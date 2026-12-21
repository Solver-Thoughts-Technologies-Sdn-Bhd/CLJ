using EjtAdmin.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EjtAdmin.Web;

/// <summary>
/// Single plug-and-play entry point for the e-JT Admin module.
/// Toggle via appsettings.json -> "Features:EjtAdmin:Enabled": true|false
/// </summary>
public static class EjtModuleExtensions
{
    public static bool IsEjtAdminEnabled(this IConfiguration configuration) =>
        configuration.GetValue("Features:EjtAdmin:Enabled", true);

    public static IServiceCollection AddEjtAdminModule(this IServiceCollection services, IConfiguration configuration)
    {
        if (!configuration.IsEjtAdminEnabled())
            return services;

        services.AddEjtAdminInfrastructure(configuration);
        services.AddHostedService<EjtMailWorker>();
        return services;
    }

    public static WebApplication MapEjtAdminModule(this WebApplication app)
    {
        // Reserved for future plug-in middleware/endpoints when needed.
        // Razor Pages and API Controllers from EjtAdmin.Web RCL are auto-discovered by MVC when enabled.
        return app;
    }
}
