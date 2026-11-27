using System.Xml.Linq;

namespace Piston.ArchitectureTests;

/// <summary>
/// Enforces the dependency rule (PISTON_PLAN.md section 3.2) at project level by reading every
/// src/*.csproj. Covers all nine projects, including the Mobile and Web hosts.
/// </summary>
public class ProjectReferenceTests
{
    // Exactly the arrows of the dependency rule: a project may reference these and nothing else.
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        ["Piston.Domain"] = [],
        ["Piston.Contracts"] = [],
        ["Piston.Application"] = ["Piston.Domain"],
        ["Piston.Infrastructure"] = ["Piston.Application", "Piston.Domain"],
        ["Piston.Api"] = ["Piston.Application", "Piston.Infrastructure", "Piston.Contracts"],
        ["Piston.Client"] = ["Piston.Contracts"],
        ["Piston.SharedUI"] = ["Piston.Client", "Piston.Contracts"],
        ["Piston.Mobile"] = ["Piston.SharedUI", "Piston.Client", "Piston.Contracts"],
        ["Piston.Web"] = ["Piston.SharedUI", "Piston.Client", "Piston.Contracts"],
    };

    public static TheoryData<string> Projects() => new(Allowed.Keys);

    [Fact]
    public void Every_project_in_src_is_covered_by_the_rule()
    {
        var found = Directory.GetDirectories(Path.Combine(RepoRoot(), "src")).Select(Path.GetFileName).Order();

        Assert.Equal(Allowed.Keys.Order(), found);
    }

    [Theory]
    [MemberData(nameof(Projects))]
    public void Project_references_follow_the_dependency_rule(string project)
    {
        var csproj = Path.Combine(RepoRoot(), "src", project, $"{project}.csproj");

        var actual = XDocument.Load(csproj)
            .Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value.Replace('\\', '/')))
            .Order();

        Assert.Equal(Allowed[project].Order(), actual);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Piston.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Could not find Piston.sln above the test output folder.");
    }
}
