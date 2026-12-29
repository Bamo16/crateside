using System.Text.Json.Serialization;

namespace Crateside.Core.Ledger;

/// <summary>How the recording a page describes relates to the track's own (ADR 0132).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RecordingRelation>))]
public enum RecordingRelation
{
    [JsonStringEnumMemberName("sample")]
    Sample,

    [JsonStringEnumMemberName("interpolation")]
    Interpolation,

    [JsonStringEnumMemberName("speed-up")]
    SpeedUp,

    [JsonStringEnumMemberName("other")]
    Other,
}
