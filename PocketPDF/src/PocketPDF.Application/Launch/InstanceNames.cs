using System.Security.Cryptography;
using System.Text;

namespace PocketPDF.Application.Launch;

/// <summary>Names shared by the first instance and later launches. Both derive from the data folder, so a portable copy and an installed copy do not talk to each other.</summary>
public static class InstanceNames
{
    private static string Hash(string dataFolder) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dataFolder.ToUpperInvariant())))[..24];

    public static string Mutex(string dataFolder) => $@"Local\PocketPDF-{Hash(dataFolder)}";

    /// <summary>A local named pipe (never a network endpoint). The pipe name carries no path or file information.</summary>
    public static string Pipe(string dataFolder) => $"PocketPDF-open-{Hash(dataFolder)}";
}
