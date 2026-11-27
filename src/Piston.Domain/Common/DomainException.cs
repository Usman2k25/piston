namespace Piston.Domain.Common;

/// <summary>
/// Thrown when code asks an entity to break a business rule (for example selling a car twice).
/// Handlers validate input first, so reaching this means a rule, not bad input, was broken.
/// The API turns it into a 409 ProblemDetails carrying <see cref="Code"/>.
/// </summary>
public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
