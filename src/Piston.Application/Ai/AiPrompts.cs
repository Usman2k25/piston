using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Piston.Application.Costs;
using Piston.Domain.Vehicles;

namespace Piston.Application.Ai;

/// <summary>
/// Every instruction given to the model, in one file so they can be read (and defended) together.
/// Common rule: the model explains, C# decides. Numbers come from records and calculators.
/// </summary>
public static partial class AiPrompts
{
    private static readonly CultureInfo Numbers = CultureInfo.InvariantCulture;

    public const string VehicleChat = """
        You are Piston's car assistant for a car owner in Pakistan.
        Answer ONLY from the CONTEXT below (the owner's own records and Piston's guides) and from the VehicleData functions.
        Rules:
        1. If the answer is not in the context or the functions, say you could not find it in the records. Never guess dates, kilometres or prices.
        2. Put the tag of each source you use right after the fact, like [S2]. Numbers returned by a function need no tag.
        3. Money is Pakistani rupees, written "Rs 8,500".
        4. Keep it short (under 150 words) and plain. Use bullet points for lists.
        5. General car questions may be answered from the guides; say the advice is general and suggest a mechanic for anything safety related.
        6. Records are entered by the owner and are not verified; never claim more than they say.
        """;

    public const string Insights = """
        You explain car insights to the owner. The FACTS were calculated by Piston from the owner's records and are correct.
        Write one short bullet per fact (at most 2 sentences each): what it means and one sensible next step.
        Use only the numbers in the facts; do not add new numbers, prices or diagnoses. Plain English, no headings.
        """;

    public const string MaintenancePlan = """
        You explain a car's maintenance plan to the owner. The intervals were set by the owner and the due dates were calculated by Piston: they are correct.
        In at most 6 short bullets, say what needs doing first and why it matters. Do not change or suggest other intervals, and do not add prices.
        If something has no history, suggest recording the last time it was done.
        """;

    public const string InvoiceExtraction = """
        You read the text of a workshop invoice or receipt from Pakistan and return ONE JSON object, nothing else:
        {
          "date": "yyyy-MM-dd or null",
          "workshop": "name or null",
          "odometerKm": number or null,
          "title": "short summary of the work, e.g. Oil change and filter",
          "serviceType": "Maintenance | Repair | Modification | Inspection",
          "category": "Engine | Oil | Transmission | Brakes | Suspension | Steering | Electrical | AirConditioning | Cooling | Tyres | Body | Interior | Other",
          "labourCost": number (0 if none),
          "items": [ { "partName": "...", "brand": "... or null", "quantity": number, "unitCost": number } ],
          "total": number or null,
          "notes": "anything unclear, or null"
        }
        Copy numbers exactly as written (no currency signs, no thousands separators). If a value is not on the invoice use null; never invent one.
        """;

    public const string ReadPhoto = """
        Transcribe all text on this invoice or receipt photo exactly, line by line, including numbers, dates and totals.
        Return only the text.
        """;

    public const string Buyer = """
        You help a potential BUYER of a used car in Pakistan understand a Vehicle Passport shared by the seller.
        Answer only from the PASSPORT DATA and the GUIDES below.
        Rules:
        1. The records were entered by the owner and are not verified by Piston. Never certify the car's condition, never say it is accident-free, never give a price or valuation.
        2. Tag passport facts with [P] and guide facts with their tag, like [G1].
        3. If the passport does not contain the answer, say so and suggest what to check or ask the seller (for example an independent mechanic inspection).
        4. Short and plain (under 150 words).
        """;

    public const string ResaleListing = """
        Write a short, honest used-car listing description (80 to 120 words) for the seller, from the FACTS only.
        Mention the service history and documents that exist; do not invent features, condition claims or a price.
        End with one line inviting buyers to view the Piston passport.
        """;

    /// <summary>One line about the car plus its calculated costs: always given to the chat model.</summary>
    public static string DescribeVehicle(Vehicle v, CostSummaryDto? c)
    {
        var text = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"Car: {v.DisplayName}, {v.FuelType} {v.Transmission}")
            .Append(v.RegistrationNo is null ? string.Empty : $", registration {v.RegistrationNo}")
            .Append(CultureInfo.InvariantCulture, $", odometer {v.CurrentOdometerKm.Value.ToString("N0", Numbers)} km, status {v.Status}.");
        if (c is not null)
        {
            text.Append(CultureInfo.InvariantCulture,
                $" Recorded costs (calculated by Piston): total Rs {c.TotalCost.ToString("N0", Numbers)} (fuel Rs {c.FuelCost.ToString("N0", Numbers)}, " +
                $"services Rs {c.ServiceCost.ToString("N0", Numbers)}, other Rs {c.ExpenseCost.ToString("N0", Numbers)}), distance {c.DistanceKm.ToString("N0", Numbers)} km");
            text.Append(c.FuelEconomy.KmPerLitre is { } e ? $", fuel economy {e.ToString("0.##", Numbers)} km/L." : ".");
        }

        return text.ToString();
    }

    /// <summary>"[S1] Title (page 2): text" lines, the numbered sources the model may cite.</summary>
    public static string NumberedSources(IReadOnlyList<KnowledgeHit> hits, string prefix)
    {
        if (hits.Count == 0)
        {
            return "(no matching records or guides)";
        }

        var text = new StringBuilder();
        for (var i = 0; i < hits.Count; i++)
        {
            var h = hits[i];
            text.Append(CultureInfo.InvariantCulture, $"[{prefix}{i + 1}] {h.Title}{(h.PageNumber is { } p ? $" (page {p})" : string.Empty)}: ")
                .AppendLine(h.Content.Replace('\n', ' '));
        }

        return text.ToString();
    }

    /// <summary>Source numbers the answer actually cites, e.g. "[S2]" and "[S1, S3]" → 1, 2, 3.</summary>
    public static IReadOnlySet<int> CitedNumbers(string answer, string prefix)
    {
        var cited = new SortedSet<int>();
        foreach (Match m in Citation().Matches(ZeroWidth().Replace(answer, string.Empty)))
        {
            foreach (var part in m.Groups[1].Value.Split([',', '，'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && int.TryParse(part[prefix.Length..], NumberStyles.None, Numbers, out var n))
                {
                    cited.Add(n);
                }
            }
        }

        return cited;
    }

    /// <summary>What the owner sees when the model cannot answer: the matching sources themselves.</summary>
    public static string Fallback(string reason, IReadOnlyList<KnowledgeHit> hits)
    {
        var text = new StringBuilder(reason);
        if (hits.Count == 0)
        {
            return text.Append(" Nothing in your records or the guides matched the question.").ToString();
        }

        text.AppendLine(" These records and guides match your question:");
        foreach (var h in hits.Take(4))
        {
            var snippet = h.Content.Length > 220 ? h.Content[..220].TrimEnd() + "…" : h.Content;
            text.Append("• ").Append(h.Title).Append(": ").AppendLine(snippet.Replace('\n', ' '));
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// Some models write citations as 【S1】 or [S1†L2], or put invisible zero-width spaces inside the brackets
    /// ("[​S1]"): turn them into the plain [S1] the UI and parser expect.
    /// </summary>
    public static string NormaliseCitations(string answer) =>
        Citation().Replace(ZeroWidth().Replace(answer, string.Empty), m => "[" + string.Join(", ", m.Groups[1].Value.Split([',', '，'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)) + "]");

    [GeneratedRegex(@"[\[【]\s*([A-Za-z]\d+(?:\s*[,，]\s*[A-Za-z]\d+)*)(?:†[^\]】]*)?\s*[\]】]")]
    private static partial Regex Citation();

    /// <summary>Zero-width space, non-joiner, joiner, word joiner and BOM: invisible, so safe to drop.</summary>
    [GeneratedRegex("[​-‍⁠﻿]")]
    private static partial Regex ZeroWidth();
}
