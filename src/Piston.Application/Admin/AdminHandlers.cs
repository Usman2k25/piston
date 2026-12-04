using FluentValidation;
using Piston.Application.Common;
using Piston.Domain.Records;
using Piston.Domain.ReferenceData;

namespace Piston.Application.Admin;

// The Admin role: read-only list of users, and the reference data every owner's forms use (makes/models and the
// suggested service intervals copied to new cars). Admins can never change an owner's records.

/// <summary>A row of the admin's user list (no password data, no records).</summary>
public sealed record UserSummary(
    Guid Id, string Email, string DisplayName, string? City, bool IsReseller, IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt, int Vehicles, bool IsLockedOut);

/// <summary>Port: reads accounts. Implemented in Infrastructure with ASP.NET Core Identity.</summary>
public interface IUserDirectory
{
    Task<IReadOnlyList<UserSummary>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>Port: changes reference data (tracked loads). Reads for forms stay on <see cref="IReferenceDataRepository"/>.</summary>
public interface IReferenceDataEditor
{
    Task<VehicleMake?> GetMakeAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> MakeNameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken = default);

    Task<ServiceIntervalTemplate?> GetIntervalAsync(Guid id, CancellationToken cancellationToken = default);

    void Add(VehicleMake make);

    void Remove(VehicleMake make);

    void Add(ServiceIntervalTemplate template);

    void Remove(ServiceIntervalTemplate template);
}

public sealed record ListUsersQuery;

public sealed record SaveMakeCommand(Guid? Id, string Name, IReadOnlyList<string> Models);

public sealed record DeleteMakeCommand(Guid Id);

public sealed record ListIntervalsQuery;

public sealed record SaveIntervalCommand(Guid? Id, ServiceCategory Category, string Title, int? IntervalKm, int? IntervalMonths);

public sealed record DeleteIntervalCommand(Guid Id);

public sealed record IntervalDto(Guid Id, ServiceCategory Category, string Title, int? IntervalKm, int? IntervalMonths)
{
    public static IntervalDto From(ServiceIntervalTemplate t) => new(t.Id, t.Category, t.Title, t.IntervalKm, t.IntervalMonths);
}

public sealed class SaveMakeValidator : AbstractValidator<SaveMakeCommand>
{
    public SaveMakeValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Models).NotNull();
        RuleForEach(x => x.Models).MaximumLength(60);
        RuleFor(x => x.Models.Count).LessThanOrEqualTo(100).When(x => x.Models is not null).WithName("Models");
    }
}

public sealed class SaveIntervalValidator : AbstractValidator<SaveIntervalCommand>
{
    public SaveIntervalValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.IntervalKm).InclusiveBetween(100, 500_000).When(x => x.IntervalKm is not null);
        RuleFor(x => x.IntervalMonths).InclusiveBetween(1, 120).When(x => x.IntervalMonths is not null);
        RuleFor(x => x).Must(x => x.IntervalKm is not null || x.IntervalMonths is not null)
            .WithName("IntervalKm").WithMessage("Give an interval in kilometres, months, or both.");
    }
}

public sealed class ListUsersHandler(IUserDirectory directory) : IQueryHandler<ListUsersQuery, Result<IReadOnlyList<UserSummary>>>
{
    public async Task<Result<IReadOnlyList<UserSummary>>> HandleAsync(ListUsersQuery query, CancellationToken cancellationToken = default) =>
        Result<IReadOnlyList<UserSummary>>.Success(await directory.ListAsync(cancellationToken));
}

/// <summary>Adds a make (Id null) or renames it and replaces its model list.</summary>
public sealed class SaveMakeHandler(
    IValidator<SaveMakeCommand> validator, IReferenceDataEditor editor, IAuditLog audit, IUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<SaveMakeCommand, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(SaveMakeCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        if (await editor.MakeNameTakenAsync(c.Name.Trim(), c.Id, cancellationToken))
        {
            return Error.Conflict("make_exists", $"{c.Name.Trim()} is already in the list.");
        }

        VehicleMake make;
        if (c.Id is { } id)
        {
            if (await editor.GetMakeAsync(id, cancellationToken) is not { } existing)
            {
                return Error.NotFound("Make");
            }

            make = existing;
            make.Rename(c.Name, clock.UtcNow);
        }
        else
        {
            make = new VehicleMake(c.Name.Trim());
            editor.Add(make);
        }

        make.SetModels(c.Models, clock.UtcNow);
        audit.Record(nameof(VehicleMake), make.Id, c.Id is null ? "Created" : "Updated");
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return make.Id;
    }
}

/// <summary>Removes a make from the pick list. Cars keep their make and model as text, so none of them changes.</summary>
public sealed class DeleteMakeHandler(IReferenceDataEditor editor, IAuditLog audit, IUnitOfWork unitOfWork)
    : ICommandHandler<DeleteMakeCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteMakeCommand c, CancellationToken cancellationToken = default)
    {
        if (await editor.GetMakeAsync(c.Id, cancellationToken) is not { } make)
        {
            return Result.Failure(Error.NotFound("Make"));
        }

        editor.Remove(make);
        audit.Record(nameof(VehicleMake), make.Id, "Deleted");
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed class ListIntervalsHandler(IReferenceDataRepository referenceData) : IQueryHandler<ListIntervalsQuery, Result<IReadOnlyList<IntervalDto>>>
{
    public async Task<Result<IReadOnlyList<IntervalDto>>> HandleAsync(ListIntervalsQuery query, CancellationToken cancellationToken = default)
    {
        var list = await referenceData.ListIntervalTemplatesAsync(cancellationToken);
        return Result<IReadOnlyList<IntervalDto>>.Success(list.Select(IntervalDto.From).ToList());
    }
}

/// <summary>
/// Adds or edits a suggested interval. Only cars added afterwards get it as a suggestion; schedules already on
/// cars belong to their owners and are never changed by the admin.
/// </summary>
public sealed class SaveIntervalHandler(
    IValidator<SaveIntervalCommand> validator, IReferenceDataEditor editor, IAuditLog audit, IUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<SaveIntervalCommand, Result<IntervalDto>>
{
    public async Task<Result<IntervalDto>> HandleAsync(SaveIntervalCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        ServiceIntervalTemplate template;
        if (c.Id is { } id)
        {
            if (await editor.GetIntervalAsync(id, cancellationToken) is not { } existing)
            {
                return Error.NotFound("Interval");
            }

            template = existing;
            template.Update(c.Category, c.Title.Trim(), c.IntervalKm, c.IntervalMonths, clock.UtcNow);
        }
        else
        {
            template = new ServiceIntervalTemplate(c.Category, c.Title.Trim(), c.IntervalKm, c.IntervalMonths);
            editor.Add(template);
        }

        audit.Record(nameof(ServiceIntervalTemplate), template.Id, c.Id is null ? "Created" : "Updated");
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return IntervalDto.From(template);
    }
}

public sealed class DeleteIntervalHandler(IReferenceDataEditor editor, IAuditLog audit, IUnitOfWork unitOfWork)
    : ICommandHandler<DeleteIntervalCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteIntervalCommand c, CancellationToken cancellationToken = default)
    {
        if (await editor.GetIntervalAsync(c.Id, cancellationToken) is not { } template)
        {
            return Result.Failure(Error.NotFound("Interval"));
        }

        editor.Remove(template);
        audit.Record(nameof(ServiceIntervalTemplate), template.Id, "Deleted");
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
