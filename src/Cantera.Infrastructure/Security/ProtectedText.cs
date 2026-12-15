using System.Globalization;
using Cantera.Application.Abstractions;

namespace Cantera.Infrastructure.Security;

/// <summary>
/// S-02. Application-level encryption for free-text and numeric health values. The payload carries
/// a versioned prefix so a row written before encryption existed (plain text) keeps reading as is,
/// while every new write is AES-GCM sealed with the application key ring.
/// </summary>
public static class ProtectedText
{
    private const string TextPrefix = "enc:v1:";
    private const string NumberPrefix = "num:v1:";

    public static string Protect(ISecretProtector protector, string value) =>
        TextPrefix + Convert.ToBase64String(protector.Protect(value));

    public static string? ProtectNullable(ISecretProtector protector, string? value) =>
        value is null ? null : Protect(protector, value);

    public static string ProtectNumber(ISecretProtector protector, decimal value) =>
        NumberPrefix + Convert.ToBase64String(
            protector.Protect(value.ToString(CultureInfo.InvariantCulture)));

    public static string Reveal(ISecretProtector protector, string value) =>
        value.StartsWith(TextPrefix, StringComparison.Ordinal)
            ? protector.Unprotect(Convert.FromBase64String(value[TextPrefix.Length..]))
            : value;

    public static string? RevealNullable(ISecretProtector protector, string? value) =>
        value is null ? null : Reveal(protector, value);

    public static bool TryRevealNumber(ISecretProtector protector, string? value, out decimal number)
    {
        number = 0;

        if (value is null || !value.StartsWith(NumberPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var plain = protector.Unprotect(Convert.FromBase64String(value[NumberPrefix.Length..]));
        return decimal.TryParse(plain, NumberStyles.Number, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>
    /// Splits the stored answer back into the shape the views and resolver know: a new numeric
    /// answer travels sealed in text_value (the number column is numeric and cannot hold a
    /// ciphertext), an old numeric answer sits in number_value, and text keeps its prefix.
    /// </summary>
    public static (string? Text, decimal? Number) DecodeAnswer(
        ISecretProtector protector, string? textValue, decimal? numberValue)
    {
        if (TryRevealNumber(protector, textValue, out var number))
        {
            return (null, number);
        }

        return (RevealNullable(protector, textValue), numberValue);
    }
}
