using System.Buffers.Binary;
using System.IO.Compression;

namespace RazorPagesMovie.Data;

// The browser supplies only a fixed square of RGBA pixels. Never store the
// uploaded file, its metadata, an external URL or user-supplied markup.
public static class DeskLogo
{
    public const int Side = 96;
    public static string? Encode(string? pixels)
    {
        const int stride = Side * 4;
        if (pixels?.Length != stride * Side / 3 * 4) return null;
        var rgba = new byte[stride * Side];
        if (!Convert.TryFromBase64String(pixels, rgba, out int length) || length != rgba.Length) return null;
        using var png = new MemoryStream();
        png.Write([137,80,78,71,13,10,26,10]);
        Chunk(png, "IHDR"u8, [0,0,0,Side,0,0,0,Side,8,6,0,0,0]);
        using var image = new MemoryStream();
        using (var z = new ZLibStream(image, CompressionLevel.Fastest, true))
            for (var y = 0; y < Side; y++) {
                z.WriteByte(0);
                z.Write(rgba, y * stride, stride);
            }
        Chunk(png, "IDAT"u8, image.ToArray());
        Chunk(png, "IEND"u8, []);
        return "data:image/png;base64," + Convert.ToBase64String(png.ToArray());
    }

    static void Chunk(MemoryStream png, ReadOnlySpan<byte> kind, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        int start = (int)png.Position;
        png.Write(kind);
        png.Write(data);
        uint crc = uint.MaxValue;
        foreach (byte b in png.GetBuffer().AsSpan(start, 4 + data.Length)) {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) == 1 ? (crc >> 1) ^ 0xedb88320u : crc >> 1;
        }
        BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
        png.Write(number);
    }
}
