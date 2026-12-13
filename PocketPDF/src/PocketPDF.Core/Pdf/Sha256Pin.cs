using System.Security.Cryptography;

namespace PocketPDF.Core.Pdf;

/// <summary>
/// A validated, normalised (lower-case) SHA-256 value. There is no way to make one from anything but exactly 64 hexadecimal
/// characters, so "no hash" and "malformed hash" cannot be mistaken for "verified".
/// </summary>
public readonly record struct Sha256Pin
{
    public string Value { get; }
    private Sha256Pin(string value) => Value = value;

    public static bool TryParse(string? text, out Sha256Pin pin)
    {
        pin = default;
        if (text is null || text.Length != 64) return false;
        foreach (var c in text) if (!char.IsAsciiHexDigit(c)) return false;
        pin = new Sha256Pin(text.ToLowerInvariant());
        return true;
    }

    public static Sha256Pin Parse(string? text) =>
        TryParse(text, out var pin) ? pin : throw new ArgumentException("An expected SHA-256 of exactly 64 hexadecimal characters is required.");

    public static string Compute(Stream stream) => Convert.ToHexStringLower(SHA256.HashData(stream));

    public override string ToString() => Value;
}
