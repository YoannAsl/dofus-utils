using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;
using AtelierDofus.Core.Items;

namespace AtelierDofus.Tests;

public sealed class ItemPickerTests
{
    private static readonly GameItem[] Items = [new(1, "Anneau Brûlé"), new(2, "Anneau Brisé"), new(3, "Anneau Perdu")];

    private readonly ItemPickerViewModel picker = new((text, _) => Task.FromResult<IReadOnlyList<GameItem>>([.. Items.Where(item => item.Name.Contains(text, StringComparison.Ordinal))]), "Objet", "Aucun objet trouvé.", _ => null);
    private readonly List<string> picked = [];

    public ItemPickerTests() => picker.Picked += item => picked.Add(item.Name);

    [Theory]
    [InlineData("Anneau Brûlé")]
    [InlineData("Anneau Brûlé", Key.Up)]
    [InlineData("Anneau Brûlé", Key.Down)]
    [InlineData("Anneau Brisé", Key.Down, Key.Down)]
    [InlineData("Anneau Brisé", Key.Down, Key.Down, Key.Down, Key.Down, Key.Up)]
    [InlineData("Anneau Brûlé", Key.Down, Key.Down, Key.Up, Key.Up)]
    public void Enter_takes_the_highlighted_result_or_the_first(string expected, params Key[] arrows)
    {
        picker.Text = "Anneau";
        Press([.. arrows, Key.Enter]);
        Assert.Equal([expected], picked);
        Assert.False(picker.IsOpen);
    }

    [Fact]
    public async Task Enter_takes_the_name_typed_in_full()
    {
        var index = new ItemNameIndex([new(1, "Griffe de Fer", 150, null, true, true), new(2, "Fer", 1, null, true, true)]);
        var search = new ItemPickerViewModel((text, _) => Task.FromResult(index.Search(text, 8, _ => true)), "Objet", "Aucun objet trouvé.") { Text = "fer" };
        while (search.Status is not null) await Task.Delay(20);
        search.PickHighlightedOrFirstCommand.Execute(null);
        Assert.Equal("Fer", search.Item?.Name);
    }

    [Fact]
    public void New_results_reset_the_highlight()
    {
        picker.Text = "Anneau";
        Press(Key.Down, Key.Down);
        Assert.Equal("Anneau Brisé", picker.Highlighted?.Name);

        picker.Text = "Anneau B";
        Assert.Null(picker.Highlighted);
        Press(Key.Enter);
        Assert.Equal(["Anneau Brûlé"], picked);
    }

    [Fact]
    public void Escape_closes_the_list_and_forgets_the_highlight()
    {
        picker.Text = "Anneau";
        Press(Key.Down, Key.Escape, Key.Down);
        Assert.Equal((false, null), (picker.IsOpen, picker.Highlighted));
        Assert.Empty(picked);
    }

    [Fact]
    public void Arrows_do_nothing_without_a_result()
    {
        picker.Text = "zzz";
        Press(Key.Down, Key.Up, Key.Enter);
        Assert.Equal(("Aucun objet trouvé.", null), (picker.Status, picker.Highlighted));
        Assert.Empty(picked);
    }

    [Fact]
    public void An_offered_rune_can_be_taken_with_the_arrows()
    {
        var runes = ItemPickerViewModel.ForDenseRunes("Rune");
        runes.Browse();
        runes.MoveHighlight(1);
        runes.MoveHighlight(1);
        var second = runes.Suggestions[1];
        runes.PickHighlightedOrFirstCommand.Execute(null);
        Assert.Same(second, runes.Item);

        runes.Browse();
        Assert.Null(runes.Highlighted);
    }

    private void Press(params Key[] keys) => AppThread.Run(() =>
    {
        var view = new ItemPicker();
        BindingOperations.ClearBinding((Popup)view.FindName("Results"), Popup.IsOpenProperty);
        view.DataContext = picker;
        using var window = new HwndSource(new HwndSourceParameters("test", 400, 300) { WindowStyle = 0 }) { RootVisual = view };
        var box = (TextBox)view.FindName("SearchBox");
        foreach (var key in keys) box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, window, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
    });
}
