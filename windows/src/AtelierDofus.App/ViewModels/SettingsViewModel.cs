using System.Diagnostics;
using System.Windows;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed record Choice<T>(string Label, T Value);

public enum ThemePreference
{
    System,
    Light,
    Dark,
}

public sealed partial class SettingsViewModel : ObservableObject
{
    private const string ThemeSetting = "theme";
    private const string ShortcutSetting = "raccourci-capture";

    private readonly SettingsStore settings;
    private readonly GlobalHotkey hotkey;
    private readonly DataDirectory directory;

    public SettingsViewModel(SettingsStore settings, GlobalHotkey hotkey, DataDirectory directory, MultiAccountOptions multiAccount)
    {
        this.settings = settings;
        this.hotkey = hotkey;
        this.directory = directory;
        MultiAccount = multiAccount;
        Theme = settings.ReadChoice(ThemeSetting, ThemePreference.System);
        ApplyTheme(Theme);
        Shortcut = settings.ReadChoice(ShortcutSetting, CaptureShortcut.CtrlF9);
        ApplyShortcut(Shortcut);
    }

    public IReadOnlyList<Choice<ThemePreference>> Themes { get; } =
        [new("Système", ThemePreference.System), new("Clair", ThemePreference.Light), new("Sombre", ThemePreference.Dark)];

    public IReadOnlyList<Choice<CaptureShortcut>> Shortcuts { get; } =
        [.. new[] { CaptureShortcut.CtrlF9, CaptureShortcut.CtrlF10, CaptureShortcut.CtrlF11, CaptureShortcut.CtrlShiftF9, CaptureShortcut.None }.Select(shortcut => new Choice<CaptureShortcut>(shortcut.Label(), shortcut))];

    public MultiAccountOptions MultiAccount { get; }

    public string DataPath => directory.Path;

    [ObservableProperty]
    public partial ThemePreference Theme { get; set; }

    [ObservableProperty]
    public partial CaptureShortcut Shortcut { get; set; }

    [ObservableProperty]
    public partial string? ShortcutProblem { get; private set; }

    partial void OnThemeChanged(ThemePreference value)
    {
        settings.Write(ThemeSetting, value.ToString());
        ApplyTheme(value);
    }

    partial void OnShortcutChanged(CaptureShortcut value)
    {
        settings.Write(ShortcutSetting, value.ToString());
        ApplyShortcut(value);
    }

    [RelayCommand]
    private void OpenDataFolder() => Process.Start(new ProcessStartInfo(directory.Path) { UseShellExecute = true })?.Dispose();

    private static void ApplyTheme(ThemePreference preference)
    {
        if (Application.Current is not { } app) return;
        app.ThemeMode = preference switch
        {
            ThemePreference.Light => ThemeMode.Light,
            ThemePreference.Dark => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
    }

    private void ApplyShortcut(CaptureShortcut shortcut) =>
        ShortcutProblem = hotkey.Use(shortcut) ? null : $"{shortcut.Label()} est déjà pris par une autre application. Choisis un autre raccourci.";
}
