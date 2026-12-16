using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XMLAutoTagger.Application.Common.Interfaces;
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

namespace XMLAutoTagger.Tests.Fixtures
{
    public sealed class ParserTestFixture : IDisposable
    {
        private readonly ServiceProvider _provider;

        public string RepoRoot { get; }
        public IPdfTaggingService PdfTagging => _provider.GetRequiredService<IPdfTaggingService>();
        public ILegalPdfConversionService LegalPdf => _provider.GetRequiredService<ILegalPdfConversionService>();
        public IArticleExtractionService ArticleExtractor => _provider.GetRequiredService<IArticleExtractionService>();
        public IScannedPdfService ScannedPdf => _provider.GetRequiredService<IScannedPdfService>();
        public DocumentParserFactory ParserFactory => _provider.GetRequiredService<DocumentParserFactory>();

        public ParserTestFixture()
        {
            RepoRoot = FindRepoRoot();

            var webApiDataDir = Path.Combine(RepoRoot, "XMLAutoTagger.WebAPI", "Data");
            var lexiconDir = Path.Combine(webApiDataDir, "lexicon");
            var principalActsPath = Path.Combine(webApiDataDir, "principal-acts.json");
            var tempOutDir = Path.Combine(Path.GetTempPath(), "XMLAutoTagger.Tests.Output");
            Directory.CreateDirectory(tempOutDir);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["OcrSettings:OutputDirectory"] = tempOutDir
                })
                .Build();

            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(config);
            services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
            services.AddOptions();

            // OCR & Article Extraction
            services.AddSingleton<NativeOcrService>();
            services.AddScoped<IArticleExtractionService, ArticleExtractionService>();

            // Legal PDF Converter (Case Law)
            services.AddSingleton<ILanguageDetectionService>(_ => new NTextCatLanguageDetectionService());
            services.AddSingleton<ICaseParser, CLJUParser>();
            services.AddSingleton<ICaseParser, ILRUParser>();
            services.AddSingleton<ICaseParser, SMCUParser>();
            services.AddSingleton<CaseParserRegistry>();
            services.AddSingleton<PageAwareTableExtractionService>();
            services.AddSingleton<MetadataExtractor>();
            services.AddSingleton<XmlExporter>();
            services.AddScoped<PdfConversionService>();
            services.AddScoped<ILegalPdfConversionService, LegalPdfConversionService>();

            // Legislation
            services.Configure<ConversionOptions>(_ => { });
            services.AddSingleton<IWordLexicon, HunspellWordLexicon>();
            services.AddSingleton<ILegislationConversionService, LegislationConversionService>();

            // Gazette & Act Tagger
            services.AddTextRepair(o =>
            {
                o.LexiconFolder = lexiconDir;
                o.ExtraWords = new[] { "arputham", "zainuddin" };
            });

            services.AddSingleton(_ => new PrincipalActRegistry(principalActsPath));

            foreach (var parserType in typeof(IDocumentParser).Assembly.GetTypes()
                         .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IDocumentParser).IsAssignableFrom(t)))
            {
                services.AddSingleton(typeof(IDocumentParser), parserType);
            }
            services.AddSingleton<DocumentParserFactory>();

            services.AddSingleton(_ =>
            {
                var lex = new Lexicon();
                var enPath = Path.Combine(lexiconDir, "english.tsv");
                var msPath = Path.Combine(lexiconDir, "malay.tsv");
                if (File.Exists(enPath)) lex.Load(enPath);
                if (File.Exists(msPath)) lex.Load(msPath);
                lex.AddGazetteTerms();
                return lex;
            });

            services.AddSingleton(sp =>
            {
                var lex = sp.GetRequiredService<Lexicon>();
                return new SpacingRepairer(lex, _ => { });
            });

            services.AddScoped<IPdfTaggingService, PdfTaggingService>();
            services.AddScoped<IScannedPdfService, ScannedPdfService>();

            _provider = services.BuildServiceProvider();
        }

        public string ResolveRepoPath(params string[] relativeParts)
        {
            var all = new[] { RepoRoot }.Concat(relativeParts).ToArray();
            return Path.Combine(all);
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "XMLAutoTagger.slnx")))
                    return dir.FullName;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate XMLAutoTagger.slnx from AppContext.BaseDirectory.");
        }

        public void Dispose() => _provider.Dispose();
    }

    [CollectionDefinition(Name)]
    public sealed class ParserTestCollection : ICollectionFixture<ParserTestFixture>
    {
        public const string Name = "ParserTests";
    }
}
