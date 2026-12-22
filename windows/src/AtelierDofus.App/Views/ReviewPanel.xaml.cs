using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

public partial class ReviewPanel : UserControl
{
    private const double LargestShare = 0.85;
    private const double PictureShare = 0.24;
    private const double SmallestPicture = 110;
    private const double LargestPicture = 260;

    public ReviewPanel()
    {
        InitializeComponent();
        SizeChanged += (_, change) => Picture.MaxHeight = Math.Clamp(change.NewSize.Height * PictureShare, SmallestPicture, LargestPicture);
    }

    private void OnEnlarge(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ReviewsViewModel { Preview: { } preview } || Window.GetWindow(this) is not { } owner) return;
        var large = new Window
        {
            Title = "Capture HDV",
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            MaxWidth = owner.ActualWidth * LargestShare,
            MaxHeight = owner.ActualHeight * LargestShare,
            ShowInTaskbar = false,
            Content = new Image { Source = preview, Margin = new(12), MinHeight = owner.ActualHeight / 2 },
        };
        large.KeyDown += (_, key) =>
        {
            if (key.Key == Key.Escape) large.Close();
        };
        large.Show();
    }
}
