using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AtelierDofus.App.Views;

public static class ClearButton
{
    private const string NameInTheme = "DeleteButton";

    public static void LeaveFocusInTheBox() => EventManager.RegisterClassHandler(typeof(TextBox), UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler(OnPressed));

    private static void OnPressed(object sender, MouseButtonEventArgs e)
    {
        var box = (TextBox)sender;
        if (box.Template?.FindName(NameInTheme, box) is Button button) button.Focusable = false;
    }
}
