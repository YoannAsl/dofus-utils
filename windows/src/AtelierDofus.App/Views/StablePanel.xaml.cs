using System.Windows;
using System.Windows.Controls;

namespace AtelierDofus.App.Views;

public partial class StablePanel : UserControl
{
    public StablePanel() => InitializeComponent();

    private void OnPickImages(object sender, RoutedEventArgs e) => this.ReadPickedImages();
}
