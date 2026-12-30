using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using AtelierDofus.App.Views;

namespace AtelierDofus.Tests;

public sealed class ClickAwayTests
{
    private static readonly Lazy<bool> Registered = new(() =>
    {
        ClickAway.LeavesTheBoxIn(typeof(Page));
        return true;
    });

    [Fact]
    public void A_click_on_the_background_or_a_text_leaves_the_box_and_saves_its_price() => WithPage(page =>
    {
        foreach (var (pressed, typed) in new (UIElement, long)[] { (page, 1500), (page.Title, 2500) })
        {
            page.TypeIn(page.Price, $"{typed}");
            Press(pressed);

            Assert.False(page.Price.IsKeyboardFocused);
            Assert.NotSame(page.Price, FocusManager.GetFocusedElement(page));
            Assert.Equal((typed, $"{typed:#\u202f###}"), (page.Price.Price!.Value, page.Price.Text));
        }
    });

    [Fact]
    public void A_click_beside_the_box_of_a_selected_row_leaves_it_without_editing_the_cell() => WithPage(page =>
    {
        page.Table.SelectedIndex = 0;
        var (box, text) = page.InRow(0);
        page.TypeIn(box, "1500");
        Press(text);

        Assert.False(box.IsKeyboardFocusWithin);
        Assert.Equal(1500, box.Price);
        Assert.Same(box, page.InRow(0).Box);
    });

    [Fact]
    public void A_click_on_another_row_a_heading_or_under_the_rows_leaves_the_box() => WithPage(page =>
    {
        var heading = VisualSearch.AllIn<DataGridColumnHeader>(page.Table).First(header => header.Column is not null);
        var underTheRows = VisualSearch.FirstIn<ScrollViewer>(page.Table)!;
        foreach (var pressed in new UIElement[] { page.InRow(1).Text, heading, underTheRows })
        {
            var (box, _) = page.InRow(0);
            page.TypeIn(box, "1500");
            Press(pressed);
            Assert.False(box.IsKeyboardFocusWithin);
            Assert.Equal(1500, box.Price);
            box.Price = null;
        }
    });

    [Fact]
    public void Controls_that_handle_their_own_clicks_leave_the_box_as_it_is() => WithPage(page =>
    {
        page.TypeIn(page.Price, "1500");
        var clear = (Button)page.Price.Template.FindName("DeleteButton", page.Price);
        foreach (var pressed in new UIElement[] { clear, page.Price, page.Suggestion, page.Choice, page.Tick, VisualSearch.FirstIn<Thumb>(page.Bar)!, page.InPopup })
        {
            PressFirst(pressed);
            Assert.True(page.Price.IsKeyboardFocused, $"{pressed}");
            Assert.Equal(("1500", null), (page.Price.Text, page.Price.Price));
        }
    });

    [Fact]
    public void A_right_click_leaves_the_box_as_it_is() => WithPage(page =>
    {
        page.TypeIn(page.Price, "1500");
        PressFirst(page, MouseButton.Right);
        Assert.True(page.Price.IsKeyboardFocused);
    });

    private static void Press(UIElement element)
    {
        PressFirst(element);
        element.RaiseEvent(Pressed(UIElement.MouseDownEvent, MouseButton.Left));
    }

    private static void PressFirst(UIElement element, MouseButton button = MouseButton.Left) => element.RaiseEvent(Pressed(UIElement.PreviewMouseDownEvent, button));

    private static MouseButtonEventArgs Pressed(RoutedEvent moment, MouseButton button) => new(Mouse.PrimaryDevice, 0, button) { RoutedEvent = moment };

    private static void WithPage(Action<Page> check) => AppThread.Run(() =>
    {
        _ = Registered.Value;
        var page = new Page();
        using var window = new HwndSource(new HwndSourceParameters("test", 500, 600) { WindowStyle = 0 }) { RootVisual = page };
        using var popup = new HwndSource(new HwndSourceParameters("popup", 100, 100) { WindowStyle = 0 }) { RootVisual = page.InPopup };
        page.UpdateLayout();
        check(page);
    });

    private sealed class Page : StackPanel
    {
        private const string Cell = """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:views="clr-namespace:AtelierDofus.App.Views;assembly=AtelierDofus">
                <StackPanel Orientation="Horizontal"><TextBlock Text="Vitalité" /><views:PriceBox /></StackPanel>
            </DataTemplate>
            """;

        public Page()
        {
            Focusable = true;
            Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/PresentationFramework.Fluent;component/Themes/Fluent.Dark.xaml", UriKind.Relative)));
            Table.Columns.Add(new DataGridTemplateColumn { Header = "Jet", CellTemplate = (DataTemplate)XamlReader.Parse(Cell) });
            foreach (var part in new UIElement[] { Title, Price, Suggestion, Choice, Tick, Bar, Table }) Children.Add(part);
            AddLogicalChild(InPopup);
        }

        public TextBlock Title { get; } = new() { Text = "Calcul de brisage" };
        public PriceBox Price { get; } = new();
        public Button Suggestion { get; } = new() { Content = "Gelano", Focusable = false };
        public ComboBox Choice { get; } = new();
        public CheckBox Tick { get; } = new();
        public ScrollBar Bar { get; } = new() { Height = 80, Maximum = 10, ViewportSize = 5 };
        public DataGrid Table { get; } = new() { AutoGenerateColumns = false, CanUserAddRows = false, Height = 250, ItemsSource = new[] { new object(), new object() } };
        public Border InPopup { get; } = new() { Background = Brushes.Transparent };

        public void TypeIn(PriceBox box, string text)
        {
            Keyboard.Focus(box);
            Assert.True(box.IsKeyboardFocused);
            box.Text = text;
        }

        public (PriceBox Box, TextBlock Text) InRow(int row)
        {
            var shown = Table.ItemContainerGenerator.ContainerFromIndex(row);
            return (VisualSearch.FirstIn<PriceBox>(shown)!, VisualSearch.FirstIn<TextBlock>(shown)!);
        }
    }
}
