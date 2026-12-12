using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Piston.Application.Ai;
using Piston.Application.Auth;
using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Application.Jobs;
using Piston.Application.Sync;
using Piston.Infrastructure.Jobs;
using Piston.Infrastructure.Caching;
using Piston.Infrastructure.Storage;
using Piston.Infrastructure.Identity;
using Piston.Infrastructure.Options;
using Piston.Infrastructure.Persistence;
using Piston.Infrastructure.Persistence.Repositories;
using Piston.Infrastructure.Services;

namespace Piston.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Wires every port (interface) declared in Application to its technical implementation.
    /// Called once from the API's Program.cs (the composition root). This is where Dependency
    /// Inversion pays off: handlers ask for IVehicleRepository and get the EF Core one here.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SupabaseOptions>(configuration.GetSection(SupabaseOptions.SectionName));
        services.Configure<GroqOptions>(configuration.GetSection(GroqOptions.SectionName));
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<SeedOptions>(configuration.GetSection(SeedOptions.SectionName));
        services.Configure<AppOptions>(configuration.GetSection(AppOptions.SectionName));

        // ---- Database (Supabase Postgres + pgvector) ----
        var connectionString = configuration.GetConnectionString("Default") ?? string.Empty;
        services.AddDbContext<PistonDbContext>(options => options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.UseVector();
            npgsql.MigrationsAssembly(typeof(PistonDbContext).Assembly.GetName().Name);
            npgsql.EnableRetryOnFailure(maxRetryCount: 3); // the pooler can drop a connection now and then
        }));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<PistonDbContext>());

        services.AddScoped<IVehicleRepository, VehicleRepository>();
        services.AddScoped<IRecordRepository, RecordRepository>();
        services.AddScoped<IRentalRepository, RentalRepository>();
        services.AddScoped<IPortalRepository, PortalRepository>();
        services.AddScoped<IPaymentGateway, MockPaymentGateway>();
        services.AddScoped<IPassportRepository, PassportRepository>();
        services.AddScoped<ReferenceDataRepository>();
        services.AddScoped<IReferenceDataRepository>(sp => sp.GetRequiredService<ReferenceDataRepository>());
        services.AddScoped<Application.Admin.IReferenceDataEditor>(sp => sp.GetRequiredService<ReferenceDataRepository>());
        services.AddScoped<Application.Admin.IUserDirectory, Identity.UserDirectory>();
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IMaintenanceRepository, MaintenanceRepository>();
        services.AddScoped<IJobRepository, JobRepository>();
        services.AddScoped<IProcessedOperationRepository, ProcessedOperationRepository>();

        // ---- Queue: job rows in Postgres + ids on an in-memory channel (read by the API's JobWorker) ----
        services.AddSingleton<ChannelJobQueue>();
        services.AddSingleton<IJobQueue>(sp => sp.GetRequiredService<ChannelJobQueue>());

        // ---- Files: Supabase Storage (private bucket, signed URLs) ----
        services.AddHttpClient<IFileStorage, SupabaseFileStorage>(client => client.Timeout = TimeSpan.FromSeconds(60));

        // ---- Cache: cost summaries for 2 minutes, cleared by every record write ----
        services.AddMemoryCache();
        services.AddScoped<ICostSummaryService, CachedCostSummaryService>();
        services.AddSingleton<ICostCacheInvalidator, MemoryCostCacheInvalidator>();

        // ---- PDFs (QuestPDF), QR codes (QRCoder) and public links ----
        services.AddSingleton<IPdfGenerator, Rendering.QuestPdfGenerator>();
        services.AddSingleton<IQrCodeGenerator, Rendering.QrCoderGenerator>();
        services.AddScoped<IAppLinks, Rendering.AppLinks>();

        // ---- AI (Phase 6): Semantic Kernel → Groq, local ONNX embeddings, pgvector search, text extraction ----
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.SectionName));
        services.AddSingleton<IAiChatService, Ai.GroqChatService>();
        services.AddSingleton<IEmbeddingService, Ai.OnnxEmbeddingService>();
        services.AddScoped<IVectorSearch, Ai.PgVectorSearch>();
        services.AddScoped<IKnowledgeRepository, KnowledgeRepository>();
        services.AddScoped<IAiConversationRepository, AiConversationRepository>();
        services.AddSingleton<IDocumentTextExtractor, Ai.PdfTextExtractor>();
        services.AddSingleton<IDocumentTextExtractor, Ai.PlainTextExtractor>();
        services.AddSingleton<IDocumentTextExtractor, Ai.PhotoTextExtractor>();

        // ---- Cross-cutting services ----
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IClock, SystemClock>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IAuditLog, AuditLog>();

        // ---- Accounts: Identity (users, roles, password hashing, lockout) + JWT ----
        services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<PistonDbContext>();

        services.AddSingleton<JwtTokenService>();
        services.AddScoped<IAuthService, IdentityAuthService>();
        services.AddScoped<DatabaseSeeder>();
        services.AddScoped<DemoDataSeeder>();
        services.AddScoped<MockDataSeeder>();

        return services;
    }

    /// <summary>
    /// Run at start-up: optionally applies pending migrations, then seeds roles, admin and reference data, and the demo account when Seed:DemoData is on.
    /// </summary>
    public static async Task InitialiseDatabaseAsync(this IServiceProvider services, bool applyMigrations, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        if (applyMigrations)
        {
            await scope.ServiceProvider.GetRequiredService<PistonDbContext>().Database.MigrateAsync(cancellationToken);
        }

        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(cancellationToken);
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync(cancellationToken); // only with Seed:DemoData=true
        await scope.ServiceProvider.GetRequiredService<MockDataSeeder>().SeedAsync(cancellationToken); // mechanic, customers, cars: only with Seed:DemoData=true
    }
}
