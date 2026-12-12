using MudBlazor;

namespace Piston.SharedUI;

/// <summary>Pick-lists and input masks shared by the forms, so nobody has to type what can be chosen.</summary>
public static class Lists
{
    public static readonly IReadOnlyList<string> Cities =
    [
        "Lahore", "Karachi", "Islamabad", "Rawalpindi", "Faisalabad", "Multan", "Peshawar", "Quetta", "Gujranwala", "Sialkot",
        "Hyderabad", "Bahawalpur", "Sargodha", "Sukkur", "Abbottabad", "Mardan", "Gujrat", "Sahiwal", "Jhelum", "Mirpur",
    ];

    public static readonly IReadOnlyList<string> Colours =
    [
        "White", "Super White", "Pearl White", "Silver", "Steel Silver", "Grey", "Graphite Grey", "Black", "Blue", "Space Blue",
        "Red", "Maroon", "Green", "Beige", "Brown", "Gold", "Orange", "Yellow",
    ];

    public static readonly IReadOnlyList<string> Workshops =
    [
        "Usman Motors Workshop, Johar Town", "Toyota Wahdat Motors, Lahore", "Honda Atlas 3S, Mall Road", "Pak Suzuki 3S, Ferozepur Road",
        "Hafeez Autos, Ichhra", "Brandreth Road Auto Parts, Lahore", "Kia Lucky Motors 3S, Lahore", "Hyundai Nishat 3S, Lahore",
        "Changan Master Motors, Lahore", "MG JW Motors, Lahore", "Local mechanic",
    ];

    public static readonly IReadOnlyList<string> Stations =
    [
        "PSO", "Shell", "Total", "Attock", "Caltex", "Hascol", "Go",
    ];

    public static readonly IReadOnlyList<string> PartBrands =
    [
        "Genuine", "Denso", "NGK", "Bosch", "Brembo", "KYB", "Exide", "Phoenix", "AGS", "Yokohama", "General Tire", "Dunlop", "Bridgestone",
        "Mobil 1", "Shell Helix", "Total Quartz", "PSO Carient", "Castrol", "Zic", "Local",
    ];

    public static readonly IReadOnlyList<string> ExpenseNotes =
    [
        "Comprehensive insurance, one year", "Annual token tax", "Transfer fee", "Wash and interior cleaning", "Parking", "Motorway toll", "Fine (challan)", "Tracker installation",
    ];

    // '0' accepts one digit. The mask stops anything else from being typed.
    public static IMask PhoneMask => new PatternMask("0000-0000000");

    public static IMask CnicMask => new PatternMask("00000-0000000-0");

    public static IMask ExpiryMask => new PatternMask("00/00");

    public static IMask CardMask => new PatternMask("0000 0000 0000 0000");
}

public static class ListSearch
{
    /// <summary>Search function for MudAutocomplete over a fixed pick-list (contains, case-insensitive).</summary>
    public static Func<string?, CancellationToken, Task<IEnumerable<string>>> Over(IReadOnlyList<string> items) =>
        (text, _) => Task.FromResult<IEnumerable<string>>(string.IsNullOrWhiteSpace(text)
            ? items
            : items.Where(i => i.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList());
}
