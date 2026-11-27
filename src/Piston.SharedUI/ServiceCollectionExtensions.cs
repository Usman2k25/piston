using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace Piston.SharedUI;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers everything the shared screens need. Called by both the Web and Mobile hosts.</summary>
    public static IServiceCollection AddPistonUi(this IServiceCollection services)
    {
        services.AddMudServices();
        return services;
    }
}
