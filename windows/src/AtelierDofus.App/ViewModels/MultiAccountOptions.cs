using AtelierDofus.Core.Storage;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtelierDofus.App.ViewModels;

public sealed partial class MultiAccountOptions : ObservableObject
{
    private const string ShortcutsSetting = "raccourcis-multicompte";
    private const string ReadingSetting = "lecture-inventaires";

    private readonly SettingsStore settings;

    public MultiAccountOptions(SettingsStore settings)
    {
        this.settings = settings;
        HasShortcuts = settings.ReadFlag(ShortcutsSetting, fallback: true);
        IsReading = settings.ReadFlag(ReadingSetting, fallback: true);
    }

    [ObservableProperty]
    public partial bool HasShortcuts { get; set; }

    [ObservableProperty]
    public partial bool IsReading { get; set; }

    partial void OnHasShortcutsChanged(bool value) => settings.Write(ShortcutsSetting, value.ToString());

    partial void OnIsReadingChanged(bool value) => settings.Write(ReadingSetting, value.ToString());
}
