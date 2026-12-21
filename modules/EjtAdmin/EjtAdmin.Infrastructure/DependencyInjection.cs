using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Application.Features.EjtIssues.Queries;
using EjtAdmin.Infrastructure.Extraction;
using EjtAdmin.Infrastructure.Security;
using EjtAdmin.Infrastructure.Storage;
using Npgsql;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EjtAdmin.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddEjtAdminInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(GetEjtDashboardSummaryQuery).Assembly));
        services.AddScoped<IEjtTemplateService, PgEjtTemplates>();
        services.AddSingleton<IEjtHtmlSanitizer, AllowListHtmlSanitizer>();
        services.AddSingleton<IEjtPdfLineReader, PdfPigLineReader>();
        services.AddSingleton<IEjtPdfExtractionService, PdfExtractionService>();

        services.AddSingleton(_ => NpgsqlDataSource.Create(configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Missing DefaultConnection for e-JT.")));
        services.AddScoped<EjtOperation>();
        services.AddScoped<PgEjtIssueStore>();
        services.AddScoped<IEjtIssueStore>(sp => sp.GetRequiredService<PgEjtIssueStore>());
        services.AddScoped<IEjtWorkflowAdapter>(sp => sp.GetRequiredService<PgEjtIssueStore>());

        return services;
    }
}
