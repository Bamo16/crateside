using System.Security.Cryptography;
using System.Text;
using AbleKit.Analysis;

namespace Crateside.Core.Warps;

/// <summary>
/// What crateside's detector found in each file, kept across restarts, so a file that has not changed
/// is not searched again by the same detector.
/// </summary>
public sealed class DetectedTransients(CratesidePaths paths)
{
    private readonly string _folder = paths.DetectedTransientsFolder;

    public IReadOnlyList<Transient> Of(
        string audioPath,
        DecodedAudio audio,
        ITransientDetector detector
    )
    {
        var file = new FileInfo(audioPath);
        var key = string.Join(
            '|',
            file.FullName.ToUpperInvariant(),
            file.Length,
            file.LastWriteTimeUtc.Ticks,
            audio.Frames,
            detector.Version
        );
        var kept = Path.Combine(
            _folder,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)), 0, 16)
        );

        if (Read(kept) is { } known)
            return known;

        var found = detector.Detect(audio);
        Write(kept, found);

        return found;
    }

    private static Transient[]? Read(string path)
    {
        try
        {
            if (!File.Exists(path))
                return null;

            using var reader = new BinaryReader(File.OpenRead(path));
            var found = new Transient[reader.ReadInt32()];

            for (var i = 0; i < found.Length; i++)
                found[i] = new Transient(reader.ReadInt32(), reader.ReadSingle());

            return found;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // A list that cannot be kept is only found again.
    private void Write(string path, IReadOnlyList<Transient> found)
    {
        try
        {
            Directory.CreateDirectory(_folder);
            var part = $"{path}.{Environment.CurrentManagedThreadId}.tmp";

            using (var writer = new BinaryWriter(File.Create(part)))
            {
                writer.Write(found.Count);

                foreach (var transient in found)
                {
                    writer.Write(transient.Position);
                    writer.Write(transient.Energy);
                }
            }

            File.Move(part, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
