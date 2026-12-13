namespace PocketPDF.Presentation.Services;

public sealed record AppEnvironment(string Version, string DataFolder, string LogFolder, bool IsPortable);
