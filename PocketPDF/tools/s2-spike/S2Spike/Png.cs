using System.Buffers.Binary;
using System.IO.Compression;
namespace S2Spike;

internal static class Png
{
    public static void Save(string path, byte[] bgra, int width, int height)
    {
        using var file = File.Create(path);
        file.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width); BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; header[9] = 2;                       // 8-bit RGB
        Chunk(file, "IHDR", header);
        var data = new MemoryStream();
        using (var z = new ZLibStream(data, CompressionLevel.Fastest, leaveOpen: true))
            for (var y = 0; y < height; y++)
            {
                var row = new byte[1 + width * 3];
                for (var x = 0; x < width; x++) { var p = (y * width + x) * 4; row[1 + x * 3] = bgra[p + 2]; row[2 + x * 3] = bgra[p + 1]; row[3 + x * 3] = bgra[p]; }
                z.Write(row);
            }
        Chunk(file, "IDAT", data.ToArray());
        Chunk(file, "IEND", []);
    }
    private static void Chunk(Stream s, string type, byte[] data)
    {
        var all = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        var n = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(n, data.Length); s.Write(n); s.Write(all);
        var crc = 0xFFFFFFFFu;
        foreach (var b in all) { crc ^= b; for (var k = 0; k < 8; k++) crc = (crc >> 1) ^ (0xEDB88320u & (uint)-(int)(crc & 1)); }
        BinaryPrimitives.WriteUInt32BigEndian(n, ~crc); s.Write(n);
    }
}
