namespace Piston.Domain.Common;

/// <summary>Tiny argument checks shared by entity constructors. Keeps rule checks one line each.</summary>
internal static class Guard
{
    public static string Required(string? value, string name, int maxLength = 200)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException("required", $"{name} is required.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new DomainException("too_long", $"{name} must be at most {maxLength} characters.");
        }

        return trimmed;
    }

    public static string? Optional(string? value, string name, int maxLength = 200)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new DomainException("too_long", $"{name} must be at most {maxLength} characters.");
        }

        return trimmed;
    }

    public static Guid NotEmpty(Guid value, string name) =>
        value == Guid.Empty ? throw new DomainException("required", $"{name} is required.") : value;

    public static decimal Positive(decimal value, string name) =>
        value <= 0 ? throw new DomainException("must_be_positive", $"{name} must be greater than zero.") : value;
}
