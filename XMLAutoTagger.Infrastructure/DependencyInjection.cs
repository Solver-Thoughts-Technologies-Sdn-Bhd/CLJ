using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Domain.Interfaces;
using XMLAutoTagger.Infrastructure.Persistence;
using XMLAutoTagger.Infrastructure.Services;
using XMLAutoTagger.Infrastructure.Services.ArticleExtractor;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Infrastructure.Services.LegalPdf;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.LanguageDetection;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Parsing;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Tables;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;
using XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;
using XMLAutoTagger.Infrastructure.Services.Legislation.Services;
using XMLAutoTagger.Infrastructure.Services.Ocr;
using XMLAutoTagger.Infrastructure.Services.ScannedPdf;

namespace XMLAutoTagger.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {
            // Database / Persistence
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseNpgsql(
                    configuration.GetConnectionString("DefaultConnection"),
                    b => b.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName)
                ));

            services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());
            services.AddScoped<IApplicationDbInitializer, ApplicationDbInitializer>();

            // 1. HttpContext Accessor (Required for CurrentUserService)
            services.AddHttpContextAccessor();

            // 2. JWT Bearer Authentication
            var jwtKey = configuration["Jwt:Key"];
            if (!string.IsNullOrEmpty(jwtKey))
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
                    options.DefaultChallengeScheme = Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
                })
                .AddJwtBearer(options =>
                {
                    options.RequireHttpsMetadata = false;
                    options.SaveToken = true;
                    options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(jwtKey)),
                        ValidateIssuer = true,
                        ValidIssuer = configuration["Jwt:Issuer"],
                        ValidateAudience = true,
                        ValidAudience = configuration["Jwt:Audience"],
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.Zero
                    };
                    options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            if (context.Request.Cookies.TryGetValue("jwt_token", out var token) && !string.IsNullOrEmpty(token))
                            {
                                context.Token = token;
                            }
                            return Task.CompletedTask;
                        }
                    };
                });
            }

            // 3. External Services
            services.AddScoped<ICurrentUserService, CurrentUserService>();
            services.AddScoped<IPermissionService, PermissionService>();
            services.AddScoped<IJwtService, JwtService>();
            services.AddScoped<IAuditService, AuditService>();
            services.AddHttpClient();
            services.AddScoped<ICommunicationService, CommunicationService>();

            // 4. OCR & Article Extraction Engine
            services.AddSingleton<NativeOcrService>();
            services.AddScoped<IArticleExtractionService, ArticleExtractionService>();

            // 5. Legal PDF Converter (Bilingual Court & Table XML Engine)
            services.AddSingleton<ILanguageDetectionService>(_ => new NTextCatLanguageDetectionService(
                configuration.GetSection("LanguageDetection").Get<LanguageDetectionOptions>()));
            services.AddSingleton<ICaseParser, CLJUParser>();
            services.AddSingleton<ICaseParser, ILRUParser>();
            services.AddSingleton<ICaseParser, SMCUParser>();
            services.AddSingleton<CaseParserRegistry>();
            services.AddSingleton<PageAwareTableExtractionService>();
            services.AddSingleton<MetadataExtractor>();
            services.AddSingleton<XmlExporter>();
            services.AddScoped<PdfConversionService>();
            services.AddScoped<WorkerConversionHandler>();
            services.AddScoped<ILegalPdfConversionService, LegalPdfConversionService>();
            services.AddSingleton<ILegalWorkspaceService, LegalWorkspaceService>();

            // 6. Legislation / Large Case Files PDF to XML Engine
            services.Configure<ConversionOptions>(configuration.GetSection("Conversion"));
            services.AddSingleton<IWordLexicon, HunspellWordLexicon>();
            services.AddSingleton<ILegislationConversionService, LegislationConversionService>();
            services.AddSingleton<ConversionJobRunner>();

            // 7. Gazette & Act Tagger (PDF_Reading_Sample_V1)
            services.AddTextRepair(o =>
            {
                var baseLexDir = Path.Combine(AppContext.BaseDirectory, "Data", "lexicon");
                var cwdLexDir = Path.Combine(Directory.GetCurrentDirectory(), "Data", "lexicon");
                o.LexiconFolder = Directory.Exists(baseLexDir) ? baseLexDir : cwdLexDir;
                o.ExtraWords = new[] { "arputham", "zainuddin" };
            });

            services.AddSingleton(_ =>
            {
                var basePath = Path.Combine(AppContext.BaseDirectory, "Data", "principal-acts.json");
                var cwdPath = Path.Combine(Directory.GetCurrentDirectory(), "Data", "principal-acts.json");
                return new PrincipalActRegistry(File.Exists(basePath) ? basePath : cwdPath);
            });

            foreach (var parserType in typeof(IDocumentParser).Assembly.GetTypes()
                         .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IDocumentParser).IsAssignableFrom(t)))
            {
                services.AddSingleton(typeof(IDocumentParser), parserType);
            }
            services.AddSingleton<DocumentParserFactory>();

            services.AddSingleton(sp =>
            {
                var lexDir = Path.Combine(AppContext.BaseDirectory, "Data", "lexicon");
                if (!Directory.Exists(lexDir))
                {
                    lexDir = Path.Combine(Directory.GetCurrentDirectory(), "Data", "lexicon");
                }

                var lex = new Lexicon();
                var enPath = Path.Combine(lexDir, "english.tsv");
                var msPath = Path.Combine(lexDir, "malay.tsv");
                if (File.Exists(enPath)) lex.Load(enPath);
                if (File.Exists(msPath)) lex.Load(msPath);
                lex.AddGazetteTerms();

                lex.AddWords(500, "pengambilan", "alih", "kawalan", "perniagaan", "berlesen", "menurut",
                    "seksyen", "pemberitahuan", "dengan", "diberi", "bahawa", "negara", "telah", "mulai",
                    "tarikh", "mengambil", "dibawah", "bawah", "mempunyai", "pejabat", "berdaftar",
                    "tingkat", "menara", "jalan", "sultan", "termasuk", "semua", "cawangan", "seluruh",
                    "bertarikh", "pada", "bagi", "pihak", "atas", "nama", "gabenor", "timbalan",
                    "lembaga", "loteri", "perkhidmatan", "masyarakat", "kebajikan", "perintah",
                    "menjalankan", "kuasa", "diberi", "oleh", "menteri", "membuat", "berikut",
                    "dinamakan", "dibenarkan", "menganjurkan", "awam", "kelima", "tahun", "disember",
                    "cukai", "pendapatan", "perlantikan", "pesuruhjaya", "khas", "menetapkan",
                    "encik", "dilantik", "seorang", "agong", "sebagai", "hendaklah", "memegang",
                    "jawatan", "itu", "tempoh", "satu", "mulai", "dari", "kewangan",
                    "central", "bank", "malaysia", "section", "banking", "pursuant", "notice",
                    "hereby", "given", "assumed", "control", "business", "licensed", "registered",
                    "office", "including", "branches", "offices", "throughout", "dated", "behalf",
                    "governor", "deputy", "social", "welfare", "services", "lotteries", "board",
                    "fifth", "lottery", "order", "exercise", "powers", "conferred", "minister",
                    "makes", "following", "citation", "permitted", "promote", "public", "year",
                    "Banking", "Act");
                return lex;
            });

            services.AddSingleton(sp =>
            {
                var lex = sp.GetRequiredService<Lexicon>();
                var lexDir = Path.Combine(AppContext.BaseDirectory, "Data", "lexicon");
                Directory.CreateDirectory(lexDir);
                var logPath = Path.Combine(lexDir, "suspect-lines.log");
                return new SpacingRepairer(lex, line => File.AppendAllText(logPath, line + Environment.NewLine));
            });

            services.AddScoped<IPdfTaggingService, PdfTaggingService>();

            // 8. Scanned PDF Unified OCR Engine (Only Text, Tables PU(A)/PU(B), Forms, Images)
            services.AddScoped<IScannedPdfService, ScannedPdfService>();

            return services;
        }
    }
}
