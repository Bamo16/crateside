using Crateside.Core.Orchestration.Jobs;

namespace Crateside.Tests.Orchestration;

public sealed class JobLogReaderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("crateside-joblog-").FullName;

    private string Log => Path.Combine(_root, "jobs.jsonl");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Lines_appended_after_a_read_are_read_with_the_ones_before()
    {
        File.WriteAllText(Log, Line("one") + "\n");
        var reader = new JobLogReader(Log);
        var first = reader.Read();

        File.AppendAllText(Log, Line("two") + "\n");
        var second = reader.Read();

        Assert.Equal(["one", "two"], Keys(second));
        // Kept, not parsed again.
        Assert.Same(first[0], second[0]);
    }

    [Fact]
    public void A_truncated_file_is_read_from_its_start()
    {
        File.WriteAllText(Log, Line("one") + "\n" + Line("two") + "\n");
        var reader = new JobLogReader(Log);
        reader.Read();

        File.WriteAllText(Log, Line("six") + "\n");

        Assert.Equal(["six"], Keys(reader.Read()));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void A_replaced_file_is_read_from_its_start(int lines)
    {
        File.WriteAllText(Log, Line("one") + "\n" + Line("two") + "\n");
        var reader = new JobLogReader(Log);
        reader.Read();

        var replacement = Enumerable.Range(0, lines).Select(i => $"new{i}").ToList();
        var other = Path.Combine(_root, "other");
        File.WriteAllText(other, string.Concat(replacement.Select(key => Line(key) + "\n")));
        File.Move(other, Log, overwrite: true);

        Assert.Equal(replacement, Keys(reader.Read()));
    }

    [Fact]
    public void A_half_written_last_line_is_read_once_it_is_finished()
    {
        var two = Line("two");
        File.WriteAllText(Log, Line("one") + "\n" + two[..20]);
        var reader = new JobLogReader(Log);

        Assert.Equal(["one"], Keys(reader.Read()));

        File.AppendAllText(Log, two[20..] + "\n");

        Assert.Equal(["one", "two"], Keys(reader.Read()));
    }

    [Fact]
    public void A_whole_last_line_without_its_newline_is_read_once_and_not_twice()
    {
        File.WriteAllText(Log, Line("one"));
        var reader = new JobLogReader(Log);

        Assert.Equal(["one"], Keys(reader.Read()));

        File.AppendAllText(Log, "\n" + Line("two") + "\n");

        Assert.Equal(["one", "two"], Keys(reader.Read()));
    }

    [Fact]
    public void A_file_that_has_gone_leaves_nothing()
    {
        File.WriteAllText(Log, Line("one") + "\n");
        var reader = new JobLogReader(Log);
        reader.Read();

        File.Delete(Log);

        Assert.Empty(reader.Read());
    }

    private static IEnumerable<string> Keys(IEnumerable<JobUpdate> updates) =>
        updates.Select(update => update.TrackKey);

    private static string Line(string key) =>
        $$"""{"id":"{{key}}:Download","videoId":"{{key}}","stage":"Download","status":"Succeeded","timestamp":"2026-10-01T00:00:00+00:00"}""";
}
