using System.Reflection;
using NetArchTest.Rules;

namespace Piston.ArchitectureTests;

/// <summary>
/// Enforces the dependency rule at type level with NetArchTest: no class may use a type
/// from a layer it is not allowed to see. Names end with '.' so that "Piston.Api." does not
/// also match "Piston.Application" (NetArchTest compares by prefix).
/// </summary>
public class LayerDependencyTests
{
    private static readonly Assembly Domain = typeof(Piston.Domain.Common.Entity).Assembly;
    private static readonly Assembly Application = typeof(Piston.Application.DependencyInjection).Assembly;
    private static readonly Assembly Infrastructure = typeof(Piston.Infrastructure.DependencyInjection).Assembly;
    private static readonly Assembly Contracts = typeof(Piston.Contracts.System.ApiInfoResponse).Assembly;
    private static readonly Assembly Client = typeof(Piston.Client.PistonApiClient).Assembly;
    private static readonly Assembly SharedUi = typeof(Piston.SharedUI.Routes).Assembly;

    [Fact]
    public void Domain_depends_on_no_other_layer_or_framework()
    {
        AssertNoDependency(Domain,
            "Piston.Application.", "Piston.Infrastructure.", "Piston.Api.", "Piston.Contracts.", "Piston.Client.",
            "Microsoft.EntityFrameworkCore.", "Microsoft.AspNetCore.", "Npgsql.");
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_the_web()
    {
        AssertNoDependency(Application,
            "Piston.Infrastructure.", "Piston.Api.", "Piston.Contracts.", "Piston.Client.",
            "Microsoft.EntityFrameworkCore.", "Microsoft.AspNetCore.", "Npgsql.");
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_the_api()
    {
        AssertNoDependency(Infrastructure, "Piston.Api.", "Piston.Client.", "Piston.SharedUI.");
    }

    [Fact]
    public void Contracts_depend_on_nothing()
    {
        AssertNoDependency(Contracts, "Piston.Domain.", "Piston.Application.", "Piston.Infrastructure.", "Piston.Api.");
    }

    [Theory]
    [InlineData("Client")]
    [InlineData("SharedUI")]
    public void Clients_never_see_server_layers(string assemblyName)
    {
        var assembly = assemblyName == "Client" ? Client : SharedUi;

        AssertNoDependency(assembly,
            "Piston.Domain.", "Piston.Application.", "Piston.Infrastructure.", "Piston.Api.",
            "Microsoft.EntityFrameworkCore.", "Npgsql.");
    }

    private static void AssertNoDependency(Assembly assembly, params string[] forbidden)
    {
        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();

        var offenders = result.FailingTypeNames ?? [];
        Assert.True(result.IsSuccessful, $"{assembly.GetName().Name} breaks the dependency rule: {string.Join(", ", offenders)}");
    }
}
