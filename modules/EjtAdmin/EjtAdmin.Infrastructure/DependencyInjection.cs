using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Application.Features.EjtIssues.Queries;
using EjtAdmin.Infrastructure.Extraction;
using EjtAdmin.Infrastructure.Security;
using EjtAdmin.Infrastructure.Storage;
using EjtAdmin.Infrastructure.Workflow;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EjtAdmin.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddEjtAdminInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(GetEjtDashboardSummaryQuery).Assembly));
        services.AddSingleton<IEjtTemplateService, StaticTemplateService>();
        services.AddSingleton<IEjtHtmlSanitizer, AllowListHtmlSanitizer>();
        services.AddSingleton<IEjtPdfLineReader, PdfPigLineReader>();
        services.AddSingleton<IEjtPdfExtractionService, PdfExtractionService>();

        // Storage (InMemory now; PostgreSQL provider plugs in here later)
        services.AddSingleton<IEjtIssueStore, InMemoryEjtIssueStore>();

        // Workflow (Local adapter now; shared workflow engine plugs in here later)
        services.AddSingleton<IEjtWorkflowAdapter, LocalEjtWorkflowAdapter>();

        return services;
    }
}
