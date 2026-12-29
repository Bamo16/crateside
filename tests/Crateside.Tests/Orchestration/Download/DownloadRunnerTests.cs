using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Loop;

namespace Crateside.Tests.Orchestration.Download;

/// <summary>Driven against real child processes rather than mocks.</summary>
public sealed class DownloadRunnerTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    public DownloadRunnerTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);

        GC.SuppressFinalize(this);
    }

    private DownloadRunner Runner(string stdout, int exitCode = 0) =>
        new(new ProcessRunner(), FakeCli.Printing(_directory, "fake-stemforge", stdout, exitCode));

    private static string Says(string path, string? premiumStatus = null, bool isPremium = false) =>
        premiumStatus is null
            ? $$"""[{"succeeded":true,"path":"{{path.Replace(@"\", @"\\")}}"}]"""
            : $$"""
                [{"succeeded":true,"path":"{{path.Replace(@"\", @"\\")}}","isPremium":{{(
                isPremium ? "true" : "false"
            )}},"premiumStatus":"{{premiumStatus}}"}]
                """;

    private Task<DownloadResult> RunAsync(string stdout, int exitCode = 0) =>
        Runner(stdout, exitCode)
            .RunAsync(
                "https://example/watch",
                _directory,
                "flac",
                TestContext.Current.CancellationToken
            );

    [Fact]
    public async Task A_finished_download_reports_where_the_audio_landed()
    {
        var result = await RunAsync(Says(@"C:\working\track.flac"));

        Assert.True(result.IsSuccess);
        Assert.Equal(@"C:\working\track.flac", result.Path);
    }

    [Fact]
    public async Task A_finished_download_summarizes_the_format_it_fetched()
    {
        var result = await RunAsync(
            """[{"succeeded":true,"path":"C:\\working\\track.m4a","formatId":"141","codec":"aac","bitrateKbps":257.6}]"""
        );

        Assert.Equal("downloaded m4a 258 kbps (format 141)", result.Summary);
    }

    [Fact]
    public async Task A_download_the_account_was_not_offered_premium_for_says_so_in_its_summary()
    {
        var result = await RunAsync(
            """[{"succeeded":true,"path":"C:\\working\\t.flac","formatId":"251","bitrateKbps":150,"premiumStatus":"AccountNotPremium"}]"""
        );

        Assert.StartsWith("downloaded flac 150 kbps (format 251)", result.Summary);
        Assert.Contains("NOT PREMIUM", result.Summary);
    }

    [Theory]
    [InlineData("NotSignedIn", "NOT SIGNED IN")]
    [InlineData("CookiesUnreadable", "COOKIES UNREADABLE")]
    [InlineData("SessionUndetermined", "SESSION UNKNOWN")]
    [InlineData("Unconfirmed", "PREMIUM UNCONFIRMED")]
    public async Task A_session_fault_is_named_without_calling_the_account_not_premium(
        string status,
        string says
    )
    {
        var result = await RunAsync(Says(@"C:\t.flac", status, isPremium: false));

        Assert.Contains(says, result.Summary);
        Assert.DoesNotContain("NOT PREMIUM", result.Summary);
        Assert.Equal(status, result.Acquisition?.PremiumStatus.ToString());
        Assert.False(result.Acquisition?.Stops);
    }

    [Fact]
    public async Task A_status_this_version_does_not_know_adds_no_note()
    {
        var result = await RunAsync(Says(@"C:\t.flac", "SomethingNew", isPremium: false));

        Assert.Equal("downloaded flac", result.Summary);
        Assert.Equal(PremiumStatus.Unreported, result.Acquisition?.PremiumStatus);
    }

    [Fact]
    public async Task A_download_that_reports_no_format_summarizes_only_its_container()
    {
        var result = await RunAsync(Says(@"C:\working\track.flac"));

        Assert.Equal("downloaded flac", result.Summary);
    }

    [Fact]
    public async Task A_failed_download_says_what_the_downloader_said()
    {
        var result = await RunAsync("ERROR: video unavailable", exitCode: 1);

        Assert.False(result.IsSuccess);
        Assert.Contains("video unavailable", result.Error);
    }

    [Fact]
    public async Task A_per_input_failure_is_read_out_of_the_json_despite_a_clean_exit()
    {
        // Per-input failures are reported inside the JSON, so a zero exit is not an answer.
        var result = await RunAsync("""[{"succeeded":false,"error":"ffmpeg not found"}]""");

        Assert.False(result.IsSuccess);
        Assert.Contains("ffmpeg not found", result.Error);
    }

    [Fact]
    public async Task Unreadable_output_is_a_failure_rather_than_a_guess()
    {
        var result = await RunAsync("not json at all");

        Assert.False(result.IsSuccess);
        Assert.Contains("no readable JSON", result.Error);
    }

    [Fact]
    public async Task What_the_download_got_is_kept_instead_of_being_parsed_past()
    {
        var result = await RunAsync(Says(@"C:\t.flac", "NoPremiumLadder", isPremium: false));

        Assert.Equal(PremiumStatus.NoPremiumLadder, result.Acquisition?.PremiumStatus);
        Assert.False(result.Acquisition?.IsPremium);
        Assert.True(result.Acquisition?.Stops);
    }

    [Fact]
    public async Task A_premium_download_is_recorded_too_and_stops_nothing()
    {
        var result = await RunAsync(Says(@"C:\t.flac", "Premium", isPremium: true));

        Assert.Equal(PremiumStatus.Premium, result.Acquisition?.PremiumStatus);
        Assert.True(result.Acquisition?.IsPremium);
        Assert.False(result.Acquisition?.Stops);
    }

    [Fact]
    public async Task A_download_that_said_nothing_about_premium_records_no_finding()
    {
        // A StemForge too old to report the fields must not read as a shortfall.
        var result = await RunAsync(Says(@"C:\t.flac"));

        Assert.Equal(PremiumStatus.Unreported, result.Acquisition?.PremiumStatus);
        Assert.False(result.Acquisition?.Stops);
    }

    [Fact]
    public async Task A_downloader_that_is_not_there_is_an_answer_rather_than_a_throw()
    {
        var result = await new DownloadRunner(
            new ProcessRunner(),
            "stemforge-cli-that-does-not-exist"
        ).RunAsync(
            "https://example/watch",
            _directory,
            "flac",
            TestContext.Current.CancellationToken
        );

        Assert.False(result.IsSuccess);
        Assert.Contains("could not run", result.Error);
    }
}
