using System.Net;
using Crateside.Core.Ledger;

namespace Crateside.Core.Orchestration.Verdict;

/// <summary>What one check of a TheoryTab found.</summary>
public abstract record PageCheckRead
{
    private PageCheckRead() { }

    /// <summary>The page's last edit date is the one already stored, so nothing else was asked for.</summary>
    public sealed record Unchanged : PageCheckRead;

    /// <summary>No page there, or one that states no key.</summary>
    public sealed record Nothing : PageCheckRead;

    public sealed record Read(FetchedPage Page) : PageCheckRead;
}

public abstract record PageCheckOutcome
{
    private PageCheckOutcome() { }

    public sealed record Finished(int Checked, int Read) : PageCheckOutcome;

    /// <summary>A site refused or could not be reached; what was read before it is kept.</summary>
    public sealed record Stopped(int Checked, int Read, string Reason) : PageCheckOutcome;
}

/// <summary>Asks each counted TheoryTab whether it was edited since its last reading, and keeps a new reading when it was (ADR 0132).</summary>
public sealed class PageChecks(
    LedgerStore ledger,
    SourcePages pages,
    TimeProvider clock,
    Action beforeReading
) : IDisposable
{
    public static readonly TimeSpan DueAfter = TimeSpan.FromDays(30);

    private readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>The counted Hooktheory pages of every latest verdict not checked in <see cref="DueAfter"/>.</summary>
    public IReadOnlyList<string> Due()
    {
        var checkedAt = ledger.PageChecksByUrl();
        var before = clock.GetUtcNow() - DueAfter;

        return
        [
            .. ledger
                .Read()
                .Latest.SelectMany(run => run.Basis?.CountedPages ?? [])
                .Where(page => page.Site is "Hooktheory")
                .Select(page => page.Url)
                .DistinctBy(VerdictBasisReader.Normal)
                .Where(url =>
                    !checkedAt.TryGetValue(VerdictBasisReader.Normal(url), out var held)
                    || held.CheckedAt < before
                ),
        ];
    }

    /// <summary>Checks each TheoryTab among <paramref name="urls"/>, stopping at the first refusal.</summary>
    public async Task<PageCheckOutcome> CheckAsync(
        IEnumerable<string> urls,
        CancellationToken ct = default
    )
    {
        var (done, read) = (0, 0);

        foreach (var url in urls.DistinctBy(VerdictBasisReader.Normal))
        {
            await _one.WaitAsync(ct);

            try
            {
                if (await CheckOneAsync(url, ct))
                    read++;

                done++;
            }
            catch (Exception ex)
                when (ex is HttpRequestException
                    || (ex is TaskCanceledException && !ct.IsCancellationRequested)
                )
            {
                return new PageCheckOutcome.Stopped(done, read, ex.Message);
            }
            finally
            {
                _one.Release();
            }
        }

        return new PageCheckOutcome.Finished(done, read);
    }

    private async Task<bool> CheckOneAsync(string url, CancellationToken ct)
    {
        var key = VerdictBasisReader.Normal(url);
        var stored = ledger.PageChecksByUrl().GetValueOrDefault(key);
        var result = await pages.CheckHooktheoryAsync(url, stored.EditedAt, ct);

        if (result is PageCheckRead.Read(var page))
        {
            // What the stems carry now was tagged under the readings held before this one.
            beforeReading();
            ledger.AddPageReading(key, page, clock.GetUtcNow());
        }

        ledger.SavePageCheck(
            key,
            clock.GetUtcNow(),
            result is PageCheckRead.Read(var seen) ? seen.Tab?.LastEdited : stored.EditedAt
        );

        return result is PageCheckRead.Read;
    }

    public void Dispose() => _one.Dispose();
}

/// <summary>The client page checks use: one request a second to each host (ADR 0132).</summary>
public sealed class SpacedPageClients : IHttpClientFactory, IDisposable
{
    private readonly HttpClient _client;

    public SpacedPageClients(TimeProvider clock, HttpMessageHandler? inner = null)
    {
        _client = new(
            new HostSpacing(clock, TimeSpan.FromSeconds(1))
            {
                InnerHandler =
                    inner
                    ?? new SocketsHttpHandler
                    {
                        AutomaticDecompression = DecompressionMethods.All,
                        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                    },
            }
        )
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd(CratesideHttp.UserAgent);
    }

    public HttpClient CreateClient(string name) => _client;

    public void Dispose() => _client.Dispose();
}
