using FluentValidation;

namespace Piston.Application.Common;

public static class ValidationExtensions
{
    /// <summary>
    /// Runs a FluentValidation validator and returns a Validation <see cref="Error"/> with
    /// per-field messages, or null when the input is valid.
    /// </summary>
    public static async Task<Error?> ValidateToErrorAsync<T>(this IValidator<T> validator, T instance, CancellationToken cancellationToken = default)
    {
        var result = await validator.ValidateAsync(instance, cancellationToken);
        if (result.IsValid)
        {
            return null;
        }

        var details = result.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

        return Error.Validation("One or more fields are invalid.", details);
    }
}
