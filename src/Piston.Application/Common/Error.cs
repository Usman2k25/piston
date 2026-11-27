namespace Piston.Application.Common;

/// <summary>Kinds of expected failure. The API maps each kind to one HTTP status code.</summary>
public enum ErrorType
{
    Validation,
    NotFound,
    Forbidden,
    Conflict,
    Unauthorized,
}

/// <summary>An expected failure (not an exception): a code for programs, a message for people.</summary>
public sealed record Error(ErrorType Type, string Code, string Message, IReadOnlyDictionary<string, string[]>? Details = null)
{
    public static Error Validation(string message, IReadOnlyDictionary<string, string[]>? details = null) =>
        new(ErrorType.Validation, "validation_failed", message, details);

    public static Error NotFound(string what) =>
        new(ErrorType.NotFound, "not_found", $"{what} was not found.");

    public static Error Forbidden(string message = "You are not allowed to do this.") =>
        new(ErrorType.Forbidden, "forbidden", message);

    public static Error Unauthorized(string message = "Sign in again.") =>
        new(ErrorType.Unauthorized, "unauthorized", message);

    public static Error Conflict(string code, string message) =>
        new(ErrorType.Conflict, code, message);
}
