using FluentValidation;
using System.Text.RegularExpressions;

namespace Piston.Application.Common;

/// <summary>
/// Checks and tidy-ups for Pakistani data: mobile numbers, CNIC, number plates and names.
/// Every form uses the same rules, so random digits cannot be saved anywhere.
/// </summary>
public static partial class PkFormats
{
    /// <summary>Mobile numbers: 03XX-XXXXXXX (also accepts +92 3XX XXXXXXX). Returns the tidy form or null.</summary>
    public static string? NormalisePhone(string? input)
    {
        var digits = new string((input ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("92", StringComparison.Ordinal) && digits.Length == 12)
        {
            digits = "0" + digits[2..];
        }

        return digits.Length == 11 && MobileDigits().IsMatch(digits) ? $"{digits[..4]}-{digits[4..]}" : null;
    }

    /// <summary>CNIC: 13 digits, first digit 1-7 (province), shown as 12345-1234567-1.</summary>
    public static string? NormaliseCnic(string? input)
    {
        var digits = new string((input ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return digits.Length == 13 && digits[0] is >= '1' and <= '7' ? $"{digits[..5]}-{digits[5..12]}-{digits[12]}" : null;
    }

    /// <summary>Number plate such as LEA-18-4521 or ABC-123. Returns upper-case with dashes, or null.</summary>
    public static string? NormalisePlate(string? input)
    {
        var text = Regex.Replace((input ?? string.Empty).Trim().ToUpperInvariant(), @"[\s\-]+", "-");
        return PlatePattern().IsMatch(text) ? text : null;
    }

    public static bool IsPersonName(string? input) => !string.IsNullOrWhiteSpace(input) && NamePattern().IsMatch(input.Trim());

    public static bool IsLicenceNo(string? input) => !string.IsNullOrWhiteSpace(input) && LicencePattern().IsMatch(input.Trim());

    [GeneratedRegex(@"^03\d{9}$")]
    private static partial Regex MobileDigits();

    [GeneratedRegex(@"^[A-Z]{2,4}-(\d{2}-)?\d{1,4}$")]
    private static partial Regex PlatePattern();

    [GeneratedRegex(@"^[\p{L}][\p{L} .'\-]{1,98}$")]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9\-/ ]{4,24}$")]
    private static partial Regex LicencePattern();
}

/// <summary>FluentValidation rules that use <see cref="PkFormats"/>.</summary>
public static class PkRules
{
    public static IRuleBuilderOptions<T, string> PkPhone<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(v => PkFormats.NormalisePhone(v) is not null).WithMessage("Enter a valid mobile number, e.g. 0300-1234567.");

    public static IRuleBuilderOptions<T, string?> PkCnic<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(v => PkFormats.NormaliseCnic(v) is not null).WithMessage("Enter a valid 13-digit CNIC, e.g. 35202-1234567-1.");

    public static IRuleBuilderOptions<T, string?> PkPlate<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(v => PkFormats.NormalisePlate(v) is not null).WithMessage("Enter a valid number plate, e.g. LEA-18-4521.");

    public static IRuleBuilderOptions<T, string> PkName<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(PkFormats.IsPersonName).WithMessage("Use letters only (no digits or symbols).");

    public static IRuleBuilderOptions<T, string?> PkLicence<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(PkFormats.IsLicenceNo).WithMessage("Enter a valid licence number (5-25 letters and digits).");
}
