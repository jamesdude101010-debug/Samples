using System.Buffers.Binary;
using System.Security.Cryptography;

namespace SwiftFetch.TestServer;

/// <summary>
/// Deterministic pseudo-random content addressed by byte offset, so the server can serve (and tests can verify)
/// files of any size without storing them.
/// </summary>
public static class ContentGenerator
{
    private static ulong Mix(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    /// <summary>Fills <paramref name="dst"/> with the bytes at [offset, offset+dst.Length) of the stream identified by <paramref name="seed"/>.</summary>
    public static void Fill(Span<byte> dst, long offset, int seed)
    {
        ulong s = (ulong)seed * 0x100000001B3UL;
        int i = 0;
        Span<byte> word = stackalloc byte[8];
        while (i < dst.Length)
        {
            long abs = offset + i;
            ulong block = (ulong)(abs >> 3);
            int within = (int)(abs & 7);
            BinaryPrimitives.WriteUInt64LittleEndian(word, Mix(block ^ s));
            int n = Math.Min(8 - within, dst.Length - i);
            word.Slice(within, n).CopyTo(dst.Slice(i, n));
            i += n;
        }
    }

    public static byte[] Bytes(long length, int seed, long offset = 0)
    {
        var b = new byte[length];
        Fill(b, offset, seed);
        return b;
    }

    public static string Sha256Hex(long length, int seed)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buf = new byte[1 << 20];
        for (long off = 0; off < length; off += buf.Length)
        {
            int n = (int)Math.Min(buf.Length, length - off);
            Fill(buf.AsSpan(0, n), off, seed);
            h.AppendData(buf, 0, n);
        }
        return Convert.ToHexString(h.GetHashAndReset());
    }

    public static string Sha256HexOfFile(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        return Convert.ToHexString(SHA256.HashData(fs));
    }
}
