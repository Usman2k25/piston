using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Piston.Domain.Records;
using Piston.Domain.ReferenceData;
using Piston.Domain.Users;
using Piston.Infrastructure.Identity;
using Piston.Infrastructure.Options;

namespace Piston.Infrastructure.Persistence;

/// <summary>
/// Inserts the data the app needs to start: roles, the admin login (from secrets), Pakistani
/// makes/models and suggested service intervals. Safe to run on every start: it only adds what is missing.
/// </summary>
public sealed class DatabaseSeeder(
    PistonDbContext db,
    RoleManager<IdentityRole<Guid>> roles,
    UserManager<AppUser> users,
    IOptions<SeedOptions> seed,
    TimeProvider time,
    ILogger<DatabaseSeeder> logger)
{
    /// <summary>Common makes and models on Pakistani roads (admin can add more later).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Makes = new Dictionary<string, string[]>
    {
        ["Suzuki"] = ["Alto", "Cultus", "Wagon R", "Swift", "Mehran", "Bolan", "Every", "Ravi", "Jimny"],
        ["Toyota"] = ["Corolla", "Corolla Cross", "Yaris", "Camry", "Fortuner", "Hilux", "Prado", "Land Cruiser", "Passo", "Vitz", "Aqua", "Prius"],
        ["Honda"] = ["City", "Civic", "BR-V", "HR-V", "Vezel", "Fit", "Accord"],
        ["Kia"] = ["Picanto", "Sportage", "Stonic", "Sorento", "Carnival"],
        ["Hyundai"] = ["Tucson", "Elantra", "Sonata", "Santa Fe"],
        ["Changan"] = ["Alsvin", "Oshan X7", "Karvaan"],
        ["MG"] = ["HS", "ZS", "MG4"],
        ["Daihatsu"] = ["Mira", "Move", "Cuore"],
        ["Nissan"] = ["Dayz", "Note", "Sunny"],
        ["Haval"] = ["H6", "Jolion"],
        ["Proton"] = ["Saga", "X70"],
        ["FAW"] = ["V2", "X-PV"],
    };

    /// <summary>Typical intervals, shown to owners as "suggested — confirm" (never trusted automatically).</summary>
    public static readonly IReadOnlyList<(ServiceCategory Category, string Title, int? Km, int? Months)> Intervals =
    [
        (ServiceCategory.Oil, "Engine oil and oil filter", 5_000, 6),
        (ServiceCategory.Engine, "Air filter", 10_000, 12),
        (ServiceCategory.Engine, "Spark plugs", 20_000, 24),
        (ServiceCategory.AirConditioning, "Cabin (AC) filter", 15_000, 12),
        (ServiceCategory.Brakes, "Brake pads inspection", 10_000, 12),
        (ServiceCategory.Brakes, "Brake fluid", 40_000, 24),
        (ServiceCategory.Cooling, "Coolant", 40_000, 24),
        (ServiceCategory.Transmission, "Gearbox oil", 40_000, 24),
        (ServiceCategory.Tyres, "Tyre rotation", 10_000, null),
        (ServiceCategory.Steering, "Wheel alignment and balancing", 10_000, 12),
        (ServiceCategory.Electrical, "Battery check", null, 12),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        foreach (var role in Roles.All)
        {
            if (!await roles.RoleExistsAsync(role))
            {
                await roles.CreateAsync(new IdentityRole<Guid>(role) { Id = Guid.CreateVersion7() });
            }
        }

        await SeedAdminAsync();

        if (!await db.VehicleMakes.AnyAsync(cancellationToken))
        {
            foreach (var (name, models) in Makes)
            {
                var make = new VehicleMake(name);
                foreach (var model in models)
                {
                    make.AddModel(model);
                }

                db.VehicleMakes.Add(make);
            }
        }

        if (!await db.ServiceIntervalTemplates.AnyAsync(cancellationToken))
        {
            db.ServiceIntervalTemplates.AddRange(Intervals.Select(i => new ServiceIntervalTemplate(i.Category, i.Title, i.Km, i.Months)));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedAdminAsync()
    {
        var options = seed.Value;
        if (string.IsNullOrWhiteSpace(options.AdminEmail) || string.IsNullOrWhiteSpace(options.AdminPassword))
        {
            logger.LogInformation("Seed:AdminEmail/AdminPassword not set; no admin account created.");
            return;
        }

        if (await users.FindByEmailAsync(options.AdminEmail) is not null)
        {
            return;
        }

        var admin = new AppUser
        {
            UserName = options.AdminEmail,
            Email = options.AdminEmail,
            EmailConfirmed = true,
            DisplayName = "Piston Admin",
            CreatedAt = time.GetUtcNow(),
        };

        var result = await users.CreateAsync(admin, options.AdminPassword);
        if (!result.Succeeded)
        {
            logger.LogWarning("Admin account not created: {Errors}", string.Join("; ", result.Errors.Select(e => e.Description)));
            return;
        }

        await users.AddToRoleAsync(admin, Roles.Admin);
    }
}
