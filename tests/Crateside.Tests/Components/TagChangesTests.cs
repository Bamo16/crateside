using Crateside.Components;

namespace Crateside.Tests.Components;

public sealed class TagChangesTests
{
    [Fact]
    public void Only_one_change_strip_is_open_at_a_time()
    {
        var changes = new TagChanges();
        var raised = 0;

        changes.Changed += () => raised++;
        changes.Show("genre:a");
        changes.Show("familiarity:a");

        Assert.False(changes.IsOpen("genre:a"));
        Assert.True(changes.IsOpen("familiarity:a"));
        Assert.Equal(2, raised);
    }

    [Fact]
    public void Closing_a_strip_that_is_not_open_changes_nothing()
    {
        var changes = new TagChanges();

        changes.Show("genre:a");
        changes.Close("familiarity:a");

        Assert.True(changes.IsOpen("genre:a"));

        changes.Close("genre:a");

        Assert.Null(changes.Open);
    }
}
