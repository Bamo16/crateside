using Crateside.Core.Ableton;

namespace Crateside.Tests.Ableton;

public sealed class TempoTagSettingsStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(
        Path.GetTempPath(),
        $"crateside-tempo-tags-{Guid.NewGuid():N}.json"
    );

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Nothing_chosen_reads_as_the_default() =>
        Assert.Equal(TempoTags.DefaultBands, new TempoTagSettingsStore(_path).ReadBands());

    [Fact]
    public void A_chosen_count_outlives_the_store()
    {
        new TempoTagSettingsStore(_path).RememberBands(8);

        Assert.Equal(8, new TempoTagSettingsStore(_path).ReadBands());
    }

    [Fact]
    public void A_count_settings_does_not_offer_is_refused_and_reads_as_the_default()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TempoTagSettingsStore(_path).RememberBands(5)
        );

        File.WriteAllText(_path, """{ "bands": 5 }""");

        Assert.Equal(TempoTags.DefaultBands, new TempoTagSettingsStore(_path).ReadBands());
    }
}
