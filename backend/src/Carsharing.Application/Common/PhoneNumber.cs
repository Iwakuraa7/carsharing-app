using System.Diagnostics.CodeAnalysis;

namespace Carsharing.Application.Common;

/// <summary>Kyrgyz phone numbers, normalised to E.164: +996 followed by 9 digits.</summary>
public static class PhoneNumber
{
    private const string CountryCode = "996";
    private const int LocalLength = 9;

    /// <summary>
    /// Accepts the usual ways people type a number: "+996 555 123 456", "996555123456",
    /// "0555 12-34-56" or "555123456".
    /// </summary>
    public static bool TryNormalize(string? input, [NotNullWhen(true)] out string? normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(input)) return false;

        var trimmed = input.Trim();
        if (trimmed.Count(c => c == '+') > 1 || (trimmed.Contains('+') && !trimmed.StartsWith('+')))
            return false;

        if (trimmed.Any(c => !char.IsDigit(c) && c is not ('+' or ' ' or '-' or '(' or ')')))
            return false;

        var digits = new string(trimmed.Where(char.IsDigit).ToArray());

        string local;
        if (digits.Length == CountryCode.Length + LocalLength && digits.StartsWith(CountryCode))
            local = digits[CountryCode.Length..];
        else if (trimmed.StartsWith('+'))
            return false; // a "+" number must carry the 996 country code
        else if (digits.Length == LocalLength + 1 && digits[0] == '0')
            local = digits[1..];
        else if (digits.Length == LocalLength)
            local = digits;
        else
            return false;

        if (local[0] == '0') return false;

        normalized = $"+{CountryCode}{local}";
        return true;
    }
}
