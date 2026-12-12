namespace Piston.Domain.Users;

/// <summary>Owner = the mechanic or car owner who keeps cars and rents them out. Customer = someone who rents.</summary>
public static class Roles
{
    public const string Owner = "Owner";
    public const string Admin = "Admin";
    public const string Customer = "Customer";

    public static readonly IReadOnlyList<string> All = [Owner, Admin, Customer];
}
