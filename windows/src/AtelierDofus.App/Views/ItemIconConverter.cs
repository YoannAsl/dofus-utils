using System.Globalization;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace AtelierDofus.App.Views;

public sealed class ItemIconConverter : IValueConverter
{
    private const int SharpestSizeInPixels = 80;
    private const int LargestCache = 400;

    private readonly Dictionary<string, BitmapImage> icons = [];

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string address || !Uri.TryCreate(address, UriKind.Absolute, out var source)) return null;
        if (icons.TryGetValue(address, out var known)) return known;
        if (icons.Count >= LargestCache) icons.Clear();
        return icons[address] = Load(address, source);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    private BitmapImage Load(string address, Uri source)
    {
        var icon = new BitmapImage();
        icon.DownloadFailed += (_, _) => icons.Remove(address);
        icon.DecodeFailed += (_, _) => icons.Remove(address);
        icon.BeginInit();
        icon.DecodePixelWidth = SharpestSizeInPixels;
        icon.CacheOption = BitmapCacheOption.OnLoad;
        icon.UriSource = source;
        icon.EndInit();
        return icon;
    }
}
