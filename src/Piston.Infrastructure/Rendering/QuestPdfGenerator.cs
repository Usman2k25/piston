using System.Globalization;
using Piston.Application.Common;
using Piston.Application.Passports;
using Piston.Application.Rentals;
using Piston.Domain.Records;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Piston.Infrastructure.Rendering;

/// <summary>
/// PDFs with QuestPDF (Community licence: free for this project). Layout only; every number arrives
/// already calculated in the model.
/// </summary>
public sealed class QuestPdfGenerator : IPdfGenerator
{
    private static readonly CultureInfo Numbers = CultureInfo.InvariantCulture;
    private static readonly TimeSpan Pakistan = TimeSpan.FromHours(5);

    static QuestPdfGenerator() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] Receipt(ReceiptModel m) =>
        Document.Create(doc => doc.Page(page =>
        {
            Setup(page);
            page.Header().Element(h => Header(h, "Payment receipt", $"{m.ReceiptNo} · issued {Stamp(m.IssuedAt)}"));
            page.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(10);
                col.Item().Element(c => Section(c, "Received from", [("Name", m.CustomerName), ("Phone", m.CustomerPhone)]));
                col.Item().Element(c => Section(c, "Rental", [("Car", m.CarName), ("Registration", m.RegistrationNo ?? "—"), ("Booking", m.BookingRef), ("Rented from", m.OwnerName + (m.OwnerCity is null ? "" : ", " + m.OwnerCity))]));
                col.Item().Element(c => Section(c, "Payment", [("Date", Day(m.Date)), ("For", m.Kind), ("Paid by", m.Method), ("Transaction ref", m.Reference ?? "—"), ("Amount paid", Pkr2(m.Amount)), ("Balance remaining", Pkr2(m.BalanceAfter))]));
                col.Item().PaddingTop(10).Text("Thank you. This is a computer-generated receipt.").FontColor(Colors.Grey.Darken1);
            });
            page.Footer().Element(Footer);
        })).GeneratePdf();

    public byte[] Statement(StatementModel m) =>
        Document.Create(doc => doc.Page(page =>
        {
            Setup(page);
            page.Header().Element(h => Header(h, m.Title, m.Subtitle));
            page.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(10);
                foreach (var s in m.Sections)
                {
                    col.Item().Column(sc =>
                    {
                        sc.Spacing(4);
                        sc.Item().Text(s.Heading).Bold().FontSize(12);
                        if (s.Facts is { Count: > 0 })
                        {
                            sc.Item().Element(c => Section(c, string.Empty, s.Facts));
                        }

                        if (s.Paragraphs is not null)
                        {
                            foreach (var p in s.Paragraphs)
                            {
                                sc.Item().Text(p);
                            }
                        }

                        if (s.TableHead is not null && s.TableRows is not null)
                        {
                            sc.Item().Element(c => Table(c, s.TableHead, s.TableRows));
                        }
                    });
                }
            });
            page.Footer().Element(Footer);
        })).GeneratePdf();

    public byte[] RentalAgreement(RentalAgreementModel m)
    {
        var b = m.Booking;
        return Document.Create(doc => doc.Page(page =>
        {
            Setup(page);
            page.Header().Element(h => Header(h, "Vehicle rental agreement", $"Generated {Stamp(m.GeneratedAt)}"));
            page.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(10);
                col.Item().Element(c => Section(c, "Owner", [("Name", m.OwnerName), ("City", m.OwnerCity ?? "—")]));
                col.Item().Element(c => Section(c, "Renter", [
                    ("Name", b.CustomerName), ("Phone", b.CustomerPhone),
                    ("CNIC", m.CustomerCnic ?? "—"), ("Driving licence", m.CustomerLicenceNo ?? "—")]));
                col.Item().Element(c => Section(c, "Vehicle", [("Car", b.VehicleName), ("Registration", b.RegistrationNo ?? "—")]));
                col.Item().Element(c => Section(c, "Rental", [
                    ("From", Day(b.StartDate)), ("Return by", Day(b.EndDate)), ("Days", b.Days.ToString(Numbers)),
                    ("Daily rate", Pkr(b.DailyRate)), ("Rent total", Pkr(b.DailyRate * b.Days)),
                    ("Extra charges", Pkr(b.ExtraCharges)), ("Total", Pkr(b.TotalAmount)), ("Security deposit", Pkr(b.Deposit))]));

                if (b.OdometerOut is not null || b.OdometerIn is not null)
                {
                    col.Item().Element(c => Section(c, "Hand-over", [
                        ("Odometer out", Km(b.OdometerOut)), ("Fuel out", Percent(b.FuelOut)), ("Condition out", b.ConditionOut ?? "—"),
                        ("Odometer in", Km(b.OdometerIn)), ("Fuel in", Percent(b.FuelIn)), ("Damage / notes in", b.ConditionIn ?? "—")]));
                }

                if (b.Payments.Count > 0)
                {
                    col.Item().Text("Payments received").Bold().FontSize(12);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(80);
                            c.RelativeColumn();
                            c.RelativeColumn();
                            c.RelativeColumn();
                            c.ConstantColumn(90);
                        });
                        foreach (var head in new[] { "Date", "Kind", "Method", "Reference", "Amount" })
                        {
                            t.Cell().Element(HeadCell).Text(head).Bold();
                        }

                        foreach (var p in b.Payments)
                        {
                            t.Cell().Element(BodyCell).Text(Day(p.Date));
                            t.Cell().Element(BodyCell).Text(p.Kind.ToString());
                            t.Cell().Element(BodyCell).Text(p.Method.ToString());
                            t.Cell().Element(BodyCell).Text(p.Reference ?? "—");
                            t.Cell().Element(BodyCell).AlignRight().Text(Pkr(p.Amount));
                        }
                    });
                    col.Item().AlignRight().Text($"Balance due: {Pkr(b.BalanceDue)} · Deposit held: {Pkr(b.DepositHeld)}").Bold();
                }

                col.Item().Text("Terms").Bold().FontSize(12);
                col.Item().Text(string.IsNullOrWhiteSpace(m.Terms)
                    ? "The renter returns the car on the return date with the same fuel level, pays for fuel, tolls, fines and any damage " +
                      "during the rental, and does not sub-let the car. The deposit is returned after the car is checked on return."
                    : m.Terms);

                col.Item().PaddingTop(30).Row(row =>
                {
                    row.RelativeItem().Column(c => Signature(c, "Owner"));
                    row.ConstantItem(40);
                    row.RelativeItem().Column(c => Signature(c, "Renter"));
                });
            });
            page.Footer().Element(Footer);
        })).GeneratePdf();
    }

    public byte[] Passport(PassportPdfModel m)
    {
        var p = m.Passport;
        return Document.Create(doc => doc.Page(page =>
        {
            Setup(page);
            page.Header().Element(h => Header(h, $"Vehicle passport · {p.Title}", $"Generated {Stamp(p.GeneratedAt)}"));
            page.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(10);
                col.Item().Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Spacing(4);
                        c.Item().Text(p.Notice).FontSize(9).Italic().FontColor(Colors.Grey.Darken2);
                        c.Item().Text($"Shared {Stamp(p.SharedAt)}{(p.ExpiresAt is { } e ? $" · link valid until the end of {LastDay(e)}" : string.Empty)}").FontSize(9);
                        c.Item().Text(m.Url).FontSize(8).FontColor(Colors.Blue.Darken2);
                    });
                    row.ConstantItem(100).Image(m.QrPng);
                });

                if (p.Vehicle is { } v)
                {
                    col.Item().Element(c => Section(c, "Profile", [
                        ("Car", $"{v.Year} {v.Make} {v.Model} {v.Variant}".Trim()), ("Registration", v.RegistrationNo ?? "—"),
                        ("Fuel", v.FuelType.ToString()), ("Transmission", v.Transmission.ToString()),
                        ("Colour", v.Colour ?? "—"), ("Odometer", Km(v.CurrentOdometerKm))]));
                }

                if (p.Costs is { } c)
                {
                    col.Item().Element(x => Section(x, "Running costs (recorded)", [
                        ("Fuel", Pkr(c.FuelCost)), ("Services", Pkr(c.ServiceCost)), ("Other expenses", Pkr(c.ExpenseCost)),
                        ("Total", Pkr(c.TotalCost)), ("Distance recorded", Km(c.DistanceKm)), ("Cost per km", c.CostPerKm is { } k ? Pkr2(k) : "—")]));
                }

                if (p.FuelEconomy is { } f)
                {
                    col.Item().Element(x => Section(x, "Fuel economy (full-to-full)", [
                        ("Average", f.KmPerLitre is { } kpl ? $"{kpl.ToString("0.##", Numbers)} km/L" : "Not enough fills"),
                        ("Fuel cost per km", f.CostPerKm is { } cpk ? Pkr2(cpk) : "—")]));
                }

                if (p.Services is { Count: > 0 } services)
                {
                    col.Item().Text("Service history").Bold().FontSize(12);
                    col.Item().Element(x => Table(x, ["Date", "Km", "Work", "Workshop", "Evidence", "Cost"], services.Select(s => new[]
                    {
                        Day(s.Date), Km(s.OdometerKm), s.Parts.Count == 0 ? s.Title : $"{s.Title} ({string.Join(", ", s.Parts)})",
                        s.Workshop ?? "—", Evidence(s.Evidence), Pkr(s.TotalCost),
                    })));
                }

                if (p.Expenses is { Count: > 0 } expenses)
                {
                    col.Item().Text("Other expenses").Bold().FontSize(12);
                    col.Item().Element(x => Table(x, ["Date", "Category", "Description", "Evidence", "Amount"], expenses.Select(e => new[]
                    {
                        Day(e.Date), e.Category.ToString(), e.Description ?? "—", Evidence(e.Evidence), Pkr(e.Amount),
                    })));
                }

                if (p.Odometer is { Count: > 0 } readings)
                {
                    col.Item().Text("Odometer readings").Bold().FontSize(12);
                    col.Item().Element(x => Table(x, ["Date", "Reading", "From", "Note"], readings.Select(r => new[]
                    {
                        Day(r.Date), Km(r.Km), r.Source.ToString(), r.IsFlagged ? "Lower than previous reading" : string.Empty,
                    })));
                }

                if (p.Documents is { Count: > 0 } files)
                {
                    col.Item().Text("Shared documents (open the link above to view)").Bold().FontSize(12);
                    foreach (var d in files)
                    {
                        col.Item().Text($"• {d.FileName} ({d.DocumentType})");
                    }
                }
            });
            page.Footer().Element(Footer);
        })).GeneratePdf();
    }

    private static void Setup(PageDescriptor page)
    {
        page.Size(PageSizes.A4);
        page.Margin(36);
        page.DefaultTextStyle(t => t.FontSize(10));
    }

    private static void Header(IContainer c, string title, string subtitle) =>
        c.BorderBottom(1).BorderColor(Colors.Grey.Lighten1).PaddingBottom(6).Column(col =>
        {
            col.Item().Text("PISTON").FontSize(9).Bold().FontColor(Colors.Red.Darken2);
            col.Item().Text(title).FontSize(16).Bold();
            col.Item().Text(subtitle).FontSize(9).FontColor(Colors.Grey.Darken1);
        });

    private static void Footer(IContainer c) =>
        c.AlignCenter().Text(t =>
        {
            t.DefaultTextStyle(s => s.FontSize(8).FontColor(Colors.Grey.Darken1));
            t.Span("Piston · page ");
            t.CurrentPageNumber();
            t.Span(" of ");
            t.TotalPages();
        });

    private static void Section(IContainer c, string title, IReadOnlyList<(string Label, string Value)> rows) =>
        c.Column(col =>
        {
            col.Item().Text(title).Bold().FontSize(12);
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(d =>
                {
                    d.ConstantColumn(130);
                    d.RelativeColumn();
                });
                foreach (var (label, value) in rows)
                {
                    t.Cell().Element(BodyCell).Text(label).FontColor(Colors.Grey.Darken2);
                    t.Cell().Element(BodyCell).Text(value);
                }
            });
        });

    private static void Table(IContainer c, IReadOnlyList<string> heads, IEnumerable<string[]> rows) =>
        c.Table(t =>
        {
            t.ColumnsDefinition(d =>
            {
                foreach (var _ in heads)
                {
                    d.RelativeColumn();
                }
            });
            t.Header(h =>
            {
                foreach (var head in heads)
                {
                    h.Cell().Element(HeadCell).Text(head).Bold();
                }
            });

            foreach (var row in rows)
            {
                foreach (var cell in row)
                {
                    t.Cell().Element(BodyCell).Text(cell);
                }
            }
        });

    private static void Signature(ColumnDescriptor c, string who)
    {
        c.Item().Height(30);
        c.Item().BorderTop(1).PaddingTop(4).Text($"{who} signature and date").FontSize(9);
    }

    private static IContainer HeadCell(IContainer c) => c.Background(Colors.Grey.Lighten3).Padding(4);

    private static IContainer BodyCell(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4);

    private static string Pkr(decimal amount) => "Rs " + amount.ToString("N0", Numbers);

    private static string Pkr2(decimal amount) => "Rs " + amount.ToString("N2", Numbers);

    private static string Km(int? km) => km is null ? "—" : km.Value.ToString("N0", Numbers) + " km";

    private static string Percent(int? value) => value is null ? "—" : $"{value} %";

    private static string Day(DateOnly d) => d.ToString("d MMM yyyy", Numbers);

    /// <summary>Expiry is stored as the first moment after the last valid day; people think in last days.</summary>
    private static string LastDay(DateTimeOffset expiresAt) => expiresAt.AddMinutes(-1).ToOffset(Pakistan).ToString("d MMM yyyy", Numbers);

    private static string Stamp(DateTimeOffset t) => t.ToOffset(Pakistan).ToString("d MMM yyyy, HH:mm", Numbers) + " PKT";

    private static string Evidence(EvidenceLevel e) => e == EvidenceLevel.DocumentSupported ? "Document" : "Owner entered";
}
