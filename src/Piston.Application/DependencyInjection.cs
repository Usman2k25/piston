using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Piston.Application;

public static class DependencyInjection
{
    /// <summary>Registers use-case handlers and validators that live in the Application layer.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        // Handlers are registered here feature by feature from Phase 3 on.
        return services;
    }
}
