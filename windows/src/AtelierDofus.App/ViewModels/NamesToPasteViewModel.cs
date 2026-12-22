using AtelierDofus.App.Capture;
using AtelierDofus.Core.Breeding;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed record LoggedBirthViewModel(string? Colour, string? Parents, MountNameViewModel? Copied, MountNameViewModel? Male, MountNameViewModel? Female, string? Remark)
{
    public static LoggedBirthViewModel Of(LoggedBirth birth)
    {
        if (birth.Reading is not { } reading) return new(null, null, null, null, null, birth.Remark);
        MountNameViewModel NameOf(Sex sex) => MountNameViewModel.Of(reading.NameOf(sex), birth.Family);
        return new(
            $"{reading.Child.Label} {reading.Sex?.Symbol()}".TrimEnd(),
            $"de {reading.Father.Label} × {reading.Mother.Label}",
            birth.Copied is { } copied ? MountNameViewModel.Of(copied, birth.Family) : null,
            birth.Copied is null ? NameOf(Sex.Male) : null,
            birth.Copied is null ? NameOf(Sex.Female) : null,
            birth.Remark);
    }
}

public sealed partial class NamesToPasteViewModel : ObservableObject, IBirthWatchListener, IDisposable
{
    private readonly BirthNames names;
    private readonly IBirthWatch watch;
    private readonly Notifications notifications;
    private MountFamily family = MountFamily.Dragodinde;

    public NamesToPasteViewModel(BirthNames names, IBirthWatch watch, Notifications notifications)
    {
        this.names = names;
        this.watch = watch;
        this.notifications = notifications;
        names.Changed += Refresh;
        names.Announced += message => notifications.Show(message);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(HasTrouble))]
    public partial BirthWatchStatus Status { get; private set; }

    public bool IsListening => names.IsListening;
    public string ToggleText => IsListening ? "Arrêter" : "Démarrer";
    public bool HasTrouble => Status == BirthWatchStatus.Failing;
    public string? StatusText => !IsListening ? null : Status switch
    {
        BirthWatchStatus.Watching => "Dofus est surveillé.",
        BirthWatchStatus.NoWindow => "En attente : mets la fenêtre de Dofus au premier plan.",
        BirthWatchStatus.Failing => "L’écran n’a pas pu être lu, nouvel essai…",
        _ => "Recherche de Dofus…",
    };
    public QueuedName? Queued => names.Queued;
    public MountNameViewModel? QueuedName => Queued is { } queued ? MountNameViewModel.Of(queued.Name, family) : null;
    public string? QueuedRole => Queued?.Role switch
    {
        NameRole.Male => "le mâle à chercher",
        NameRole.Female => "la femelle à chercher",
        NameRole.Baby => "le nom du petit",
        _ => null,
    };
    public IReadOnlyList<LoggedBirthViewModel> Births => [.. names.Log.Where(birth => birth.Family == family).Select(LoggedBirthViewModel.Of)];

    public void Follow(MountNameViewModel name) => names.Follow(name.Name, name.Slot?.Pairing, name.Slot?.Sex);

    public void Use(MountFamily chosen)
    {
        if (family == chosen) return;
        family = chosen;
        if (IsListening) names.Listen(family);
        Refresh();
    }

    public void ShowStatus(BirthWatchStatus status) => Status = status;

    public void NoteBirth(BirthSighting birth) => names.Note(birth);

    public void NotePaste(string text) => names.NotePaste(text);

    public void Step(int direction) => names.Step(direction);

    public void NoteDeafKeyboard() => notifications.Show("Windows refuse de suivre le clavier : Ctrl+V et F8 ne feront pas avancer les noms.");

    public void Dispose() => watch.Dispose();

    [RelayCommand]
    private void Toggle()
    {
        if (IsListening)
        {
            watch.Stop();
            names.Stop();
            return;
        }
        Status = BirthWatchStatus.Starting;
        names.Listen(family);
        watch.Start(this);
    }

    private void Refresh() => OnPropertyChanged(string.Empty);
}
