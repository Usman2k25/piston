using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Application.Records;
using Piston.Application.Vehicles;

namespace Piston.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers use-case handlers and validators that live in the Application layer.
    /// Every class implementing ICommandHandler/IQueryHandler is found by reflection, so adding a
    /// use case means adding a class, nothing else (Open/Closed).
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;
        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);

        var handlerInterfaces = new[] { typeof(ICommandHandler<,>), typeof(IQueryHandler<,>) };
        var handlers = assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false });
        foreach (var type in handlers)
        {
            foreach (var contract in type.GetInterfaces())
            {
                if (contract.IsGenericType && handlerInterfaces.Contains(contract.GetGenericTypeDefinition()))
                {
                    services.AddScoped(contract, type);
                }
            }
        }

        // Helpers shared by handlers. CostSummaryService is the plain calculator; Infrastructure exposes
        // it as ICostSummaryService through the caching decorator.
        services.AddScoped<VehicleDtoMapper>();
        services.AddScoped<VehicleRecordWriter>();
        services.AddScoped<CostSummaryService>();
        services.AddScoped<Rentals.BookingLoader>();
        services.AddScoped<Rentals.AgreementBuilder>();
        services.AddScoped<Rentals.PortalMapper>();
        services.AddScoped<Reselling.ProfitCalculator>();
        services.AddScoped<Passports.PublicPassportBuilder>();

        // AI subsystem (Phase 6): retrieval, indexing, the chat's C# tools, explanations and the planner.
        services.AddScoped<Ai.KnowledgeIndexer>();
        services.AddScoped<Ai.KnowledgeRetriever>();
        services.AddScoped<Ai.VehicleDataToolsFactory>();
        services.AddScoped<Ai.AiExplainer>();
        services.AddScoped<Ai.MaintenancePlanBuilder>();

        // Background jobs: the scheduler (enqueue after save), the runner (one attempt) and every IJobHandler.
        services.AddScoped<Jobs.JobScheduler>();
        services.AddScoped<Jobs.JobRunner>();
        foreach (var type in handlers.Where(t => typeof(Jobs.IJobHandler).IsAssignableFrom(t)))
        {
            services.AddScoped(typeof(Jobs.IJobHandler), type);
        }

        return services;
    }
}
