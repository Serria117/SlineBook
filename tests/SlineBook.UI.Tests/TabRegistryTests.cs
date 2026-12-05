using SlineBook.UI.Pages;
using SlineBook.UI.Shell;

namespace SlineBook.UI.Tests;

public class TabRegistryTests
{
    private static TabRequest Request(string key) => new(key, key.ToUpperInvariant(), typeof(Dashboard));

    private static Task<bool> Discard(TabState _) => Task.FromResult(true);

    private static Task<bool> Keep(TabState _) => Task.FromResult(false);

    [Fact]
    public void Opening_the_same_key_twice_activates_the_existing_tab()
    {
        var tabs = new TabRegistry();
        tabs.Open(Request("a")).Outcome.ShouldBe(OpenTabOutcome.Created);
        tabs.Open(Request("b"));

        var (outcome, tab) = tabs.Open(Request("a"));

        outcome.ShouldBe(OpenTabOutcome.Activated);
        tabs.Tabs.Count.ShouldBe(2);
        tabs.Active.ShouldBeSameAs(tab);
    }

    [Fact]
    public async Task Closing_the_active_tab_activates_its_right_neighbour_then_left()
    {
        var tabs = new TabRegistry();
        tabs.Open(Request("a"));
        tabs.Open(Request("b"));
        tabs.Open(Request("c"));
        tabs.Activate("b");

        (await tabs.CloseAsync("b", Discard)).ShouldBeTrue();
        tabs.Active!.Key.ShouldBe("c");

        (await tabs.CloseAsync("c", Discard)).ShouldBeTrue();
        tabs.Active!.Key.ShouldBe("a");

        (await tabs.CloseAsync("a", Discard)).ShouldBeTrue();
        tabs.Active.ShouldBeNull();
    }

    [Fact]
    public async Task Dirty_tab_is_kept_when_the_user_cancels()
    {
        var tabs = new TabRegistry();
        tabs.Open(Request("a"));
        tabs.SetDirty("a", true);
        var asked = 0;

        var closed = await tabs.CloseAsync("a", t => { asked++; return Keep(t); });

        closed.ShouldBeFalse();
        asked.ShouldBe(1);
        tabs.Tabs.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Clean_tab_closes_without_asking()
    {
        var tabs = new TabRegistry();
        tabs.Open(Request("a"));

        (await tabs.CloseAsync("a", _ => throw new InvalidOperationException("should not ask"))).ShouldBeTrue();
    }

    [Fact]
    public async Task Close_all_stops_at_the_first_dirty_tab_the_user_keeps()
    {
        var tabs = new TabRegistry();
        tabs.Open(Request("a"));
        tabs.Open(Request("b"));
        tabs.Open(Request("c"));
        tabs.SetDirty("b", true);

        (await tabs.CloseAllAsync(Keep)).ShouldBeFalse();

        tabs.Tabs.Select(t => t.Key).ShouldBe(["b", "c"]);
    }

    [Fact]
    public void Title_and_dirty_changes_raise_changed_once()
    {
        var tabs = new TabRegistry();
        tabs.Open(Request("a"));
        var changes = 0;
        tabs.Changed += (_, _) => changes++;

        tabs.SetTitle("a", "Mới");
        tabs.SetTitle("a", "Mới");
        tabs.SetDirty("a", true);
        tabs.SetDirty("a", true);

        changes.ShouldBe(2);
        tabs.Find("a")!.Title.ShouldBe("Mới");
    }
}
