using System.Globalization;
using System.Text.Json;
using Piston.Domain.Common;
using Piston.Domain.Records;

namespace Piston.Application.Ai;

public sealed record InvoiceLineDraft(string PartName, string? Brand, decimal Quantity, decimal UnitCost);

/// <summary>
/// What the invoice reader proposes. Nothing is saved as a record until the owner confirms (and may edit)
/// it; <see cref="Warnings"/> tell the owner what to double-check.
/// </summary>
public sealed record InvoiceDraft(
    DateOnly? Date,
    string? Workshop,
    int? OdometerKm,
    string Title,
    ServiceType Type,
    ServiceCategory Category,
    decimal LabourCost,
    IReadOnlyList<InvoiceLineDraft> Items,
    decimal? InvoiceTotal,
    decimal CalculatedTotal,
    string? Notes,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Turns the model's JSON into a safe draft. The model is not trusted: every field is parsed defensively,
/// numbers are checked, lines are re-added in C#, and anything odd becomes a warning instead of a value.
/// </summary>
public static class InvoiceDraftBuilder
{
    public const string DefaultTitle = "Workshop invoice";
    public const int MaxLines = 50;

    /// <summary>An empty draft for the owner to fill in (AI off, or no readable text).</summary>
    public static InvoiceDraft Empty(string warning) =>
        new(null, null, null, DefaultTitle, ServiceType.Maintenance, ServiceCategory.Other, 0, [], null, 0, null, [warning]);

    /// <exception cref="JsonException">The model did not return a JSON object.</exception>
    public static InvoiceDraft FromModelJson(string modelOutput, int currentOdometerKm, DateOnly today)
    {
        var start = modelOutput.IndexOf('{');
        var end = modelOutput.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            throw new JsonException("The AI did not return a JSON object.");
        }

        using var doc = JsonDocument.Parse(modelOutput[start..(end + 1)]);
        var root = doc.RootElement;
        var warnings = new List<string>();

        var date = ParseDate(Text(root, "date"));
        if (date is null)
        {
            warnings.Add("No date found: enter the invoice date.");
        }
        else if (date > today)
        {
            warnings.Add($"The date read ({date:yyyy-MM-dd}) is in the future; check it.");
            date = null;
        }

        var odometer = Number(root, "odometerKm") is { } km && km is >= 0 and <= Kilometres.Max ? (int?)decimal.ToInt32(decimal.Round(km)) : null;
        if (odometer is null)
        {
            warnings.Add("No odometer reading on the invoice: enter the km at the time of the service.");
        }
        else if (odometer > currentOdometerKm + 50_000)
        {
            warnings.Add($"The odometer read ({odometer:N0} km) is far above the car's current {currentOdometerKm:N0} km; check it.");
        }

        var items = new List<InvoiceLineDraft>();
        if (root.TryGetProperty("items", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray().Take(MaxLines))
            {
                var name = Clip(Text(item, "partName"), 120);
                var unit = Number(item, "unitCost");
                if (name is null || unit is null or < 0)
                {
                    warnings.Add("A line without a name or price was skipped.");
                    continue;
                }

                var quantity = Number(item, "quantity") is { } q and > 0 and <= 1000 ? q : 1;
                items.Add(new InvoiceLineDraft(name, Clip(Text(item, "brand"), 60), quantity, decimal.Round(unit.Value, 2)));
            }
        }

        var labour = Number(root, "labourCost") is { } l and >= 0 ? decimal.Round(l, 2) : 0;
        var calculated = labour + items.Sum(i => decimal.Round(i.Quantity * i.UnitCost, 2));
        var total = Number(root, "total") is { } t and > 0 ? decimal.Round(t, 2) : (decimal?)null;
        if (total is not null && Math.Abs(total.Value - calculated) > 1)
        {
            warnings.Add($"The lines add up to Rs {calculated.ToString("N0", CultureInfo.InvariantCulture)} but the invoice total says Rs {total.Value.ToString("N0", CultureInfo.InvariantCulture)}.");
        }

        if (items.Count == 0 && labour == 0)
        {
            warnings.Add("No parts or labour found: add the lines from the invoice.");
        }

        return new InvoiceDraft(
            date,
            Clip(Text(root, "workshop"), 120),
            odometer,
            Clip(Text(root, "title"), 120) ?? DefaultTitle,
            Enum.TryParse<ServiceType>(Text(root, "serviceType"), true, out var type) && Enum.IsDefined(type) ? type : ServiceType.Maintenance,
            Enum.TryParse<ServiceCategory>(Text(root, "category"), true, out var cat) && Enum.IsDefined(cat) ? cat : ServiceCategory.Other,
            labour,
            items,
            total,
            calculated,
            Clip(Text(root, "notes"), 500),
            warnings);
    }

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim()
            : null;

    /// <summary>A number, or a string like "Rs 8,500" / "8500.00".</summary>
    private static decimal? Number(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v))
        {
            return null;
        }

        if (v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d))
        {
            return d;
        }

        if (v.ValueKind == JsonValueKind.String)
        {
            var cleaned = new string(v.GetString()!.Where(c => char.IsDigit(c) || c == '.').ToArray());
            return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var s) ? s : null;
        }

        return null;
    }

    private static DateOnly? ParseDate(string? text)
    {
        string[] formats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d MMM yyyy", "dd MMM yyyy", "d MMMM yyyy"];
        return text is not null && DateOnly.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    private static string? Clip(string? text, int max) => text is null ? null : text.Length > max ? text[..max] : text;
}
