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

                // Ensure dynamic menu columns exist on user_mgmt.screens before querying Screens
                await EnsureDynamicMenuColumnsAsync();

                // Ensure Legislation V2 tables, indexes, and lookup seeds exist
                await EnsureLegislationSchemaV2Async();

                // Ensure Subsidiary (PU(A)/PU(B)) tables and indexes exist
                await EnsureSubsidiarySchemaV1Async();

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

        private async Task EnsureDynamicMenuColumnsAsync()
        {
            const string sql = @"
                ALTER TABLE user_mgmt.screens ADD COLUMN IF NOT EXISTS parent_screen_id UUID NULL;
                ALTER TABLE user_mgmt.screens ADD COLUMN IF NOT EXISTS group_order SMALLINT NOT NULL DEFAULT 100;
                CREATE TABLE IF NOT EXISTS user_mgmt.menu_groups (
                    menu_group_id UUID PRIMARY KEY,
                    group_code VARCHAR(80) NOT NULL UNIQUE,
                    group_name VARCHAR(120) NOT NULL,
                    group_order SMALLINT NOT NULL DEFAULT 100,
                    is_active BOOLEAN NOT NULL DEFAULT TRUE,
                    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                    created_by UUID,
                    updated_by UUID
                );
            ";
            await _context.Database.ExecuteSqlRawAsync(sql);

            var existingGroups = await _context.MenuGroups.AsNoTracking()
                .Select(g => g.GroupCode)
                .ToListAsync();
            var grpSet = new HashSet<string>(existingGroups, StringComparer.OrdinalIgnoreCase);

            var defaultGroups = new[]
            {
                new { Code = "main", Name = "Main", Order = (short)10 },
                new { Code = "legal", Name = "Legal", Order = (short)20 },
                new { Code = "legislation", Name = "Legislation", Order = (short)30 },
                new { Code = "ocr", Name = "OCR", Order = (short)40 },
                new { Code = "lookup", Name = "Lookup", Order = (short)45 },
                new { Code = "caselaw_lookup", Name = "Case Law Lookup", Order = (short)47 },
                new { Code = "ejt_admin", Name = "e-JT Admin", Order = (short)35 },
                new { Code = "cems_hub", Name = "CEMS Hub", Order = (short)38 },
                new { Code = "admin", Name = "Admin", Order = (short)50 },
            };

            var now = DateTime.UtcNow;
            bool added = false;
            foreach (var g in defaultGroups)
            {
                if (grpSet.Contains(g.Code)) continue;
                _context.MenuGroups.Add(new MenuGroup
                {
                    MenuGroupId = Guid.NewGuid(),
                    GroupCode = g.Code,
                    GroupName = g.Name,
                    GroupOrder = g.Order,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                });
                added = true;
            }
            if (added) await _context.SaveChangesAsync();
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

        private async Task EnsureSubsidiarySchemaV1Async()
        {
            var baseDir = AppContext.BaseDirectory;
            var sqlPath = Path.Combine(baseDir, "Persistence", "Sql", "Subsidiary_PUA_PUB_Tables_V1.sql");
            if (!File.Exists(sqlPath))
            {
                var devPath = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "XMLAutoTagger.Infrastructure", "Persistence", "Sql", "Subsidiary_PUA_PUB_Tables_V1.sql"));
                if (File.Exists(devPath)) sqlPath = devPath;
            }

            if (!File.Exists(sqlPath))
            {
                _logger.LogWarning("Subsidiary_PUA_PUB_Tables_V1.sql not found at {SqlPath}; skipping schema sync.", sqlPath);
                return;
            }

            var sql = await File.ReadAllTextAsync(sqlPath);
            await _context.Database.ExecuteSqlRawAsync(sql);
            _logger.LogInformation("Subsidiary (PU(A)/PU(B)) V1 schema verified.");
        }

        private async Task EnsureModuleScreensSeededAsync()
        {
            var desiredScreens = new[]
            {
                // Main (10)
                new { Code = "intake_queue", Name = "Intake queue", Group = "Main", GroupOrder = (short)10, Icon = "ti-upload", Route = "#", Sort = (short)10, Parent = (string?)null },
                new { Code = "tag_review", Name = "Tag review", Group = "Main", GroupOrder = (short)10, Icon = "ti-tags", Route = "#", Sort = (short)20, Parent = (string?)null },
                new { Code = "qc_results", Name = "QC results", Group = "Main", GroupOrder = (short)10, Icon = "ti-shield-check", Route = "#", Sort = (short)30, Parent = (string?)null },
                new { Code = "publication", Name = "Publication", Group = "Main", GroupOrder = (short)10, Icon = "ti-world-upload", Route = "#", Sort = (short)40, Parent = (string?)null },

                // Legal (20)
                new { Code = "legal_dashboard", Name = "Legal Dashboard", Group = "Legal", GroupOrder = (short)20, Icon = "ti-chart-bar", Route = "/CaseLaw/Dashboard", Sort = (short)10, Parent = (string?)null },
                new { Code = "legal_search", Name = "Case Search", Group = "Legal", GroupOrder = (short)20, Icon = "ti-search", Route = "/CaseLaw/Records", Sort = (short)20, Parent = (string?)null },
                new { Code = "legal_judges", Name = "Browse by Judge", Group = "Legal", GroupOrder = (short)20, Icon = "ti-gavel", Route = "/CaseLaw/Judges", Sort = (short)30, Parent = (string?)null },
                new { Code = "legal_calendar", Name = "My Calendar", Group = "Legal", GroupOrder = (short)20, Icon = "ti-calendar", Route = "/CaseLaw/Calendar", Sort = (short)40, Parent = (string?)null },
                new { Code = "legal_converter", Name = "Legal PDF Converter", Group = "Legal", GroupOrder = (short)20, Icon = "ti-scale", Route = "/Legal/Converter", Sort = (short)50, Parent = (string?)null },
                new { Code = "caselaw_tagger", Name = "Case Law Tagger", Group = "Legal", GroupOrder = (short)20, Icon = "ti-file-code", Route = "/CaseLaw/Tagger", Sort = (short)55, Parent = (string?)null },
                new { Code = "caselaw_records", Name = "Case Law Records", Group = "Legal", GroupOrder = (short)20, Icon = "ti-files", Route = "/CaseLaw/Records", Sort = (short)60, Parent = (string?)null },

                // Legislation (30)
                new { Code = "dashboard", Name = "Dashboard", Group = "Legislation", GroupOrder = (short)30, Icon = "ti-layout-dashboard", Route = "/Dashboard", Sort = (short)10, Parent = (string?)null },
                new { Code = "legislation", Name = "Legislation", Group = "Legislation", GroupOrder = (short)30, Icon = "ti-book-2", Route = "/Legislation", Sort = (short)20, Parent = (string?)null },
                new { Code = "pdf_tagging", Name = "Gazette & Act Tagger", Group = "Legislation", GroupOrder = (short)30, Icon = "ti-file-code", Route = "/PdfTagging", Sort = (short)30, Parent = (string?)null },
                new { Code = "legislation_records", Name = "Principal Act Records", Group = "Legislation", GroupOrder = (short)30, Icon = "ti-database", Route = "/Legislation/Records", Sort = (short)40, Parent = (string?)null },
                new { Code = "subsidiary_records", Name = "Subsidiary (PU(A)/PU(B))", Group = "Legislation", GroupOrder = (short)30, Icon = "ti-files", Route = "/Subsidiary/Records", Sort = (short)45, Parent = (string?)null },

                // State Legislation (32)
                new { Code = "state_dashboard", Name = "State Dashboard", Group = "State Legislation", GroupOrder = (short)32, Icon = "ti-layout-dashboard", Route = "/StateLegislation/Dashboard", Sort = (short)5, Parent = (string?)null },

                // e-JT Admin (35) - Plug-and-play module
                new { Code = "ejt_dashboard", Name = "e-JT Dashboard", Group = "e-JT Admin", GroupOrder = (short)35, Icon = "ti-layout-dashboard", Route = "/Ejt/Dashboard", Sort = (short)10, Parent = (string?)null },
                new { Code = "ejt_issues", Name = "e-JT Issues", Group = "e-JT Admin", GroupOrder = (short)35, Icon = "ti-books", Route = "/Ejt/Issues", Sort = (short)20, Parent = (string?)null },
                new { Code = "ejt_approvals", Name = "e-JT Approvals", Group = "e-JT Admin", GroupOrder = (short)35, Icon = "ti-checks", Route = "/Ejt/Approvals", Sort = (short)30, Parent = (string?)null },
                new { Code = "ejt_email_blast", Name = "Email Blast", Group = "e-JT Admin", GroupOrder = (short)35, Icon = "ti-mail-fast", Route = "/Ejt/EmailBlast", Sort = (short)40, Parent = (string?)null },

                // CEMS Hub (38) - Plug-and-play module
                new { Code = "cems_dashboard", Name = "CEMS Dashboard", Group = "CEMS Hub", GroupOrder = (short)38, Icon = "ti-layout-dashboard", Route = "/Cems/Dashboard", Sort = (short)10, Parent = (string?)null },
                new { Code = "cems_subscribers", Name = "Subscribers", Group = "CEMS Hub", GroupOrder = (short)38, Icon = "ti-address-book", Route = "/Cems/Subscribers", Sort = (short)20, Parent = (string?)null },
                new { Code = "cems_cleaning", Name = "Cleaning & Rules", Group = "CEMS Hub", GroupOrder = (short)38, Icon = "ti-sparkles", Route = "/Cems/Cleaning", Sort = (short)30, Parent = (string?)null },
                new { Code = "cems_optout", Name = "Opt-Out Console", Group = "CEMS Hub", GroupOrder = (short)38, Icon = "ti-mail-off", Route = "/Cems/OptOut", Sort = (short)40, Parent = (string?)null },
                new { Code = "cems_import", Name = "One-Time Import", Group = "CEMS Hub", GroupOrder = (short)38, Icon = "ti-file-spreadsheet", Route = "/Cems/Import", Sort = (short)50, Parent = (string?)null },

                // Template Hub (39) - Plug-and-play module
                new { Code = "th_templates", Name = "Templates Library", Group = "Template Hub", GroupOrder = (short)39, Icon = "ti-layout-grid", Route = "/TemplateHub/Templates", Sort = (short)10, Parent = (string?)null },
                new { Code = "th_editor", Name = "Design Engine", Group = "Template Hub", GroupOrder = (short)39, Icon = "ti-palette", Route = "/TemplateHub/Editor", Sort = (short)20, Parent = (string?)null },

                // OCR (40)
                new { Code = "article_extractor", Name = "Article & OCR Extractor", Group = "OCR", GroupOrder = (short)40, Icon = "ti-file-text", Route = "/ArticleExtractor", Sort = (short)10, Parent = (string?)null },
                new { Code = "ocr_scanned", Name = "Scanned PDF", Group = "OCR", GroupOrder = (short)40, Icon = "ti-scan", Route = "/Ocr/Scanned", Sort = (short)20, Parent = (string?)null },

                // Lookup (45)
                new { Code = "lookup_management", Name = "All Lookup Tables", Group = "Lookup", GroupOrder = (short)45, Icon = "ti-list-details", Route = "/Admin/Lookups", Sort = (short)10, Parent = (string?)null },
                new { Code = "lkp_jurisdictions", Name = "Jurisdictions", Group = "Lookup", GroupOrder = (short)45, Icon = "ti-world", Route = "/Admin/Lookups?tab=jurisdictions", Sort = (short)20, Parent = (string?)null },
                new { Code = "lkp_categories", Name = "File Categories", Group = "Lookup", GroupOrder = (short)45, Icon = "ti-folder", Route = "/Admin/Lookups?tab=categories", Sort = (short)30, Parent = (string?)null },
                new { Code = "lkp_types", Name = "File Types", Group = "Lookup", GroupOrder = (short)45, Icon = "ti-tags", Route = "/Admin/Lookups?tab=types", Sort = (short)40, Parent = (string?)null },
                new { Code = "lkp_statuses", Name = "Extraction Statuses", Group = "Lookup", GroupOrder = (short)45, Icon = "ti-flag", Route = "/Admin/Lookups?tab=statuses", Sort = (short)50, Parent = (string?)null },
                new { Code = "lkp_subjects", Name = "Act Subjects", Group = "Lookup", GroupOrder = (short)45, Icon = "ti-bookmarks", Route = "/Admin/Lookups?tab=subjects", Sort = (short)60, Parent = (string?)null },

                // Case Law Lookup (47)
                new { Code = "cl_lkp_courts", Name = "Case Courts", Group = "Case Law Lookup", GroupOrder = (short)47, Icon = "ti-building-bank", Route = "/Admin/Lookups?tab=case-courts", Sort = (short)10, Parent = (string?)null },
                new { Code = "cl_lkp_judges", Name = "Case Judges", Group = "Case Law Lookup", GroupOrder = (short)47, Icon = "ti-gavel", Route = "/Admin/Lookups?tab=case-judges", Sort = (short)20, Parent = (string?)null },
                new { Code = "cl_lkp_languages", Name = "Case Languages", Group = "Case Law Lookup", GroupOrder = (short)47, Icon = "ti-language", Route = "/Admin/Lookups?tab=case-languages", Sort = (short)30, Parent = (string?)null },
                new { Code = "cl_lkp_party_roles", Name = "Party Roles", Group = "Case Law Lookup", GroupOrder = (short)47, Icon = "ti-users-group", Route = "/Admin/Lookups?tab=party-roles", Sort = (short)40, Parent = (string?)null },

                // Admin (50)
                new { Code = "tagging_rules", Name = "Tagging rules", Group = "Admin", GroupOrder = (short)50, Icon = "ti-adjustments", Route = "#", Sort = (short)10, Parent = (string?)null },
                new { Code = "audit_log", Name = "Audit log", Group = "Admin", GroupOrder = (short)50, Icon = "ti-history", Route = "/Audit", Sort = (short)20, Parent = (string?)null },
                new { Code = "user_management", Name = "User management", Group = "Admin", GroupOrder = (short)50, Icon = "ti-users", Route = "#", Sort = (short)30, Parent = (string?)null },
                new { Code = "menu_management", Name = "Menu management", Group = "Admin", GroupOrder = (short)50, Icon = "ti-menu-2", Route = "/Admin/MenuManagement", Sort = (short)40, Parent = (string?)null },
                new { Code = "settings", Name = "Settings", Group = "Admin", GroupOrder = (short)50, Icon = "ti-settings", Route = "/Settings", Sort = (short)50, Parent = (string?)null },
                new { Code = "email_settings", Name = "Communication", Group = "Admin", GroupOrder = (short)50, Icon = "ti-mail-fast", Route = "/Settings/Communication", Sort = (short)60, Parent = (string?)null },
                new { Code = "communication_events", Name = "Communication events", Group = "Admin", GroupOrder = (short)50, Icon = "ti-bell-ringing", Route = "/CommunicationEvents", Sort = (short)70, Parent = (string?)null },
            };

            var existingScreens = await _context.Screens.ToListAsync();
            var byCode = existingScreens.ToDictionary(s => s.ScreenCode, StringComparer.OrdinalIgnoreCase);

            var now = DateTime.UtcNow;
            var addedScreens = new List<Screen>();

            foreach (var item in desiredScreens)
            {
                if (byCode.TryGetValue(item.Code, out var existing))
                {
                    // Preserve user-customized ScreenGroup / GroupOrder / SortOrder from Menu Management
                    if (string.IsNullOrWhiteSpace(existing.ScreenGroup))
                        existing.ScreenGroup = item.Group;
                    if (existing.GroupOrder <= 0)
                        existing.GroupOrder = item.GroupOrder;
                    if (string.IsNullOrWhiteSpace(existing.RoutePath) || existing.RoutePath == "#")
                        existing.RoutePath = item.Route;
                    else if (existing.ScreenCode.Equals("legal_dashboard", StringComparison.OrdinalIgnoreCase) && existing.RoutePath.Equals("/Legal/Dashboard", StringComparison.OrdinalIgnoreCase))
                        existing.RoutePath = "/CaseLaw/Dashboard";
                    else if (existing.ScreenCode.Equals("legal_search", StringComparison.OrdinalIgnoreCase) && existing.RoutePath.Equals("/Legal/Search", StringComparison.OrdinalIgnoreCase))
                        existing.RoutePath = "/CaseLaw/Records";
                    else if (existing.ScreenCode.Equals("legal_judges", StringComparison.OrdinalIgnoreCase) && existing.RoutePath.Equals("/Legal/Judges", StringComparison.OrdinalIgnoreCase))
                        existing.RoutePath = "/CaseLaw/Judges";
                    else if (existing.ScreenCode.Equals("legal_calendar", StringComparison.OrdinalIgnoreCase) && existing.RoutePath.Equals("/Legal/Calendar", StringComparison.OrdinalIgnoreCase))
                        existing.RoutePath = "/CaseLaw/Calendar";
                    if (string.IsNullOrWhiteSpace(existing.IconName))
                        existing.IconName = item.Icon;
                    if (existing.SortOrder <= 0)
                        existing.SortOrder = item.Sort;
                    continue;
                }

                var screen = new Screen
                {
                    ScreenId = Guid.NewGuid(),
                    ScreenCode = item.Code,
                    ScreenName = item.Name,
                    ScreenGroup = item.Group,
                    GroupOrder = item.GroupOrder,
                    IconName = item.Icon,
                    RoutePath = item.Route,
                    SortOrder = item.Sort,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _context.Screens.Add(screen);
                byCode[item.Code] = screen;
                addedScreens.Add(screen);
            }

            // Seed User Management sub-items if not present yet
            if (byCode.TryGetValue("user_management", out var umParent))
            {
                var subItems = new[]
                {
                    new { Code = "um_departments", Name = "Departments", Icon = "ti-building", Route = "/Departments", Sort = (short)1 },
                    new { Code = "um_roles", Name = "Roles", Icon = "ti-shield", Route = "/Roles", Sort = (short)2 },
                    new { Code = "um_users", Name = "Users", Icon = "ti-user", Route = "/Users", Sort = (short)3 },
                    new { Code = "um_screen_access", Name = "Screen access", Icon = "ti-lock", Route = "/ScreenAccess", Sort = (short)4 },
                };
                foreach (var sub in subItems)
                {
                    if (byCode.ContainsKey(sub.Code)) continue;
                    var sc = new Screen
                    {
                        ScreenId = Guid.NewGuid(),
                        ScreenCode = sub.Code,
                        ScreenName = sub.Name,
                        ScreenGroup = "Admin",
                        GroupOrder = 50,
                        ParentScreenId = umParent.ScreenId,
                        IconName = sub.Icon,
                        RoutePath = sub.Route,
                        SortOrder = sub.Sort,
                        IsActive = true,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    _context.Screens.Add(sc);
                    addedScreens.Add(sc);
                }
            }

            if (addedScreens.Count == 0)
            {
                await _context.SaveChangesAsync();
                return;
            }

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
