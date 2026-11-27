using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Piston.Infrastructure.Options;

namespace Piston.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Wires every port (interface) declared in Application to its technical implementation.
    /// Called once from the API's Program.cs (the composition root).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SupabaseOptions>(configuration.GetSection(SupabaseOptions.SectionName));
        services.Configure<GroqOptions>(configuration.GetSection(GroqOptions.SectionName));

        // Phase 2 adds: PistonDbContext, repositories, UnitOfWork, CurrentUser, SystemClock, AuditLog.
        return services;
    }
}
