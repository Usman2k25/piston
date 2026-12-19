using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.OpenApi;
using Microsoft.AspNetCore.SignalR;
using Piston.Api.Auth;
using Piston.Api.Http;
using Piston.Api.Hubs;
using Piston.Api.Workers;
using Piston.Application.Common;
using Piston.Contracts.Notifications;
using Piston.Api.Middleware;
using Piston.Application;
using Piston.Infrastructure;
using Piston.Infrastructure.Persistence;

// ---- Local convenience: pick up the git-ignored .env file (same Jwt__Key=... format Docker uses) ----
// Looks in the working folder and its parents, and only fills variables that are not already set,
// so real environment variables and user-secrets setups keep working unchanged.
LoadDotEnv(Directory.GetCurrentDirectory());
LoadDotEnv(AppContext.BaseDirectory);

static void LoadDotEnv(string startFolder)
{
    for (var dir = new DirectoryInfo(startFolder); dir is not null; dir = dir.Parent)
    {
        var envFile = Path.Combine(dir.FullName, ".env");
        if (!File.Exists(envFile)) continue;
        foreach (var line in File.ReadAllLines(envFile))
        {
            var text = line.Trim();
            if (text.Length == 0 || text[0] == '#') continue;
            var eq = text.IndexOf('=');
            if (eq <= 0) continue;
            var key = text[..eq].Trim();
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                Environment.SetEnvironmentVariable(key, text[(eq + 1)..].Trim().Trim('"'));
        }
        return;
    }
}

var builder = WebApplication.CreateBuilder(args);

// On Render the public address arrives as RENDER_EXTERNAL_URL; use it for QR-code links unless App:PublicWebUrl is set.
if (string.IsNullOrWhiteSpace(builder.Configuration["App:PublicWebUrl"])
    && Environment.GetEnvironmentVariable("RENDER_EXTERNAL_URL") is { Length: > 0 } renderUrl)
{
    builder.Configuration["App:PublicWebUrl"] = renderUrl;
}

// ---- Composition root: every layer registers its own services ----
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddPistonAuthentication(builder.Configuration);
builder.Services.AddPistonRateLimits(builder.Configuration); // protects the AI free tier (Http/RateLimits.cs)

// ---- Real time (SignalR) and the background job worker ----
builder.Services.AddSignalR()
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter())); // enums as names, like the REST API
builder.Services.AddSingleton<IUserIdProvider, SubjectUserIdProvider>();
builder.Services.AddSingleton<INotificationPublisher, SignalRNotificationPublisher>();
builder.Services.AddHostedService<JobWorker>();

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = "Piston API", Version = "v1" });
    var xml = Path.Combine(AppContext.BaseDirectory, "Piston.Api.xml");
    if (File.Exists(xml))
    {
        options.IncludeXmlComments(xml);
    }

    // "Authorize" button in Swagger UI: paste the access token from /api/auth/login.
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Access token from POST /api/auth/login",
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
    });
});

// Exceptions -> RFC 7807 ProblemDetails. Broken business rules -> 409, storage down -> 503, anything else -> 500.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddExceptionHandler<FileStorageExceptionHandler>();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// /health = the process is up; /health/ready = the database answers too.
builder.Services.AddHealthChecks().AddDbContextCheck<PistonDbContext>("database", tags: ["ready"]);

// During development the Web PWA runs on its own port and calls the API cross-origin.
const string DevClientsPolicy = "DevClients";
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddPolicy(DevClientsPolicy, policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();

// Seed roles/admin/reference data (and optionally migrate) when a database is configured.
if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("Default"))
    && builder.Configuration.GetValue("Database:InitialiseOnStartup", true))
{
    await app.Services.InitialiseDatabaseAsync(builder.Configuration.GetValue("Database:ApplyMigrationsOnStartup", false));
}

app.UseExceptionHandler();
app.UseStatusCodePages();

// Swagger stays on in every environment: it is part of the project demo.
app.UseSwagger();
app.UseSwaggerUI(options => options.DocumentTitle = "Piston API");

// Serve the published Blazor PWA (copied into wwwroot by the Dockerfile) when it exists.
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".dat"] = "application/octet-stream";
contentTypes.Mappings[".blat"] = "application/octet-stream";
contentTypes.Mappings[".webcil"] = "application/octet-stream";
contentTypes.Mappings[".webmanifest"] = "application/manifest+json";
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });

app.UseCors(DevClientsPolicy);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
app.MapControllers();
app.MapHub<NotificationsHub>("/" + NotificationEvents.HubPath);

// Unknown /api/* routes must be a JSON 404, never the PWA's index.html.
app.Map("/api/{**path}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not Found"));

// Any other unknown path is a client-side route of the PWA (for example /vehicles/123).
var webRoot = app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");
if (File.Exists(Path.Combine(webRoot, "index.html")))
{
    app.MapFallbackToFile("index.html");
}

app.Run();

/// <summary>Exposed so integration tests can start the API with WebApplicationFactory.</summary>
public partial class Program;
