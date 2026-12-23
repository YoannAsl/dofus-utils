using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using AtelierDofus.App.Views;

namespace AtelierDofus.Tests;

public sealed class ClearButtonTests
{
    [Fact]
    public void Clearing_a_price_with_its_button_saves_the_empty_price_on_leaving() => WindowsThread.Run(() =>
    {
        ClearButton.LeaveFocusInTheBox();
        var price = new PriceBox { Price = 619 };
        var elsewhere = new TextBox();
        var panel = new StackPanel { Children = { price, elsewhere } };
        panel.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/PresentationFramework.Fluent;component/Themes/Fluent.Dark.xaml", UriKind.Relative)));
        using var window = new HwndSource(new HwndSourceParameters("test", 400, 300) { WindowStyle = 0 }) { RootVisual = panel };
        panel.UpdateLayout();

        Keyboard.Focus(price);
        var clear = (Button)price.Template.FindName("DeleteButton", price);
        foreach (var press in new[] { UIElement.PreviewMouseDownEvent, UIElement.MouseLeftButtonDownEvent })
        {
            clear.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = press });
        }
        clear.ReleaseMouseCapture();
        Assert.True(price.IsKeyboardFocused);
        ((RoutedCommand)clear.Command).Execute(null, clear);
        Assert.Equal(("", 619L), (price.Text, price.Price));

        Keyboard.Focus(elsewhere);
        Assert.Null(price.Price);
    });
}
