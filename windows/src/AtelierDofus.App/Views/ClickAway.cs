using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace AtelierDofus.App.Views;

public static class ClickAway
{
    public static void LeavesTheBoxIn(Type window) => EventManager.RegisterClassHandler(window, UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler(OnPressed));

    private static void OnPressed(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || Keyboard.FocusedElement is not TextBox box || e.OriginalSource is not DependencyObject pressed) return;
        var isInAnotherWindowOrPopup = PresentationSource.FromDependencyObject(pressed) != PresentationSource.FromVisual(box);
        if (isInAnotherWindowOrPopup || AndItsParents(pressed).Any(HandlesItsOwnClicks)) return;
        Keyboard.ClearFocus();
        FocusManager.SetFocusedElement(FocusManager.GetFocusScope(box), null);
        Keyboard.Focus((IInputElement)sender);
    }

    private static bool HandlesItsOwnClicks(DependencyObject element) => element
        is TextBoxBase or PasswordBox or ComboBox or ListBoxItem or TabItem or ScrollBar or Thumb
        or (ButtonBase and not DataGridColumnHeader);

    private static IEnumerable<DependencyObject> AndItsParents(DependencyObject? element)
    {
        for (; element is not null; element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element)) yield return element;
    }
}
