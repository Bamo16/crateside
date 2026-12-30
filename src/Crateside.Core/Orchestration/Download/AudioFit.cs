using System.Buffers.Binary;
using System.Globalization;
using Crateside.Core.Orchestration.Loop;
using TagLib.Ogg;
using File = System.IO.File;

namespace Crateside.Core.Orchestration.Download;

/// <summary>Trims or pads the end of a WAV or FLAC file to a sample count, its sample format kept (ADR 0128).</summary>
public sealed class AudioFit(IProcessRunner runner, string ffmpeg = "ffmpeg")
{
    public static bool CanFit(string path) => IsWav(path) || IsFlac(path);

    /// <summary>Writes <paramref name="from"/> to <paramref name="to"/> at exactly <paramref name="frames"/> samples, padding with silence.</summary>
    public async Task WriteAsync(
        string from,
        string to,
        long frames,
        CancellationToken ct = default
    )
    {
        if (IsWav(from))
        {
            var fitted = Wav(await File.ReadAllBytesAsync(from, ct), frames);
            await File.WriteAllBytesAsync(to, fitted, ct);
        }
        else
            await FlacAsync(from, to, frames, ct);

        if (StemReplacement.Shape(to)?.Frames != frames)
            throw new IOException($"{Path.GetFileName(from)} could not be cut to the old length");
    }

    private static bool IsWav(string path) =>
        Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase);

    private static bool IsFlac(string path) =>
        Path.GetExtension(path).Equals(".flac", StringComparison.OrdinalIgnoreCase);

    // Every chunk is kept as it is but the data, and the sample count a fact chunk repeats.
    private static byte[] Wav(byte[] wav, long frames)
    {
        using var made = new MemoryStream();
        made.Write(wav.AsSpan(0, 12));
        var align = 0;
        var silence = (byte)0;
        var at = 12;

        while (at + 8 <= wav.Length)
        {
            var id = wav.AsSpan(at, 4);
            var size = (int)
                Math.Min(
                    BinaryPrimitives.ReadUInt32LittleEndian(wav.AsSpan(at + 4)),
                    (uint)(wav.Length - at - 8)
                );
            var chunk = wav.AsSpan(at, 8 + size).ToArray();

            if (id.SequenceEqual("fmt "u8) && size >= 16)
            {
                align = BinaryPrimitives.ReadUInt16LittleEndian(chunk.AsSpan(20));
                // Eight-bit samples are unsigned.
                silence = BinaryPrimitives.ReadUInt16LittleEndian(chunk.AsSpan(22)) is 8
                    ? (byte)0x80
                    : (byte)0;
            }
            else if (id.SequenceEqual("fact"u8) && size >= 4)
                BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(8), (uint)frames);
            else if (id.SequenceEqual("data"u8) && align > 0)
            {
                var length = checked((int)(frames * align));
                Array.Resize(ref chunk, 8 + length);

                if (length > size)
                    chunk.AsSpan(8 + size).Fill(silence);

                BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)length);
            }

            made.Write(chunk);

            if ((chunk.Length & 1) is 1)
                made.WriteByte(0);

            at += 8 + size + (size & 1);
        }

        var bytes = made.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(bytes.Length - 8));

        return bytes;
    }

    private async Task FlacAsync(string from, string to, long frames, CancellationToken ct)
    {
        int bits;

        using (var file = TagLib.File.Create(from))
            bits = file.Properties.BitsPerSample;

        var length = frames.ToString(CultureInfo.InvariantCulture);
        var outcome = await runner.RunAsync(
            new ProcessRequest(
                ffmpeg,
                [
                    "-nostdin",
                    "-hide_banner",
                    "-v",
                    "error",
                    "-i",
                    from,
                    "-map",
                    "0:a:0",
                    "-map_metadata",
                    "-1",
                    "-af",
                    $"atrim=end_sample={length},apad=whole_len={length}",
                    "-c:a",
                    "flac",
                    "-sample_fmt",
                    bits <= 16 ? "s16" : "s32",
                    "-bits_per_raw_sample",
                    bits.ToString(CultureInfo.InvariantCulture),
                    "-y",
                    to,
                ]
            ),
            ct
        );

        if (!outcome.Succeeded)
            throw new IOException(
                outcome.LastLine ?? $"ffmpeg exited with {outcome.ExitCode} trimming the new audio"
            );

        CopyTags(from, to);
    }

    // ffmpeg renames COMMENT, which holds the provenance, so the fields are carried over as they are.
    private static void CopyTags(string from, string to)
    {
        using var source = TagLib.File.Create(from);
        using var made = TagLib.File.Create(to);

        if (
            source.GetTag(TagLib.TagTypes.Xiph) is not XiphComment before
            || made.GetTag(TagLib.TagTypes.Xiph, true) is not XiphComment after
        )
            return;

        foreach (var field in after.ToList())
            after.RemoveField(field);

        foreach (var field in before.ToList())
            after.SetField(field, before.GetField(field));

        made.Tag.Pictures = source.Tag.Pictures;
        made.Save();
    }
}
