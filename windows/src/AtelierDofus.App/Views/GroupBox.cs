using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace AtelierDofus.App.Views;

public sealed class GroupBox : ComboBox
{
    public static readonly DependencyProperty GroupProperty = DependencyProperty.Register(
        nameof(Group), typeof(string), typeof(GroupBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (box, _) => ((GroupBox)box).ShowSavedGroup()));

    public GroupBox()
    {
        SetResourceReference(StyleProperty, typeof(ComboBox));
        IsEditable = true;
        IsTextSearchEnabled = false;
    }

    public string Group
    {
        get => (string)GetValue(GroupProperty);
        set => SetValue(GroupProperty, value);
    }

    protected override void OnItemsSourceChanged(IEnumerable oldValue, IEnumerable newValue)
    {
        base.OnItemsSourceChanged(oldValue, newValue);
        ShowSavedGroup();
    }

    protected override void OnDropDownClosed(EventArgs e)
    {
        base.OnDropDownClosed(e);
        if (SelectedItem is string) Commit();
    }

    protected override void OnIsKeyboardFocusWithinChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsKeyboardFocusWithinChanged(e);
        if (e.NewValue is false) Commit();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (!IsDropDownOpen && e.Key is (Key.Enter or Key.Escape))
        {
            if (e.Key == Key.Enter) Commit();
            else ShowSavedGroup();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    private void Commit()
    {
        if (Text == Group) return;
        SetCurrentValue(GroupProperty, Text);
        BindingOperations.GetBindingExpression(this, GroupProperty)?.UpdateSource();
        BindingOperations.GetBindingExpression(this, GroupProperty)?.UpdateTarget();
        ShowSavedGroup();
    }

    private void ShowSavedGroup() => SetCurrentValue(TextProperty, Group);
}
