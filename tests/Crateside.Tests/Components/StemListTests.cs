using Crateside.Components;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Separation;
using Crateside.Core.Plans;
using Crateside.Core.Tracks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Crateside.Tests.Components;

/// <summary>The picker on a track whose re-cut is running (#237, ADR 0120).</summary>
public sealed class StemListTests
{
    private static readonly PresetCatalog Catalog = PresetCatalogReader.Parse(
        """
        [
          {"id":"vocal_full","displayName":"Vocal - Full","category":"Vocals"},
          {"id":"instrumental_full","displayName":"Instrumental - Full","category":"Instrumentals"},
          {"id":"instrumental_balanced","displayName":"Instrumental - Balanced","category":"Instrumentals"}
        ]
        """
    );

    private static StemEditor Editor()
    {
        var editor = new StemEditor(null!, null!, null!, null!, null!, null!, null!, null!, null!);

        typeof(StemEditor).GetProperty(nameof(StemEditor.Presets))!.SetValue(editor, Catalog);

        return editor;
    }

    private static TrackSample Library(string label, string preset) =>
        new()
        {
            Label = label,
            PresetId = preset,
            Kind = StemKind.Preset,
            IsInLibrary = true,
            Path = $@"D:\Library\{label}.flac",
        };

    /// <summary>1991 - If Only: two stems in the library, a third being cut right now.</summary>
    private static TrackRow Recutting() =>
        new()
        {
            TrackKey = "1zngHiQwyLk",
            Title = "1991 - If Only",
            RunningStage = JobStage.Separation,
            Plan = new StemPlan
            {
                Presets = ["vocal_full", "instrumental_full", "instrumental_balanced"],
            },
            Samples =
            [
                Library("Vocal - Full", "vocal_full"),
                Library("Instrumental - Full", "instrumental_full"),
            ],
        };

    [Fact]
    public async Task Change_what_is_cut_opens_while_the_recut_runs_and_the_coming_stem_can_be_ticked_off()
    {
        var editor = Editor();
        var row = Recutting();

        var closed = await RenderAsync(editor, row);

        Assert.Contains("Change what is cut", closed);
        Assert.DoesNotMatch("class=\"opener\"[^>]*disabled", closed);

        editor.TogglePicking(row);

        var open = await RenderAsync(editor, row);

        Assert.Contains("Changing what is cut", open);
        Assert.Contains("tickable", open);
    }

    [Fact]
    public async Task A_first_cut_that_has_made_nothing_yet_still_offers_Change_what_is_cut()
    {
        // The stems are all "coming": nothing on disk, so the list had no files to hang the opener on.
        var editor = Editor();
        var row = Recutting() with { Samples = [] };

        var closed = await RenderAsync(editor, row);

        Assert.Contains("Change what is cut", closed);

        editor.TogglePicking(row);

        var open = await RenderAsync(editor, row);

        Assert.Contains("tickable", open);
    }

    private static async Task<string> RenderAsync(StemEditor editor, TrackRow row)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<StemList>(
                ParameterView.FromDictionary(
                    new Dictionary<string, object?> { ["Editor"] = editor, ["Row"] = row }
                )
            );

            return output.ToHtmlString();
        });
    }
}
