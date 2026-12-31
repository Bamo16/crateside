using Crateside.Core.Orchestration.Jobs;

namespace Crateside.Tests.Orchestration.Jobs;

public sealed class UploadLinesTests : IDisposable
{
    private const string Track = "NmF29hzoIE4";
    private const string Upload = "-swappedUp1";

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():n}.jsonl");

    private readonly Dictionary<string, string> _owners = new() { [Upload] = Track };

    public void Dispose() => File.Delete(_file);

    [Fact]
    public void A_line_recorded_under_an_upload_is_read_as_its_tracks_and_left_as_written()
    {
        var jobs = new JobStore(_file);
        jobs.Record(Upload, JobStage.Verdict, JobStatus.Succeeded, summary: "ruled again");
        var written = File.ReadAllText(_file);

        var update = Assert.Single(jobs.History(Track, _owners));

        Assert.Equal(Track, update.TrackKey);
        Assert.Equal(Track, Assert.Single(ActivityFeed.From([update]).Actions).TrackKey);
        Assert.Equal(written, File.ReadAllText(_file));
    }

    [Fact]
    public void An_upload_that_is_a_track_of_its_own_keeps_its_activity()
    {
        var jobs = new JobStore(_file);
        jobs.Record(Upload, JobStage.Verdict, JobStatus.Succeeded);
        var tracks = new HashSet<string> { Track, Upload };

        Assert.Single(jobs.History(Upload, _owners, tracks));
        Assert.Empty(jobs.History(Track, _owners, tracks));
    }

    [Fact]
    public void An_upload_that_is_a_track_of_its_own_keeps_its_lines()
    {
        var jobs = new JobStore(_file);
        jobs.Record(Upload, JobStage.Verdict, JobStatus.Succeeded);

        var read = JobStore.UnderTracks(jobs.Updates(), _owners, new HashSet<string> { Upload });

        Assert.Equal(Upload, Assert.Single(read).TrackKey);
    }
}
