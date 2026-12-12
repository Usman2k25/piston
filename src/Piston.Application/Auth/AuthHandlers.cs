using FluentValidation;
using Piston.Application.Common;

namespace Piston.Application.Auth;

public sealed class RegisterValidator : AbstractValidator<RegisterCommand>
{
    public RegisterValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(128)
            .Matches("[0-9]").WithMessage("Password must contain a digit.")
            .Matches("[a-zA-Z]").WithMessage("Password must contain a letter.");
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100).PkName();
        RuleFor(x => x.City).MaximumLength(60);
        RuleFor(x => x.AccountType).Must(t => t is "Owner" or "Customer").WithMessage("Choose Customer or Mechanic / Owner.");
        RuleFor(x => x.Phone!).PkPhone().When(x => !string.IsNullOrWhiteSpace(x.Phone));
        RuleFor(x => x.Phone).NotEmpty().When(x => x.AccountType == "Customer").WithMessage("Phone number is required.");
        RuleFor(x => x.City).NotEmpty().When(x => x.AccountType == "Customer").WithMessage("Choose your city.");
        RuleFor(x => x.Cnic).PkCnic().When(x => !string.IsNullOrWhiteSpace(x.Cnic));
        RuleFor(x => x.Cnic).NotEmpty().When(x => x.AccountType == "Customer").WithMessage("CNIC is required to rent a car.");
        RuleFor(x => x.LicenceNo).PkLicence().When(x => !string.IsNullOrWhiteSpace(x.LicenceNo));
        RuleFor(x => x.LicenceNo).NotEmpty().When(x => x.AccountType == "Customer").WithMessage("Driving licence number is required to rent a car.");
    }
}

public sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

/// <summary>Creates an Owner account and signs it in.</summary>
public sealed class RegisterHandler(IValidator<RegisterCommand> validator, IAuthService auth)
    : ICommandHandler<RegisterCommand, Result<AuthTokens>>
{
    public async Task<Result<AuthTokens>> HandleAsync(RegisterCommand command, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is { } error)
        {
            return error;
        }

        return await auth.RegisterOwnerAsync(command, cancellationToken);
    }
}

public sealed class LoginHandler(IValidator<LoginCommand> validator, IAuthService auth)
    : ICommandHandler<LoginCommand, Result<AuthTokens>>
{
    public async Task<Result<AuthTokens>> HandleAsync(LoginCommand command, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is { } error)
        {
            return error;
        }

        return await auth.LoginAsync(command, cancellationToken);
    }
}

public sealed class RefreshHandler(IAuthService auth) : ICommandHandler<RefreshCommand, Result<AuthTokens>>
{
    public async Task<Result<AuthTokens>> HandleAsync(RefreshCommand command, CancellationToken cancellationToken = default) =>
        string.IsNullOrWhiteSpace(command.RefreshToken)
            ? Error.Validation("Refresh token is required.")
            : await auth.RefreshAsync(command.RefreshToken, cancellationToken);
}

public sealed class LogoutHandler(IAuthService auth) : ICommandHandler<LogoutCommand, Result>
{
    public async Task<Result> HandleAsync(LogoutCommand command, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            await auth.RevokeAsync(command.RefreshToken, cancellationToken);
        }

        return Result.Success();
    }
}

public sealed record GetMeQuery;

/// <summary>Returns the profile of whoever holds the access token.</summary>
public sealed class GetMeHandler(ICurrentUser currentUser, IAuthService auth) : IQueryHandler<GetMeQuery, Result<UserProfile>>
{
    public Task<Result<UserProfile>> HandleAsync(GetMeQuery query, CancellationToken cancellationToken = default) =>
        auth.GetProfileAsync(currentUser.UserId, cancellationToken);
}

public sealed class UpdateProfileValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileValidator()
    {
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.City).MaximumLength(60);
        RuleFor(x => x.Phone!).PkPhone().When(x => !string.IsNullOrWhiteSpace(x.Phone));
        RuleFor(x => x.Cnic).PkCnic().When(x => !string.IsNullOrWhiteSpace(x.Cnic));
        RuleFor(x => x.LicenceNo).PkLicence().When(x => !string.IsNullOrWhiteSpace(x.LicenceNo));
    }
}

/// <summary>Saves the caller's own name, city and reseller flag. Nobody can edit another user's profile.</summary>
public sealed class UpdateProfileHandler(IValidator<UpdateProfileCommand> validator, ICurrentUser currentUser, IAuthService auth)
    : ICommandHandler<UpdateProfileCommand, Result<UserProfile>>
{
    public async Task<Result<UserProfile>> HandleAsync(UpdateProfileCommand command, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is { } error)
        {
            return error;
        }

        return await auth.UpdateProfileAsync(currentUser.UserId, command, cancellationToken);
    }
}
