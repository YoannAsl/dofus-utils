using System.Windows;
using System.Windows.Controls;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class RecorderPanel : UserControl
{
    public RecorderPanel()
    {
        InitializeComponent();
        FormFocus.Follow<RecorderViewModel, string>(this, (recorder, request) => recorder.Reopened += request, (recorder, request) => recorder.Reopened -= request, Show);
    }

    private void Show(string sessionId)
    {
        var session = ((RecorderViewModel)DataContext).Sessions.FirstOrDefault(session => session.Id == sessionId);
        if (SessionList.ItemContainerGenerator.ContainerFromItem(session) is FrameworkElement card) FormFocus.ShowTopOf(card);
    }

    private void OnRunesResized(object sender, SizeChangedEventArgs e)
    {
        var card = (Panel)((FrameworkElement)sender).Parent;
        if (card.Children.OfType<ItemPicker>().FirstOrDefault(picker => picker.IsKeyboardFocusWithin) is { } picker) FormFocus.WhenReady(picker, picker.BringIntoView);
    }
}
