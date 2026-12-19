namespace PocketPDF.Core.Pdf;

/// <summary>Limits on what an opened document and the password for it may look like. A refused value is an error, never "unlimited".</summary>
public static class DocumentLimits
{
    /// <summary>Real documents rarely pass a few thousand pages. Beyond this a file is far more likely damaged or hostile, and the viewer keeps a thumbnail slot per page.</summary>
    public const int MaxPages = 50_000;

    /// <summary>PDF passwords are used up to 127 bytes by the strongest scheme; this leaves room for any real password and stops absurd input.</summary>
    public const int MaxPasswordChars = 512;

    /// <summary>Null and empty mean "no password". A NUL character would silently shorten the password when it is handed to PDFium, so it is refused.</summary>
    public static bool IsValidPassword(string? password) => password is null || (password.Length <= MaxPasswordChars && !password.Contains('\0'));
}
