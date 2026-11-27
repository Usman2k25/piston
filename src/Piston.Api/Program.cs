using Microsoft.AspNetCore.StaticFiles;
using Piston.Api.Middleware;
using Piston.Application;
using Piston.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// ---- Composition root: every layer registers its own services ----
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = "Piston API", Version = "v1" });
    var xml = Path.Combine(AppContext.BaseDirectory, "Piston.Api.xml");
    if (File.Exists(xml))
    {
        options.IncludeXmlComments(xml);
    }
});

// Unhandled exceptions -> RFC 7807 ProblemDetails (one place, see GlobalExceptionHandler).
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddHealthChecks(); // Database check is added in Phase 2.

// During development the Web PWA runs on its own port and calls the API cross-origin.
const string DevClientsPolicy = "DevClients";
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddPolicy(DevClientsPolicy, policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();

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
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapControllers();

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
