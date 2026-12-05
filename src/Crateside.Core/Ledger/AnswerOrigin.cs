namespace Crateside.Core.Ledger;

/// <summary>Where one of the person's answers was given: on the song page, or in Live and read by the backing pass (#193).</summary>
public enum AnswerOrigin
{
    Page,
    Live,
}

public static class AnswerOrigins
{
    /// <summary>The value kept in the ledger; a row without one reads as unknown, which shows as the person's call.</summary>
    public static string Name(AnswerOrigin origin) => origin.ToString();

    public static AnswerOrigin? Parse(string? name) =>
        Enum.TryParse<AnswerOrigin>(name, out var origin) && Enum.IsDefined(origin) ? origin : null;
}
