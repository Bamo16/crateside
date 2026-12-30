using System.Globalization;
using Crateside.Core.Ledger;

namespace Crateside.Components;

/// <summary>What is filled in on a page's related-recording form.</summary>
public sealed class RelatedForm
{
    public RelatedForm(PageRelation? held)
    {
        Relation = held?.Relation;
        Shift = (held?.Shift ?? 0).ToString(CultureInfo.InvariantCulture);
        Focused = Relation ?? RecordingRelation.Sample;
    }

    public RecordingRelation? Relation { get; set; }

    /// <summary>The box as typed, in semitones.</summary>
    public string Shift { get; set; }

    /// <summary>The radio that takes focus when the form opens.</summary>
    public RecordingRelation Focused { get; }

    /// <summary>Why the last save was refused.</summary>
    public string? Refusal { get; set; }

    public int? Semitones =>
        int.TryParse(
            Shift,
            NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,
            out var shift
        ) && shift is >= -11 and <= 11
            ? shift
            : null;

    public bool OutOfRange => Shift.Length > 0 && Semitones is null;

    public bool IsComplete => Relation is not null && Semitones is not null;
}
