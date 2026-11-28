using System.Globalization;
using System.Text;
using FluentValidation;
using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Domain.Insights;
using Piston.Domain.Maintenance;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Application.Ai;

// ---- Insights: facts by IInsightRule classes, words by the AI (optional) ----

/// <param name="Explain">Also ask the AI to explain the facts (costs one model call).</param>
public sealed record GetVehicleInsightsQuery(Guid VehicleId, bool Explain = false);

public sealed record InsightDto(string Code, InsightSeverity Severity, string Title, string Detail);

public sealed record VehicleInsightsDto(IReadOnlyList<InsightDto> Facts, string? Explanation, bool AiUsed, string? Notice, DateTimeOffset GeneratedAt);

public sealed class GetVehicleInsightsHandler(
    ICurrentUser currentUser, IVehicleRepository vehicles, IRecordRepository records, AiExplainer explainer, IClock clock)
    : IQueryHandler<GetVehicleInsightsQuery, Result<VehicleInsightsDto>>
{
    public async Task<Result<VehicleInsightsDto>> HandleAsync(GetVehicleInsightsQuery q, CancellationToken cancellationToken = default)
    {
        var vehicle = await vehicles.GetForOwnerAsync(q.VehicleId, currentUser.UserId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var input = new InsightInput(
            await records.ListFuelAsync(vehicle.Id, cancellationToken),
            await records.ListServicesAsync(vehicle.Id, cancellationToken),
            await records.ListExpensesAsync(vehicle.Id, cancellationToken),
            await records.ListOdometerAsync(vehicle.Id, cancellationToken),
            clock.Today);
        var facts = InsightEngine.Default.Evaluate(input).Select(i => new InsightDto(i.Code, i.Severity, i.Title, i.Detail)).ToList();

        AiExplanation? words = null;
        if (q.Explain && facts.Count > 0)
        {
            var text = $"Car: {vehicle.DisplayName}\nFACTS:\n" + string.Join('\n', facts.Select(f => $"- {f.Title}: {f.Detail}"));
            words = await explainer.ExplainAsync(AiPrompts.Insights, text, cancellationToken);
        }

        return new VehicleInsightsDto(facts, words?.Text, words?.AiUsed ?? false, words?.Notice, clock.UtcNow);
    }
}

// ---- Maintenance planner: owner-confirmed intervals + last matching service → due list (pure C#) ----

public sealed record GetMaintenancePlanQuery(Guid VehicleId, bool Explain = false);

/// <summary>Adds the suggested intervals (admin templates) the car does not have yet, unconfirmed.</summary>
public sealed record SuggestSchedulesCommand(Guid VehicleId);

public sealed record AddScheduleCommand(Guid VehicleId, ServiceCategory Category, string Title, int? IntervalKm, int? IntervalMonths);

/// <summary>The owner accepts (or edits) an interval; only now does it raise reminders.</summary>
public sealed record ConfirmScheduleCommand(Guid ScheduleId, int? IntervalKm, int? IntervalMonths);

public sealed record DeleteScheduleCommand(Guid ScheduleId);

/// <param name="State">Null for a suggestion that is not confirmed yet (it never raises alarms).</param>
public sealed record MaintenancePlanItemDto(
    Guid ScheduleId,
    ServiceCategory Category,
    string Title,
    int? IntervalKm,
    int? IntervalMonths,
    bool IsConfirmed,
    MaintenanceState? State,
    int? DueAtKm,
    DateOnly? DueOn,
    int? KmLeft,
    int? DaysLeft,
    DateOnly? LastServiceDate,
    int? LastServiceKm,
    string? LastServiceTitle);

public sealed record MaintenancePlanDto(
    Guid VehicleId, int CurrentOdometerKm, IReadOnlyList<MaintenancePlanItemDto> Items, string? Explanation, bool AiUsed, string? Notice);

public sealed class ScheduleFieldsValidator : AbstractValidator<AddScheduleCommand>
{
    public ScheduleFieldsValidator()
    {
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x).Must(x => x.IntervalKm is not null || x.IntervalMonths is not null).WithMessage("Give an interval in kilometres, months, or both.");
        RuleFor(x => x.IntervalKm).InclusiveBetween(100, 500_000).When(x => x.IntervalKm is not null);
        RuleFor(x => x.IntervalMonths).InclusiveBetween(1, 120).When(x => x.IntervalMonths is not null);
    }
}

/// <summary>Loads a car's plan. Shared by the plan query and the commands that change it.</summary>
public sealed class MaintenancePlanBuilder(IMaintenanceRepository maintenance, IRecordRepository records, IClock clock)
{
    public async Task<MaintenancePlanDto> BuildAsync(Vehicle vehicle, CancellationToken ct)
    {
        var schedules = await maintenance.ListForVehicleAsync(vehicle.Id, ct);
        var services = await records.ListServicesAsync(vehicle.Id, ct);
        var items = schedules.Select(s =>
            {
                var last = services.Where(r => r.Category == s.Category).MaxBy(r => r.Date);
                var due = s.IsOwnerConfirmed
                    ? MaintenanceDue.Calculate(s, last?.Date, last?.OdometerKm.Value, vehicle.CurrentOdometerKm.Value, clock.Today)
                    : null;
                return new MaintenancePlanItemDto(s.Id, s.Category, s.Title, s.IntervalKm, s.IntervalMonths, s.IsOwnerConfirmed,
                    due?.State, due?.DueAtKm, due?.DueOn, due?.KmLeft, due?.DaysLeft, last?.Date, last?.OdometerKm.Value, last?.Title);
            })
            .OrderBy(i => i.IsConfirmed ? 0 : 1)
            .ThenBy(i => i.State switch { MaintenanceState.Overdue => 0, MaintenanceState.NoHistory => 1, MaintenanceState.DueSoon => 2, _ => 3 })
            .ThenBy(i => i.DaysLeft ?? int.MaxValue)
            .ThenBy(i => i.Title, StringComparer.Ordinal)
            .ToList();
        return new MaintenancePlanDto(vehicle.Id, vehicle.CurrentOdometerKm.Value, items, null, false, null);
    }

    /// <summary>The plan as plain lines for the AI (only confirmed items: suggestions are not facts yet).</summary>
    public static string Describe(Vehicle vehicle, MaintenancePlanDto plan)
    {
        var n = CultureInfo.InvariantCulture;
        var text = new StringBuilder($"Car: {vehicle.DisplayName}, odometer {plan.CurrentOdometerKm.ToString("N0", n)} km.\nPLAN:\n");
        foreach (var i in plan.Items.Where(i => i.IsConfirmed))
        {
            var every = string.Join(" or ", new[]
            {
                i.IntervalKm is { } km ? $"every {km.ToString("N0", n)} km" : null,
                i.IntervalMonths is { } m ? $"every {m} months" : null,
            }.Where(x => x is not null));
            var status = i.State switch
            {
                MaintenanceState.NoHistory => "never recorded",
                MaintenanceState.Overdue => $"OVERDUE{(i.KmLeft < 0 ? $" by {(-i.KmLeft!.Value).ToString("N0", n)} km" : string.Empty)}{(i.DaysLeft < 0 ? $" by {-i.DaysLeft} days" : string.Empty)}",
                MaintenanceState.DueSoon => $"due soon ({(i.KmLeft is { } k ? k.ToString("N0", n) + " km" : string.Empty)}{(i.KmLeft is not null && i.DaysLeft is not null ? " / " : string.Empty)}{(i.DaysLeft is { } d ? d + " days" : string.Empty)} left)",
                _ => "ok",
            };
            text.Append(n, $"- {i.Title} ({i.Category}), {every}: {status}")
                .AppendLine(i.LastServiceDate is { } last ? $"; last done {last:yyyy-MM-dd} at {i.LastServiceKm?.ToString("N0", n)} km" : string.Empty);
        }

        return text.ToString();
    }
}

public sealed class GetMaintenancePlanHandler(
    ICurrentUser currentUser, IVehicleRepository vehicles, MaintenancePlanBuilder builder, AiExplainer explainer)
    : IQueryHandler<GetMaintenancePlanQuery, Result<MaintenancePlanDto>>
{
    public async Task<Result<MaintenancePlanDto>> HandleAsync(GetMaintenancePlanQuery q, CancellationToken cancellationToken = default)
    {
        var vehicle = await vehicles.GetForOwnerAsync(q.VehicleId, currentUser.UserId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var plan = await builder.BuildAsync(vehicle, cancellationToken);
        if (!q.Explain || !plan.Items.Any(i => i.IsConfirmed))
        {
            return plan;
        }

        var words = await explainer.ExplainAsync(AiPrompts.MaintenancePlan, MaintenancePlanBuilder.Describe(vehicle, plan), cancellationToken);
        return plan with { Explanation = words.Text, AiUsed = words.AiUsed, Notice = words.Notice };
    }
}

public sealed class SuggestSchedulesHandler(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IReferenceDataRepository reference,
    IMaintenanceRepository maintenance,
    MaintenancePlanBuilder builder,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<SuggestSchedulesCommand, Result<MaintenancePlanDto>>
{
    public async Task<Result<MaintenancePlanDto>> HandleAsync(SuggestSchedulesCommand c, CancellationToken cancellationToken = default)
    {
        var vehicle = await vehicles.GetForOwnerAsync(c.VehicleId, currentUser.UserId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var existing = await maintenance.ListForVehicleAsync(vehicle.Id, cancellationToken);
        var added = 0;
        foreach (var t in await reference.ListIntervalTemplatesAsync(cancellationToken))
        {
            if (existing.Any(s => s.Category == t.Category && string.Equals(s.Title, t.Title, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            maintenance.Add(new MaintenanceSchedule(vehicle.Id, t.Category, t.Title, t.IntervalKm, t.IntervalMonths, isOwnerConfirmed: false));
            added++;
        }

        if (added > 0)
        {
            audit.Record(nameof(MaintenanceSchedule), vehicle.Id, $"Suggested:{added}", vehicle.Id);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return await builder.BuildAsync(vehicle, cancellationToken);
    }
}

public sealed class AddScheduleHandler(
    IValidator<AddScheduleCommand> validator,
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IMaintenanceRepository maintenance,
    MaintenancePlanBuilder builder,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<AddScheduleCommand, Result<MaintenancePlanDto>>
{
    public async Task<Result<MaintenancePlanDto>> HandleAsync(AddScheduleCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var vehicle = await vehicles.GetForOwnerAsync(c.VehicleId, currentUser.UserId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        // Typed in by the owner, so it is confirmed from the start.
        var schedule = new MaintenanceSchedule(vehicle.Id, c.Category, c.Title.Trim(), c.IntervalKm, c.IntervalMonths, isOwnerConfirmed: true);
        maintenance.Add(schedule);
        audit.Record(nameof(MaintenanceSchedule), schedule.Id, "Added", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await builder.BuildAsync(vehicle, cancellationToken);
    }
}

public sealed class ConfirmScheduleHandler(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IMaintenanceRepository maintenance,
    MaintenancePlanBuilder builder,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<ConfirmScheduleCommand, Result<MaintenancePlanDto>>
{
    public async Task<Result<MaintenancePlanDto>> HandleAsync(ConfirmScheduleCommand c, CancellationToken cancellationToken = default)
    {
        var schedule = await maintenance.GetAsync(c.ScheduleId, cancellationToken);
        var vehicle = schedule is null ? null : await vehicles.GetForOwnerAsync(schedule.VehicleId, currentUser.UserId, cancellationToken);
        if (schedule is null || vehicle is null)
        {
            return Error.NotFound("Schedule");
        }

        if (c.IntervalKm is < 100 or > 500_000 || c.IntervalMonths is < 1 or > 120)
        {
            return Error.Validation("Intervals must be 100–500,000 km and 1–120 months.");
        }

        schedule.Confirm(c.IntervalKm, c.IntervalMonths, clock.UtcNow); // throws (→ 409) when both are empty
        audit.Record(nameof(MaintenanceSchedule), schedule.Id, "Confirmed", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await builder.BuildAsync(vehicle, cancellationToken);
    }
}

public sealed class DeleteScheduleHandler(
    ICurrentUser currentUser, IVehicleRepository vehicles, IMaintenanceRepository maintenance, IAuditLog audit, IUnitOfWork unitOfWork)
    : ICommandHandler<DeleteScheduleCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteScheduleCommand c, CancellationToken cancellationToken = default)
    {
        var schedule = await maintenance.GetAsync(c.ScheduleId, cancellationToken);
        var vehicle = schedule is null ? null : await vehicles.GetForOwnerAsync(schedule.VehicleId, currentUser.UserId, cancellationToken);
        if (schedule is null || vehicle is null)
        {
            return Result.Failure(Error.NotFound("Schedule"));
        }

        maintenance.Remove(schedule);
        audit.Record(nameof(MaintenanceSchedule), schedule.Id, "Deleted", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---- Resale readiness (owner side of the buyer assistant) ----

/// <param name="Draft">Also ask the AI for a listing description written from the facts.</param>
public sealed record GetResaleReadinessQuery(Guid VehicleId, bool Draft = false);

public sealed record ReadinessCheckDto(string Code, bool Passed, string Title, string Detail);

/// <param name="Score">Share of checks passed, 0–100.</param>
public sealed record ResaleReadinessDto(int Score, IReadOnlyList<ReadinessCheckDto> Checks, string? ListingDraft, bool AiUsed, string? Notice);

/// <summary>What a buyer will look for, checked in C#: photo, papers, service history, invoices, gaps, odometer.</summary>
public sealed class GetResaleReadinessHandler(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IRecordRepository records,
    IDocumentRepository documents,
    IPassportRepository passports,
    ICostSummaryService costs,
    AiExplainer explainer,
    IClock clock) : IQueryHandler<GetResaleReadinessQuery, Result<ResaleReadinessDto>>
{
    /// <summary>At least this share of services should have an invoice or receipt attached.</summary>
    public const decimal InvoiceShare = 0.8m;

    public async Task<Result<ResaleReadinessDto>> HandleAsync(GetResaleReadinessQuery q, CancellationToken cancellationToken = default)
    {
        var owner = currentUser.UserId;
        var v = await vehicles.GetForOwnerAsync(q.VehicleId, owner, cancellationToken);
        if (v is null)
        {
            return Error.NotFound("Vehicle");
        }

        var services = await records.ListServicesAsync(v.Id, cancellationToken);
        var readings = await records.ListOdometerAsync(v.Id, cancellationToken);
        var docCounts = await documents.CountByRecordAsync(v.Id, cancellationToken);
        var shares = await passports.ListForVehicleAsync(v.Id, cancellationToken);
        var maintenance = services.Where(s => s.Type == ServiceType.Maintenance).OrderBy(s => s.Date).ToList();
        var withDocs = services.Count(s => docCounts.TryGetValue(s.Id, out var n) && n > 0);
        var gaps = Gaps(maintenance, clock.Today);
        var flagged = readings.Count(r => r.IsFlagged);
        var n = CultureInfo.InvariantCulture;

        List<ReadinessCheckDto> checks =
        [
            new("photo", v.PhotoKey is not null, "Car photo", v.PhotoKey is not null ? "A photo is on the profile." : "Add a clear photo of the car."),
            new("registration", v.RegistrationNo is not null, "Registration number",
                v.RegistrationNo is not null ? $"Registration {v.RegistrationNo} is recorded." : "Record the registration number; buyers check it against the papers."),
            new("service_history", maintenance.Count > 0, "Service history",
                maintenance.Count > 0 ? $"{maintenance.Count} maintenance service(s) recorded, the latest on {maintenance[^1].Date.ToString("d MMM yyyy", n)}." : "No maintenance services recorded yet."),
            new("invoices", services.Count > 0 && withDocs >= Math.Ceiling(services.Count * InvoiceShare), "Invoices attached",
                services.Count == 0 ? "No services to support with invoices." : $"{withDocs} of {services.Count} services have an invoice or receipt attached{(withDocs < services.Count ? "; attach the missing ones to show they are real" : string.Empty)}."),
            new("no_gaps", maintenance.Count > 0 && gaps.Count == 0, "No long gaps",
                gaps.Count == 0 ? (maintenance.Count > 0 ? "No gap longer than 6 months between services." : "Needs service history first.") : $"Gaps longer than 6 months: {string.Join("; ", gaps)}."),
            new("odometer", flagged == 0, "Odometer consistent",
                flagged == 0 ? $"{readings.Count} readings, none lower than the one before." : $"{flagged} reading(s) are lower than the one before; explain or correct them."),
            new("passport", shares.Any(s => s.IsActive(clock.UtcNow)), "Passport link",
                shares.Any(s => s.IsActive(clock.UtcNow)) ? "An active passport link can be shared with buyers." : "Create a passport link to share with buyers."),
        ];
        var score = (int)Math.Round(checks.Count(c => c.Passed) * 100.0 / checks.Count);

        AiExplanation? draft = null;
        if (q.Draft)
        {
            var c = await costs.GetAsync(owner, v.Id, cancellationToken);
            var facts = AiPrompts.DescribeVehicle(v, c) + "\n" + string.Join('\n', checks.Select(x => $"- {x.Title}: {x.Detail}")) +
                        "\nServices: " + string.Join("; ", services.OrderByDescending(s => s.Date).Take(8).Select(s => $"{s.Date:yyyy-MM} {s.Title}"));
            draft = await explainer.ExplainAsync(AiPrompts.ResaleListing, facts, cancellationToken);
        }

        return new ResaleReadinessDto(score, checks, draft?.Text, draft?.AiUsed ?? false, draft?.Notice);
    }

    /// <summary>Periods of more than 6 months without maintenance (between services, and since the last one).</summary>
    private static List<string> Gaps(IReadOnlyList<ServiceRecord> maintenance, DateOnly today)
    {
        var gaps = new List<string>();
        var points = maintenance.Select(s => s.Date).Append(today).ToList();
        for (var i = 1; i < points.Count; i++)
        {
            if (points[i - 1].AddMonths(6) < points[i])
            {
                gaps.Add($"{points[i - 1]:MMM yyyy} to {(i == points.Count - 1 ? "now" : points[i].ToString("MMM yyyy", CultureInfo.InvariantCulture))}");
            }
        }

        return gaps;
    }
}
