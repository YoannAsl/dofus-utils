using System.Windows;
using System.Windows.Controls;
using AtelierDofus.Core.Items;

namespace AtelierDofus.App.Views;

public partial class ItemNameLink : UserControl
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(GameItem), typeof(ItemNameLink), new(null, (link, change) => link.SetValue(CanOpenKey, change.NewValue is GameItem { Id: > 0 })));

    public static readonly DependencyProperty NoteProperty = DependencyProperty.Register(nameof(Note), typeof(string), typeof(ItemNameLink));

    public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(ItemNameLink), new(28.0));

    private static readonly DependencyPropertyKey CanOpenKey = DependencyProperty.RegisterReadOnly(nameof(CanOpen), typeof(bool), typeof(ItemNameLink), new(false));

    public ItemNameLink() => InitializeComponent();

    public GameItem? Item
    {
        get => (GameItem?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    public string? Note
    {
        get => (string?)GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }

    public double IconSize
    {
        get => (double)GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public bool CanOpen => (bool)GetValue(CanOpenKey.DependencyProperty);

    public void FocusName() => Open.Focus();
}
