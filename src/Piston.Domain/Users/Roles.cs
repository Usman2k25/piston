namespace Piston.Domain.Users;

/// <summary>The two login roles. Buyers (public passport) and renters (customer records) never log in.</summary>
public static class Roles
{
    public const string Owner = "Owner";
    public const string Admin = "Admin";

    public static readonly IReadOnlyList<string> All = [Owner, Admin];
}
