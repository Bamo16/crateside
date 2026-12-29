using System.Globalization;
using Crateside.Core.SourceOffsets;

namespace Crateside.Core.Orchestration.Edits;

/// <summary>What the swap prompt and the track say about what a swap carries (ADR 0126).</summary>
public static class SwapWording
{
    /// <summary>The button that carries an edit at its main offset, with the offset said: "Line up at +0.275 s and carry".</summary>
    public static string LineUp(SwapOffer offer) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Line up at {(offer.MainOffset ?? 0) / (double)offer.Reading.SampleRate:+0.###;-0.###;0} s and carry"
        );

    /// <summary>The measuring's progress for the page, or null before the first window is done.</summary>
    public static string? Progress((int Done, int Total)? progress) =>
        progress is { Total: > 0 } p
            ? string.Create(CultureInfo.InvariantCulture, $"{p.Done} of {p.Total} windows done.")
            : null;

    /// <summary>What <i>Align and carry</i> would do, and what it cannot, one sentence each.</summary>
    public static IReadOnlyList<string> Lines(SwapOffer offer)
    {
        List<string> lines = [];

        switch (offer.Plan)
        {
            case null:
                lines.Add(
                    "You have not saved a warp or moved a clip start on this track, so there is "
                        + "nothing of yours to carry. The new file gets its own auto warp."
                );

                break;
            case { Kind: CarryKind.ClipStartOnly }:
                lines.Add(
                    "Your warp is the auto warp with a clip start moved. The auto warp is read again "
                        + "from the new file, and your clip start follows it onto the nearest bar line."
                );

                break;
            case { Kind: CarryKind.HandWarp, Markers: var markers }:
                lines.Add(
                    // Live draws every marker but the last, which it keeps hidden; the count says what Live shows.
                    $"Your hand warp's {Math.Max(markers.Count - 1, 0)} {(markers.Count == 2 ? "marker moves" : "markers move")} one by one, each by the offset of "
                        + "the stretch of the mix it sits in."
                );

                break;
            case { WhyNot: { } why }:
                lines.Add(why);

                if (offer.Plan.ClipStartSeconds is not null)
                    lines.Add("Your clip start follows onto the new auto warp's nearest bar line.");

                break;
        }

        if (offer.Plan is { } plan)
        {
            lines.AddRange(
                plan.NotCarried.Select(item =>
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Not carried: {item.What} at {Clock(item.Seconds)}, {item.Why}."
                    )
                )
            );
        }

        if (!offer.CanCarry)
            lines.Add(
                "Nothing can be carried, so the swap starts the track over from the new file."
            );

        return lines;
    }

    /// <summary>What a swap that carried left on the track, once it has happened.</summary>
    public static IReadOnlyList<string> Carried(CarriedSwap carried)
    {
        List<string> lines = [];

        lines.Add(
            carried.Kind switch
            {
                CarryKind.HandWarp =>
                    "Carried from the old upload: your hand warp, marker by marker.",
                not CarryKind.HandWarp when carried.ClipStartBeat is { } beat => string.Create(
                    CultureInfo.InvariantCulture,
                    $"Carried from the old upload: your clip start, on beat {beat:0.##} of the new auto warp."
                ),
                not CarryKind.HandWarp when carried.ClipStartPending =>
                    "Carried from the old upload: your clip start, put on the new auto warp when the stems are handed off.",
                _ => "Carried from the old upload: nothing of your warp.",
            }
        );
        lines.AddRange(carried.Notes);

        return lines;
    }

    private static string Clock(double seconds) =>
        TimeSpan.FromSeconds(seconds).ToString(@"m\:ss", CultureInfo.InvariantCulture);
}
