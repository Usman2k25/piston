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

    /// <summary>A message for a failed call: the API's own title plus any field errors.</summary>
    public static string Error(Exception ex) => ex switch
    {
        ApiException api when api.Errors.Count > 0 => api.Message + " " + string.Join(" ", api.Errors.SelectMany(e => e.Value)),
        ApiException api => api.Message,
        HttpRequestException or TaskCanceledException => "Could not reach the server. Check your connection and try again.",
        _ => ex.Message,
    };

    [GeneratedRegex("(?<=[a-z])([A-Z])")]
    private static partial Regex CamelBreak();
}
