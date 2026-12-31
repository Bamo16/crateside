using System.Text;
using System.Text.Json;

namespace Crateside.Core.Orchestration.Jobs;

/// <summary>Reads <c>jobs.jsonl</c>, keeping what it has read so that only appended lines are read again.</summary>
internal sealed class JobLogReader(string path)
{
    /// <summary>How much of each end of what was read is compared, to know the file is still that one.</summary>
    private const int Marked = 128;

    private readonly Lock _gate = new();
    private readonly List<JobUpdate> _read = [];
    private long _consumed;
    private byte[] _head = [];
    private byte[] _tail = [];
    private DateTime _written;

    public List<JobUpdate> Read()
    {
        lock (_gate)
        {
            if (!File.Exists(path))
            {
                Drop();
                return [];
            }

            try
            {
                return ReadAppended();
            }
            // An unreadable store must not take the app down with it.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return [.. _read];
            }
        }
    }

    public void Forget()
    {
        lock (_gate)
            Drop();
    }

    private void Drop()
    {
        _read.Clear();
        _consumed = 0;
        _head = _tail = [];
    }

    private List<JobUpdate> ReadAppended()
    {
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete
        );

        var written = File.GetLastWriteTimeUtc(stream.SafeFileHandle);

        if (!IsContinuation(stream, written))
            Drop();

        stream.Position = _consumed;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var appended = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);

        // Only whole lines are kept; a half-written one is read again once it has its newline.
        var whole = appended.LastIndexOf((byte)'\n') + 1;
        Parse(appended[..whole], _read, atStart: _consumed is 0);
        List<JobUpdate> updates = [.. _read];
        Parse(appended[whole..], updates, atStart: _consumed + whole is 0);

        if (whole > 0)
        {
            _consumed += whole;
            _head = Slice(stream, 0, (int)Math.Min(Marked, _consumed));
            _tail = Slice(stream, _consumed - _head.Length, _head.Length);
        }

        _written = written;

        return updates;
    }

    /// <summary>Whether the file still begins with what was read from it: longer or untouched, both ends as they were.</summary>
    private bool IsContinuation(FileStream stream, DateTime written) =>
        _consumed > 0
        && stream.Length >= _consumed
        && (stream.Length > _consumed || written == _written)
        && Slice(stream, 0, _head.Length).AsSpan().SequenceEqual(_head)
        && Slice(stream, _consumed - _tail.Length, _tail.Length).AsSpan().SequenceEqual(_tail);

    private static byte[] Slice(FileStream stream, long from, int length)
    {
        var bytes = new byte[length];
        stream.Position = from;
        stream.ReadExactly(bytes);

        return bytes;
    }

    private static void Parse(ReadOnlySpan<byte> bytes, List<JobUpdate> into, bool atStart)
    {
        if (atStart && bytes.StartsWith(Encoding.UTF8.Preamble))
            bytes = bytes[Encoding.UTF8.Preamble.Length..];

        foreach (var range in bytes.Split((byte)'\n'))
        {
            var line = bytes[range].TrimEnd((byte)'\r');

            if (line.IsEmpty)
                continue;

            // A half-written trailing line is expected, not exceptional.
            try
            {
                if (
                    JsonSerializer.Deserialize(line, JobsJsonContext.Default.JobUpdate) is
                    { Id.Length: > 0 } update
                )
                    into.Add(update);
            }
            catch (JsonException) { }
        }
    }
}
