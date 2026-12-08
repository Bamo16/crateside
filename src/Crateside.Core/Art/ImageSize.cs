namespace Crateside.Core.Art;

/// <summary>Reads a picture's size from its header, for the shapes an embedded cover comes in.</summary>
internal static class ImageSize
{
    private const double MinAspect = 0.9;
    private const double MaxAspect = 1.1;

    /// <summary>
    /// Whether the picture's width over height is within 0.9 to 1.1 (ADR 0118). A picture whose size
    /// cannot be read counts as square, so an odd format is never demoted on a guess.
    /// </summary>
    public static bool IsRoughlySquare(string path)
    {
        try
        {
            return Read(path) is not var (width, height)
                || height is 0
                || (double)width / height is >= MinAspect and <= MaxAspect;
        }
        catch (IOException)
        {
            return true;
        }
    }

    internal static (int Width, int Height)? Read(string path)
    {
        using var stream = File.OpenRead(path);
        var head = new byte[32];
        var read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);

        if (read >= 24 && head[0] is 0x89 && head[1] is 0x50)
            return (BigEndian(head, 16), BigEndian(head, 20));

        if (read >= 4 && head[0] is 0xFF && head[1] is 0xD8)
            return Jpeg(stream);

        if (read >= 30 && head[0] is (byte)'R' && head[8] is (byte)'W')
            return WebP(head);

        return null;
    }

    private static int BigEndian(byte[] b, int at) =>
        (b[at] << 24) | (b[at + 1] << 16) | (b[at + 2] << 8) | b[at + 3];

    private static (int, int)? Jpeg(Stream stream)
    {
        stream.Position = 2;
        var segment = new byte[7];

        while (true)
        {
            int marker;

            do marker = stream.ReadByte();
            while (marker is not 0xFF and not -1);

            do marker = stream.ReadByte();
            while (marker is 0xFF);

            if (marker is -1)
                return null;

            if (marker is 0x01 or (>= 0xD0 and <= 0xD9))
                continue;

            if (stream.ReadAtLeast(segment, 7, throwOnEndOfStream: false) < 7)
                return null;

            var length = (segment[0] << 8) | segment[1];

            if (marker is (>= 0xC0 and <= 0xCF) and not 0xC4 and not 0xC8 and not 0xCC)
                return ((segment[5] << 8) | segment[6], (segment[3] << 8) | segment[4]);

            stream.Seek(length - 7, SeekOrigin.Current);
        }
    }

    private static (int, int)? WebP(byte[] b) =>
        (char)b[12] is 'V'
            ? (char)b[15] switch
            {
                'X' => (
                    1 + (b[24] | (b[25] << 8) | (b[26] << 16)),
                    1 + (b[27] | (b[28] << 8) | (b[29] << 16))
                ),
                ' ' => ((b[26] | (b[27] << 8)) & 0x3FFF, (b[28] | (b[29] << 8)) & 0x3FFF),
                'L' => (
                    1 + ((b[21] | (b[22] << 8)) & 0x3FFF),
                    1 + (((b[22] >> 6) | (b[23] << 2) | (b[24] << 10)) & 0x3FFF)
                ),
                _ => null,
            }
            : null;
}
