using System;
using System.Collections.Generic;
using System.Linq;
using KamiToolKit.UI.Nodes.ComponentNode;

namespace Echotools.UI;

/// <summary>A dropdown that could not be collapsed, with the reason.</summary>
public sealed record DropDownCollapseFailure(string Name, string Reason);

/// <summary>Outcome of <see cref="DropDownRegistry.CollapseOpen"/>.</summary>
public sealed record DropDownCollapseResult(
    IReadOnlyList<string> Collapsed,
    IReadOnlyList<DropDownCollapseFailure> Failed);

/// <summary>
/// Finds and collapses the open dropdowns of a window.
///
/// <para><b>Why this exists.</b> Opening a KamiToolKit dropdown reattaches its popup and a
/// full-window collision node to the addon root and fills <c>AdditionalFocusableNodes</c>; only
/// <c>Collapse</c> undoes that. <c>Collapse</c> is a no-op while the dropdown is disabled, so a
/// dropdown that was disabled while open stays open. The node tree of a window is internal, so
/// registration is the only way to find its dropdowns.</para>
///
/// <para>Framework thread only, no locking, no static state: keep one instance per plugin.
/// Owners are compared by reference and must call <see cref="Forget"/> before their nodes go
/// away.</para>
/// </summary>
public sealed class DropDownRegistry
{
    private readonly Dictionary<object, List<Entry>> _entries = new(ReferenceEqualityComparer.Instance);

    public void Register<T>(object owner, string name, DropDownNode<T> node) =>
        Register(owner, name, new NodeAdapter<T>(node));

    /// <summary>Registering a name the owner already has replaces it: windows rebuild nodes on every open.</summary>
    public void Register(object owner, string name, IRegisteredDropDown dropDown)
    {
        if (!_entries.TryGetValue(owner, out var list))
            _entries[owner] = list = new List<Entry>();

        var index = list.FindIndex(e => e.Name == name);
        if (index >= 0)
            list[index] = new Entry(name, dropDown);
        else
            list.Add(new Entry(name, dropDown));
    }

    public void Unregister(object owner, string name)
    {
        if (!_entries.TryGetValue(owner, out var list))
            return;

        list.RemoveAll(e => e.Name == name);
        if (list.Count == 0)
            _entries.Remove(owner);
    }

    public void Forget(object owner) => _entries.Remove(owner);

    public IReadOnlyList<string> Registered(object owner) =>
        _entries.TryGetValue(owner, out var list) ? list.Select(e => e.Name).ToList() : [];

    public IReadOnlyList<string> Open(object owner) =>
        _entries.TryGetValue(owner, out var list)
            ? list.Where(e => !e.DropDown.IsCollapsed).Select(e => e.Name).ToList()
            : [];

    public DropDownCollapseResult CollapseOpen(object owner)
    {
        var collapsed = new List<string>();
        var failed = new List<DropDownCollapseFailure>();
        if (!_entries.TryGetValue(owner, out var list))
            return new DropDownCollapseResult(collapsed, failed);

        foreach (var entry in list.ToList())
        {
            try
            {
                if (entry.DropDown.IsCollapsed)
                    continue;

                CollapseEntry(entry.DropDown);
                if (entry.DropDown.IsCollapsed)
                    collapsed.Add(entry.Name);
                else
                    failed.Add(new DropDownCollapseFailure(entry.Name, "still open after Collapse"));
            }
            catch (Exception ex)
            {
                failed.Add(new DropDownCollapseFailure(entry.Name, ex.Message));
            }
        }

        return new DropDownCollapseResult(collapsed, failed);
    }

    private static void CollapseEntry(IRegisteredDropDown dropDown)
    {
        var wasEnabled = dropDown.IsEnabled;
        if (!wasEnabled)
            dropDown.SetEnabled(true);
        try
        {
            dropDown.Collapse();
        }
        finally
        {
            if (!wasEnabled)
                dropDown.SetEnabled(false);
        }
    }

    private sealed record Entry(string Name, IRegisteredDropDown DropDown);

    // The node's own IsEnabled (NodeFlags.Enabled) is what DropDownNode.Collapse checks, not NodeState.
    private sealed class NodeAdapter<T>(DropDownNode<T> node) : IRegisteredDropDown
    {
        public bool IsCollapsed => node.IsCollapsed;

        public bool IsEnabled => node.IsEnabled;

        public void SetEnabled(bool enabled) => node.IsEnabled = enabled;

        public void Collapse() => node.Collapse(false);
    }
}
