using Echotools.UI;
using Xunit;

namespace Echotools.Tests;

public class DropDownRegistryTests
{
    private sealed class FakeDropDown : IRegisteredDropDown
    {
        public bool IsCollapsed { get; set; }
        public bool IsEnabled { get; set; } = true;
        public int CollapseCalls { get; private set; }
        public bool EnabledInsideCollapse { get; private set; }
        public bool StaysOpen { get; set; }
        public Exception? Throws { get; set; }

        public void SetEnabled(bool enabled) => IsEnabled = enabled;

        public void Collapse()
        {
            CollapseCalls++;
            EnabledInsideCollapse = IsEnabled;
            if (Throws != null)
                throw Throws;
            if (IsEnabled && !StaysOpen)
                IsCollapsed = true;
        }
    }

    private static FakeDropDown Open() => new() { IsCollapsed = false };

    private static FakeDropDown Closed() => new() { IsCollapsed = true };

    [Fact]
    public void CollapseOpen_OnlyCollapsesOpenEntriesOfThatOwner()
    {
        var registry = new DropDownRegistry();
        var a = new object();
        var b = new object();
        var x = Open();
        var y = Closed();
        var z = Open();
        registry.Register(a, "x", x);
        registry.Register(a, "y", y);
        registry.Register(b, "z", z);

        var result = registry.CollapseOpen(a);

        Assert.Equal(new[] { "x" }, result.Collapsed);
        Assert.Empty(result.Failed);
        Assert.True(x.IsCollapsed);
        Assert.False(z.IsCollapsed);
        Assert.Equal(0, y.CollapseCalls);
        Assert.Equal(0, z.CollapseCalls);
    }

    [Fact]
    public void CollapseOpen_TwoOpenEntries_CollapsesAndNamesBoth()
    {
        var registry = new DropDownRegistry();
        var owner = new object();
        var x = Open();
        var y = Open();
        registry.Register(owner, "x", x);
        registry.Register(owner, "y", y);

        var result = registry.CollapseOpen(owner);

        Assert.Equal(new[] { "x", "y" }, result.Collapsed);
        Assert.True(x.IsCollapsed);
        Assert.True(y.IsCollapsed);
        Assert.Empty(registry.Open(owner));
    }

    [Fact]
    public void CollapseOpen_DisabledOpenEntry_CollapsesWhileEnabledAndEndsDisabled()
    {
        var registry = new DropDownRegistry();
        var owner = new object();
        var x = Open();
        x.IsEnabled = false;
        registry.Register(owner, "x", x);

        var result = registry.CollapseOpen(owner);

        Assert.Equal(new[] { "x" }, result.Collapsed);
        Assert.True(x.IsCollapsed);
        Assert.True(x.EnabledInsideCollapse);
        Assert.False(x.IsEnabled);
    }

    [Fact]
    public void CollapseOpen_EnabledEntry_StaysEnabled()
    {
        var registry = new DropDownRegistry();
        var owner = new object();
        var x = Open();
        registry.Register(owner, "x", x);

        registry.CollapseOpen(owner);

        Assert.True(x.IsEnabled);
    }

    [Fact]
    public void CollapseOpen_ThrowingEntryAndStuckEntry_AreReportedAndTheNextOneStillCollapses()
    {
        var registry = new DropDownRegistry();
        var owner = new object();
        var thrower = Open();
        thrower.Throws = new InvalidOperationException("boom");
        thrower.IsEnabled = false;
        var stuck = Open();
        stuck.StaysOpen = true;
        var fine = Open();
        registry.Register(owner, "thrower", thrower);
        registry.Register(owner, "stuck", stuck);
        registry.Register(owner, "fine", fine);

        var result = registry.CollapseOpen(owner);

        Assert.Equal(new[] { "fine" }, result.Collapsed);
        Assert.Equal(
            new[]
            {
                new DropDownCollapseFailure("thrower", "boom"),
                new DropDownCollapseFailure("stuck", "still open after Collapse"),
            },
            result.Failed);
        Assert.True(fine.IsCollapsed);
        Assert.False(thrower.IsEnabled);
    }

    [Fact]
    public void Register_SameNameForSameOwner_ReplacesTheEntry()
    {
        var registry = new DropDownRegistry();
        var owner = new object();
        var d1 = Open();
        var d2 = Open();
        registry.Register(owner, "x", d1);
        registry.Register(owner, "x", d2);

        var result = registry.CollapseOpen(owner);

        Assert.Equal(new[] { "x" }, registry.Registered(owner));
        Assert.Equal(new[] { "x" }, result.Collapsed);
        Assert.Equal(0, d1.CollapseCalls);
        Assert.Equal(1, d2.CollapseCalls);
    }

    [Fact]
    public void Forget_EmptiesOnlyThatOwner()
    {
        var registry = new DropDownRegistry();
        var a = new object();
        var b = new object();
        registry.Register(a, "x", Open());
        registry.Register(b, "z", Open());

        registry.Forget(a);

        Assert.Empty(registry.Registered(a));
        Assert.Equal(new[] { "z" }, registry.Registered(b));
    }

    [Fact]
    public void Unregister_RemovesOnlyThatName()
    {
        var registry = new DropDownRegistry();
        var owner = new object();
        registry.Register(owner, "x", Open());
        registry.Register(owner, "y", Open());

        registry.Unregister(owner, "x");

        Assert.Equal(new[] { "y" }, registry.Registered(owner));
    }

    [Fact]
    public void Owners_EqualButDistinctObjects_StayApart()
    {
        var registry = new DropDownRegistry();
        var first = new EqualOwner();
        var second = new EqualOwner();
        var d1 = Open();
        var d2 = Open();
        registry.Register(first, "x", d1);
        registry.Register(second, "x", d2);

        registry.CollapseOpen(first);

        Assert.True(d1.IsCollapsed);
        Assert.False(d2.IsCollapsed);
        Assert.Equal(new[] { "x" }, registry.Open(second));
    }

    [Fact]
    public void UnknownOwner_YieldsEmptyResults()
    {
        var registry = new DropDownRegistry();
        var owner = new object();

        var result = registry.CollapseOpen(owner);

        Assert.Empty(result.Collapsed);
        Assert.Empty(result.Failed);
        Assert.Empty(registry.Registered(owner));
        Assert.Empty(registry.Open(owner));
    }

    private sealed class EqualOwner
    {
        public override bool Equals(object? obj) => obj is EqualOwner;

        public override int GetHashCode() => 1;
    }
}
