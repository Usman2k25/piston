using Piston.Application.Auth;
using Piston.Application.Common;

namespace Piston.Application.Tests.Auth;

public class AuthValidatorTests
{
    private readonly RegisterValidator _validator = new();

    [Theory]
    [InlineData("short1")]       // too short
    [InlineData("onlyletters")]  // no digit
    [InlineData("1234567890")]   // no letter
    public async Task Weak_passwords_are_rejected(string password)
    {
        var error = await _validator.ValidateToErrorAsync(new RegisterCommand("a@b.pk", password, "Ali", null, false));

        Assert.NotNull(error);
        Assert.Contains("Password", error.Details!.Keys);
    }

    [Fact]
    public async Task A_good_registration_passes()
    {
        var error = await _validator.ValidateToErrorAsync(new RegisterCommand("ali@example.pk", "civic2019", "Ali", "Lahore", true));

        Assert.Null(error);
    }

    [Fact]
    public async Task Bad_email_is_rejected()
    {
        var error = await _validator.ValidateToErrorAsync(new RegisterCommand("not-an-email", "civic2019", "Ali", null, false));

        Assert.Contains("Email", error!.Details!.Keys);
    }

    [Fact]
    public async Task Refresh_without_a_token_is_a_validation_error_and_never_calls_the_service()
    {
        var result = await new RefreshHandler(new ThrowingAuthService()).HandleAsync(new RefreshCommand(" "));

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
    }

    private sealed class ThrowingAuthService : IAuthService
    {
        public Task<Result<AuthTokens>> RegisterOwnerAsync(RegisterCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<AuthTokens>> LoginAsync(LoginCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<AuthTokens>> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task RevokeAsync(string refreshToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<UserProfile>> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<UserProfile>> UpdateProfileAsync(Guid userId, UpdateProfileCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
