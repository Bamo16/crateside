namespace Crateside.Core.Merging;

/// <summary>The thresholds of a merged instrumental, each a first reading (ADR 0125).</summary>
public static class MergeLines
{
    public const int SampleRate = 44_100;

    /// <summary>50 ms: the frame vocal silence and audibility are read in, and a join's crossfade.</summary>
    public const int FrameSamples = SampleRate / 20;

    public const double SilentBelowDbfs = -45;

    /// <summary>A quieter vocal stem is silent this far under its own 90th percentile frame.</summary>
    public const double SilentUnderP90Db = 35;

    public const double MinStretchSeconds = 2;

    /// <summary>Taken off each end of a run, so a join never sits on the vocal's first or last frame.</summary>
    public const double TrimSeconds = 0.1;

    /// <summary>An instrumental frame quieter than this takes no part in the gain fit.</summary>
    public const double AudibleAboveDbfs = -60;

    /// <summary>A stretch whose broadband residual is under this nulls: the stems line up with the source there.</summary>
    public const double NullsBelowDb = -30;

    /// <summary>
    /// A stretch is flagged when the source holds this much the instrumental lacks, in 300-4000 Hz, at its
    /// worst second. The maintainer's answers to the listening set of 2026-12-08
    /// (Music\Stems\merge-check-2026-12-08\listen.md) may move it.
    /// </summary>
    public const double FlagAboveDb = -30;

    /// <summary>A second of the source this far under the track's loudest second is not checked, so fade-outs do not flag.</summary>
    public const double IgnoreUnderLoudestDb = 50;

    public const double BandLowHz = 300;
    public const double BandHighHz = 4000;
    public const int BandFftSize = 4096;
}
