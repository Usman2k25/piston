using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;
using Piston.SharedUI.Auth;

namespace Piston.SharedUI;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers everything the shared screens need. Called by both the Web and Mobile hosts.</summary>
    public static IServiceCollection AddPistonUi(this IServiceCollection services)
    {
        services.AddMudServices();
        services.AddAuthorizationCore();
        services.AddCascadingAuthenticationState();
        services.AddScoped<AuthenticationStateProvider, PistonAuthStateProvider>();
        services.AddScoped<Theme.ThemeState>();
        return services;
    }
}
