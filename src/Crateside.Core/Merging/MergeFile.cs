using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using Crateside.Core.Orchestration.Loop;

namespace Crateside.Core.Merging;

/// <summary>Encodes interleaved float samples to a 24-bit FLAC through ffmpeg.</summary>
public sealed class MergeFile(IProcessRunner runner, string ffmpeg = "ffmpeg")
{
    /// <summary>Writes FLAC to <paramref name="path"/> whatever its extension; null on success, else what went wrong.</summary>
    public async Task<string?> WriteAsync(
        float[] samples,
        int channels,
        string path,
        CancellationToken ct = default
    )
    {
        var raw = Path.Combine(Path.GetTempPath(), $"crateside-merge-{Guid.NewGuid():N}.f32");

        try
        {
            await File.WriteAllBytesAsync(
                raw,
                MemoryMarshal.AsBytes(samples.AsSpan()).ToArray(),
                ct
            );

            var outcome = await runner.RunAsync(
                new ProcessRequest(
                    ffmpeg,
                    [
                        "-nostdin",
                        "-hide_banner",
                        "-v",
                        "error",
                        "-f",
                        "f32le",
                        "-ar",
                        MergeLines.SampleRate.ToString(CultureInfo.InvariantCulture),
                        "-ac",
                        channels.ToString(CultureInfo.InvariantCulture),
                        "-i",
                        raw,
                        "-c:a",
                        "flac",
                        "-sample_fmt",
                        "s32",
                        "-bits_per_raw_sample",
                        "24",
                        "-f",
                        "flac",
                        "-y",
                        path,
                    ]
                ),
                ct
            );

            return outcome.Succeeded
                ? null
                : outcome.LastLine ?? $"ffmpeg exited with {outcome.ExitCode} writing the merge";
        }
        catch (Exception ex)
            when (ex is Win32Exception or IOException or UnauthorizedAccessException)
        {
            return ex.Message;
        }
        finally
        {
            File.Delete(raw);
        }
    }
}
