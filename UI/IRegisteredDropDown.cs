namespace Echotools.UI;

/// <summary>
/// What <see cref="DropDownRegistry"/> needs from a dropdown. Real dropdowns are wrapped by the
/// registry; tests implement this directly.
/// </summary>
public interface IRegisteredDropDown
{
    bool IsCollapsed { get; }

    bool IsEnabled { get; }

    void SetEnabled(bool enabled);

    void Collapse();
}
