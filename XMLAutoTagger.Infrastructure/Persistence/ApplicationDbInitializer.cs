using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Domain.Entities;

namespace XMLAutoTagger.Infrastructure.Persistence
{
    public class ApplicationDbInitializer : IApplicationDbInitializer
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ApplicationDbInitializer> _logger;

        public ApplicationDbInitializer(
            ApplicationDbContext context,
            ILogger<ApplicationDbInitializer> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task InitializeAsync()
        {
            try
            {
                _logger.LogInformation("Ensuring database tables and schema are initialized...");
                await _context.Database.EnsureCreatedAsync();

                // Ensure communication_events table exists with 200 char constraints
                await EnsureCommunicationEventsTableAsync();

                // Ensure Legislation V2 tables, indexes, and lookup seeds exist
                await EnsureLegislationSchemaV2Async();

                // Ensure all Main, Legal, and OCR menu screens are registered with default role permissions
                await EnsureModuleScreensSeededAsync();

                _logger.LogInformation("Database initialization completed successfully.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred during database initialization.");
                throw;
            }
        }

        private async Task EnsureCommunicationEventsTableAsync()
        {
            const string sql = @"
                CREATE TABLE IF NOT EXISTS user_mgmt.communication_events (
                    event_id INTEGER PRIMARY KEY,
                    event_code VARCHAR(200) NOT NULL UNIQUE,
                    event_name VARCHAR(200) NOT NULL,
                    description TEXT,
                    channel VARCHAR(50) NOT NULL DEFAULT 'Email',
                    email_subject VARCHAR(500) NOT NULL,
                    email_body TEXT NOT NULL,
                    sms_body TEXT,
                    whatsapp_body TEXT,
                    is_active BOOLEAN NOT NULL DEFAULT TRUE,
                    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                    created_by UUID,
                    updated_by UUID
                );
            ";
            await _context.Database.ExecuteSqlRawAsync(sql);
        }

        private async Task EnsureLegislationSchemaV2Async()
        {
            var baseDir = AppContext.BaseDirectory;
            var sqlPath = Path.Combine(baseDir, "Persistence", "Sql", "Legislation_Tables_V2.sql");
            if (!File.Exists(sqlPath))
            {
                // Fallback for design-time / dev runs
                var devPath = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "XMLAutoTagger.Infrastructure", "Persistence", "Sql", "Legislation_Tables_V2.sql"));
                if (File.Exists(devPath)) sqlPath = devPath;
            }

            if (!File.Exists(sqlPath))
            {
                _logger.LogWarning("Legislation_Tables_V2.sql not found at {SqlPath}; skipping schema sync.", sqlPath);
                return;
            }

            var sql = await File.ReadAllTextAsync(sqlPath);
            await _context.Database.ExecuteSqlRawAsync(sql);
            _logger.LogInformation("Legislation V2 schema and lookup seeds verified.");
        }

        private async Task EnsureModuleScreensSeededAsync()
        {
            var desiredScreens = new[]
            {
                new { Code = "dashboard", Name = "Dashboard", Group = "Main", Icon = "ti-layout-dashboard", Route = "/Dashboard", Sort = 2 },
                new { Code = "article_extractor", Name = "Article & OCR Extractor", Group = "Main", Icon = "ti-file-text", Route = "/ArticleExtractor", Sort = 5 },
                new { Code = "legal_dashboard", Name = "Legal Dashboard", Group = "Legal", Icon = "ti-chart-bar", Route = "/Legal/Dashboard", Sort = 51 },
                new { Code = "legal_search", Name = "Case Search", Group = "Legal", Icon = "ti-search", Route = "/Legal/Search", Sort = 52 },
                new { Code = "legal_judges", Name = "Browse by Judge", Group = "Legal", Icon = "ti-gavel", Route = "/Legal/Judges", Sort = 53 },
                new { Code = "legal_calendar", Name = "My Calendar", Group = "Legal", Icon = "ti-calendar", Route = "/Legal/Calendar", Sort = 54 },
                new { Code = "legal_converter", Name = "Legal PDF Converter", Group = "Legal", Icon = "ti-scale", Route = "/Legal/Converter", Sort = 55 },
                new { Code = "legislation", Name = "Legislation", Group = "Legal", Icon = "ti-book-2", Route = "/Legislation", Sort = 56 },
                new { Code = "pdf_tagging", Name = "Gazette & Act Tagger", Group = "Legal", Icon = "ti-file-code", Route = "/PdfTagging", Sort = 57 },
                new { Code = "legislation_records", Name = "Principal Act Records", Group = "Legal", Icon = "ti-database", Route = "/Legislation/Records", Sort = 58 },
                new { Code = "ocr_scanned", Name = "Scanned PDF", Group = "OCR", Icon = "ti-scan", Route = "/Ocr/Scanned", Sort = 59 },
            };

            var existingCodes = await _context.Screens
                .AsNoTracking()
                .Select(s => s.ScreenCode)
                .ToListAsync();
            var existingSet = new HashSet<string>(existingCodes, StringComparer.OrdinalIgnoreCase);

            var now = DateTime.UtcNow;
            var addedScreens = new List<Screen>();

            foreach (var item in desiredScreens)
            {
                if (existingSet.Contains(item.Code)) continue;

                var screen = new Screen
                {
                    ScreenId = Guid.NewGuid(),
                    ScreenCode = item.Code,
                    ScreenName = item.Name,
                    ScreenGroup = item.Group,
                    IconName = item.Icon,
                    RoutePath = item.Route,
                    SortOrder = (short)item.Sort,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _context.Screens.Add(screen);
                addedScreens.Add(screen);
            }

            if (addedScreens.Count == 0) return;

            var roles = await _context.Roles.AsNoTracking().ToListAsync();
            foreach (var screen in addedScreens)
            {
                foreach (var role in roles)
                {
                    string perm = role.RoleCode switch
                    {
                        "admin" => "admin",
                        "senior_editor" => "edit",
                        "editor" => "edit",
                        _ => "view"
                    };

                    _context.RoleScreenPermissions.Add(new RoleScreenPermission
                    {
                        RspId = Guid.NewGuid(),
                        RoleId = role.RoleId,
                        ScreenId = screen.ScreenId,
                        PermLevel = perm,
                        CreatedAt = now,
                        UpdatedAt = now
                    });
                }
            }

            await _context.SaveChangesAsync();
            _logger.LogInformation("Seeded {Count} module screens and default role permissions.", addedScreens.Count);
        }
    }
}
