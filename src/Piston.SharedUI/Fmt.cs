using System.Globalization;
using System.Text.RegularExpressions;
using MudBlazor;
using Piston.Client;
using Piston.Contracts.Vehicles;

namespace Piston.SharedUI;

/// <summary>How the screens show money, distances, dates and errors (one place, same everywhere).</summary>
public static partial class Fmt
{
    private static readonly CultureInfo Numbers = CultureInfo.InvariantCulture;

    public static string Pkr(decimal? amount) => amount is null ? "—" : "Rs " + amount.Value.ToString("N0", Numbers);

    public static string Km(int? km) => km is null ? "—" : km.Value.ToString("N0", Numbers) + " km";

    public static string Number(decimal? value, string format = "0.##") => value is null ? "—" : value.Value.ToString(format, Numbers);

    public static string Date(DateOnly date) => date.ToString("d MMM yyyy", Numbers);

    public static string Date(DateTimeOffset moment) => moment.ToLocalTime().ToString("d MMM yyyy, HH:mm", Numbers);

    /// <summary>
    /// Expiry moments are stored as "the first moment after the last valid day" (midnight, Pakistan time).
    /// People think in last days, so show the day before that midnight.
    /// </summary>
    public static string LastDay(DateTimeOffset expiresAt) =>
        DateOnly.FromDateTime(expiresAt.AddMinutes(-1).ToOffset(TimeSpan.FromHours(5)).DateTime).ToString("d MMM yyyy", Numbers);

    public static string Month(int year, int month) => new DateOnly(year, month, 1).ToString("MMM yyyy", Numbers);

    public static string Size(long bytes) => bytes < 1024 * 1024
        ? $"{Math.Max(1, bytes / 1024)} KB"
        : (bytes / 1024d / 1024d).ToString("0.0", Numbers) + " MB";

    /// <summary>"AirConditioning" → "Air conditioning".</summary>
    public static string Words<T>(T value)
        where T : struct, Enum
    {
        var spaced = CamelBreak().Replace(value.ToString(), " $1").ToLowerInvariant();
        return char.ToUpperInvariant(spaced[0]) + spaced[1..];
    }

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    public static DateTime? ToDateTime(DateOnly? date) => date?.ToDateTime(TimeOnly.MinValue);

    public static DateOnly? ToDateOnly(DateTime? value) => value is { } v ? DateOnly.FromDateTime(v) : null;

    public static Color StatusColor(VehicleStatus status) => status switch
    {
        VehicleStatus.Owned => Color.Default,
        VehicleStatus.InPreparation => Color.Info,
        VehicleStatus.ForSale => Color.Warning,
        VehicleStatus.AvailableForRent => Color.Success,
        VehicleStatus.Rented => Color.Primary,
        VehicleStatus.Sold => Color.Dark,
        _ => Color.Default,
    };

    public static Color BookingColor(Contracts.Rentals.BookingStatus status) => status switch
    {
        Contracts.Rentals.BookingStatus.Requested => Color.Warning,
        Contracts.Rentals.BookingStatus.Confirmed => Color.Info,
        Contracts.Rentals.BookingStatus.CheckedOut => Color.Primary,
        Contracts.Rentals.BookingStatus.Returned => Color.Tertiary,
        Contracts.Rentals.BookingStatus.Closed => Color.Success,
        _ => Color.Default,
    };

    /// <summary>A bar colour for the rental calendar (CSS variable of the theme).</summary>
    public static string BookingCss(Contracts.Rentals.BookingStatus status) => status switch
    {
        Contracts.Rentals.BookingStatus.Requested => "var(--mud-palette-warning)",
        Contracts.Rentals.BookingStatus.Confirmed => "var(--mud-palette-info)",
        Contracts.Rentals.BookingStatus.CheckedOut => "var(--mud-palette-primary)",
        Contracts.Rentals.BookingStatus.Returned => "var(--mud-palette-tertiary)",
        Contracts.Rentals.BookingStatus.Closed => "var(--mud-palette-success)",
        _ => "var(--mud-palette-lines-default)",
    };

    public static Color PassportColor(Contracts.Passports.PassportState state) => state switch
    {
        Contracts.Passports.PassportState.Active => Color.Success,
        Contracts.Passports.PassportState.Expired => Color.Warning,
        _ => Color.Default,
    };

    /// <summary>A signed amount for profit and loss: "Rs 12,000" or "− Rs 12,000".</summary>
    public static string Signed(decimal amount) => amount < 0 ? "− " + Pkr(-amount) : Pkr(amount);

    /// <summary>A message for a failed call: the API's own title plus any field errors.</summary>
    public static string Error(Exception ex) => ex switch
    {
        ApiException api when api.Errors.Count > 0 => api.Message + " " + string.Join(" ", api.Errors.SelectMany(e => e.Value)),
        ApiException api => api.Message,
        HttpRequestException or TaskCanceledException => "Could not reach the server. Check your connection and try again.",
        _ => ex.Message,
    };

    /// <summary>
    /// AI text with the little Markdown models like to use: **bold** becomes bold, "# " headings and "* " bullets
    /// become plain lines. Everything is HTML-encoded first, so model output can never inject markup.
    /// </summary>
    public static Microsoft.AspNetCore.Components.MarkupString Rich(string text)
    {
        var safe = System.Net.WebUtility.HtmlEncode(text);
        safe = Bold().Replace(safe, "<strong>$1</strong>");
        safe = Heading().Replace(safe, string.Empty);
        safe = Bullet().Replace(safe, "• ");
        return new Microsoft.AspNetCore.Components.MarkupString(safe);
    }

    [GeneratedRegex(@"\*\*(.+?)\*\*")]
    private static partial Regex Bold();

    [GeneratedRegex(@"(?m)^#{1,6}\s+")]
    private static partial Regex Heading();

    [GeneratedRegex(@"(?m)^\s*[\*\-]\s+")]
    private static partial Regex Bullet();

    [GeneratedRegex("(?<=[a-z])([A-Z])")]
    private static partial Regex CamelBreak();
}
