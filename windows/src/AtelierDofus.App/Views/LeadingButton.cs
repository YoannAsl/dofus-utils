using System.Windows;
using System.Windows.Controls;

namespace AtelierDofus.App.Views;

public sealed class LeadingButton : Button
{
    public static readonly DependencyProperty IsLeadingProperty = DependencyProperty.Register(nameof(IsLeading), typeof(bool), typeof(LeadingButton), new(false, (button, _) => ((LeadingButton)button).ShowRole()));

    public LeadingButton() => ShowRole();

    public bool IsLeading
    {
        get => (bool)GetValue(IsLeadingProperty);
        set => SetValue(IsLeadingProperty, value);
    }

    private void ShowRole() => SetResourceReference(StyleProperty, IsLeading ? "AccentButtonStyle" : typeof(Button));
}
