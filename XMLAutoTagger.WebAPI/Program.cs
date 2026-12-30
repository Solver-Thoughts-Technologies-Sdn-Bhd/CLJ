using CemsHub.Web;
using EjtAdmin.Web;
using TemplateHub.Web;
using XMLAutoTagger.Application;
using XMLAutoTagger.Infrastructure;
using XMLAutoTagger.Infrastructure.Persistence;

// Enable flexible DateTime handling for PostgreSQL
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddEjtAdminModule(builder.Configuration);
builder.Services.AddCemsHubModule(builder.Configuration);
builder.Services.AddTemplateHubModule(builder.Configuration);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.CustomSchemaIds(type => type.FullName ?? type.Name);

    var securityScheme = new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = Microsoft.OpenApi.SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = Microsoft.OpenApi.ParameterLocation.Header,
        Description = "Enter your JWT token directly. Swagger will automatically attach 'Bearer '."
    };

    c.AddSecurityDefinition("Bearer", securityScheme);

    c.AddSecurityRequirement(_ => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer"),
            new List<string>()
        }
    });
});
builder.Services.AddRazorPages();
builder.Services.AddDataProtection();
builder.Services.AddHttpContextAccessor();
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.MultipartBodyLengthLimit = 300_000_000);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 300_000_000);

var apiBaseUrl = builder.Configuration["ApiSettings:BaseUrl"] ?? "http://localhost:5079/";
builder.Services.AddHttpClient<XMLAutoTagger.WebAPI.Services.ApiClients.IUserManagementApiClient, XMLAutoTagger.WebAPI.Services.ApiClients.UserManagementApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});

var app = builder.Build();

// Initialize database schema and seed data cleanly on startup
using (var scope = app.Services.CreateScope())
{
    var initializer = scope.ServiceProvider.GetRequiredService<XMLAutoTagger.Application.Common.Interfaces.IApplicationDbInitializer>();
    await initializer.InitializeAsync();

    // Warm embedded NTextCat language model before accepting requests
    _ = scope.ServiceProvider.GetService<XMLAutoTagger.Infrastructure.Services.LegalPdf.LanguageDetection.ILanguageDetectionService>();

    // Warm Gazette TextRepairService lexicon
    _ = scope.ServiceProvider.GetService<XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services.ITextRepairService>();
}

// Configure the HTTP request pipeline.
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "LegalXML API v1");
    c.RoutePrefix = "swagger";
});

app.UseStaticFiles();

// Serve extracted article chart images from Output/cases
var outputDir = builder.Configuration["OcrSettings:OutputDirectory"] 
    ?? Path.Combine(builder.Environment.ContentRootPath, "Output");
var casesDir = Path.Combine(outputDir, "cases");
var casesXmlDir = Path.Combine(outputDir, "casesxml");

if (!Directory.Exists(casesDir)) Directory.CreateDirectory(casesDir);
if (!Directory.Exists(casesXmlDir)) Directory.CreateDirectory(casesXmlDir);

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(casesDir),
    RequestPath = "/cases"
});

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapRazorPages();
app.MapEjtAdminModule();
await app.MapCemsHubModuleAsync();
await app.MapTemplateHubModuleAsync();

app.MapGet("/", (HttpContext context) =>
{
    var hasToken = !string.IsNullOrEmpty(context.Request.Cookies["jwt_token"]);
    return Results.Redirect(hasToken ? "/ArticleExtractor" : "/login");
});

app.MapGet("/logout", (HttpContext context) =>
{
    context.Response.Cookies.Delete("jwt_token");
    context.Response.Cookies.Delete("user_name");
    context.Response.Cookies.Delete("user_role");
    context.Response.Cookies.Delete("user_initials");
    return Results.Redirect("/login");
});

app.Run();
