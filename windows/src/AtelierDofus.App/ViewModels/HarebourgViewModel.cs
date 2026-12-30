using AtelierDofus.App.Capture;
using AtelierDofus.Core.Storage;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtelierDofus.App.ViewModels;

public sealed partial class HarebourgViewModel : ObservableObject, IDisposable
{
    private const string OverlaySetting = "aide-comte-harebourg";

    private readonly SettingsStore settings;
    private readonly HarebourgOverlay overlay = new();

    public HarebourgViewModel(SettingsStore settings)
    {
        this.settings = settings;
        IsOn = settings.ReadFlag(OverlaySetting, fallback: false);
    }

    public string Shortcut => HarebourgOverlay.MarkShortcut.Label;

    [ObservableProperty]
    public partial bool IsOn { get; set; }

    [ObservableProperty]
    public partial string? ShortcutProblem { get; private set; }

    public void Dispose() => overlay.Dispose();

    partial void OnIsOnChanged(bool value)
    {
        settings.Write(OverlaySetting, value.ToString());
        ShortcutProblem = null;
        if (!value) overlay.Stop();
        else if (!overlay.Start()) ShortcutProblem = $"{Shortcut} est déjà pris par une autre application. Ferme-la, puis désactive et réactive l’aide.";
    }
}
