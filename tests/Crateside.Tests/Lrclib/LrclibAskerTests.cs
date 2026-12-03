using System.Net;
using System.Text;
using Crateside.Core.Ledger;
using Crateside.Core.Lrclib;
using Crateside.Core.Plans;
using Crateside.Core.WorkLists;
using Crateside.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Crateside.Tests.Lrclib;

public sealed class LrclibAskerTests : IDisposable
{
    private const string Strobe = "aaaaaaaaaaa";

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly LedgerStore _ledger = TestLedger.Store();

    public void Dispose()
    {
        _ledger.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);

        GC.SuppressFinalize(this);
    }

    private sealed class Answering(string body) : HttpMessageHandler
    {
        public int Asked { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Asked++;

            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                }
            );
        }
    }

    private TrackInstructionStore Instructions => field ??= new(_ledger);

    private LrclibStore Store => field ??= new(_ledger);

    private LrclibAsker Asker(HttpMessageHandler? lrclib = null) =>
        new(
            new LrclibLookup(
                new FixedHttpClientFactory(new HttpClient(lrclib ?? new Answering("{}"))),
                TimeSpan.Zero
            ),
            Store,
            Instructions,
            new FakeTimeProvider()
        );

    private StemPlan? PlanOf(string trackKey) =>
        Instructions.Read().SingleOrDefault(track => track.TrackKey == trackKey)?.Plan;

    [Fact]
    public void An_instrumental_with_no_plan_said_starts_on_the_instrumental_recipe()
    {
        var record = Asker().Apply(Strobe, LrclibAnswer.Instrumental);

        Assert.True(record.ChangedPlan);
        Assert.True(PlanOf(Strobe)!.AsksTheSameAs(StemPlan.InstrumentalRelease));
        Assert.True(new LrclibStore(_ledger).Read()[Strobe].ChangedPlan);
    }

    [Fact]
    public void An_instrumental_whose_plan_was_already_said_keeps_that_plan()
    {
        var edited = StemPlan.Default with { KeepSource = true };

        Instructions.SetPlan(Strobe, edited);

        var record = Asker().Apply(Strobe, LrclibAnswer.Instrumental);

        Assert.False(record.ChangedPlan);
        Assert.Equal(edited, PlanOf(Strobe));
    }

    [Theory]
    [InlineData(LrclibAnswer.HasLyrics)]
    [InlineData(LrclibAnswer.NotFound)]
    [InlineData(LrclibAnswer.NoAnswer)]
    public void Any_other_answer_leaves_the_plan_unsaid(LrclibAnswer answer)
    {
        var record = Asker().Apply(Strobe, answer);

        Assert.False(record.ChangedPlan);
        Assert.Null(PlanOf(Strobe));
        Assert.Equal(answer, Store.Read()[Strobe].Answer);
    }

    [Fact]
    public async Task Asking_sends_the_sources_own_duration_and_keeps_the_answer()
    {
        Directory.CreateDirectory(_directory);

        var source = Path.Combine(_directory, "source.wav");

        TestWav.Write(source, 5, _ => 0);

        var lrclib = new Answering(
            """{ "artistName": "deadmau5", "duration": 5, "instrumental": true }"""
        );

        var record = await Asker(lrclib)
            .AskAsync(
                new LrclibAsk(Strobe, "deadmau5", "Strobe", source),
                TestContext.Current.CancellationToken
            );

        Assert.Equal(LrclibAnswer.Instrumental, record.Answer);
        Assert.True(PlanOf(Strobe)!.AsksTheSameAs(StemPlan.InstrumentalRelease));

        // Settled: a second scan listing it before the answer landed asks nothing more.
        await Asker(lrclib)
            .AskAsync(
                new LrclibAsk(Strobe, "deadmau5", "Strobe", source),
                TestContext.Current.CancellationToken
            );

        Assert.Equal(1, lrclib.Asked);
        Assert.True(Store.Read()[Strobe].ChangedPlan);
    }
}
