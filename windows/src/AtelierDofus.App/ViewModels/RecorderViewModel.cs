using System.Collections.ObjectModel;
using System.Windows.Threading;
using AtelierDofus.App.Capture;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Smithmagic;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed partial class UsedRuneViewModel(RecorderViewModel recorder, string sessionId, SessionRune use) : ObservableObject
{
    private SessionRune use = use;
    private string? unfinishedCount;

    public Rune Rune { get; } = GameData.SmithmagicRune(use.RuneId)!;
    public bool IsFrozen => use.FrozenPrice is not null;
    public string FrozenText => use.FrozenPrice is { } price ? French.Money(price) : "";
    public double? UnitPrice => use.FrozenPrice ?? Price;
    public string CostText => UnitPrice is { } price ? French.Money(use.Count * price) : "–";

    public string Count
    {
        get => unfinishedCount ?? $"{use.Count}";
        set
        {
            var count = FormNumbers.Quantity(value);
            unfinishedCount = count is null ? value : null;
            if (count is not null) recorder.SetCount(sessionId, use.RuneId, count.Value);
        }
    }

    public long? Price
    {
        get => recorder.Book.Get(Rune.ToItem());
        set => recorder.Book.Set(Rune.ToItem(), value);
    }

    [RelayCommand]
    private void FinishCount()
    {
        if (unfinishedCount is not { } typed) return;
        unfinishedCount = null;
        OnPropertyChanged(nameof(Count));
        if (typed.Trim() is "" or "0") recorder.RemoveRune(sessionId, use);
    }

    public void Receive(SessionRune latest)
    {
        if (use != latest)
        {
            use = latest;
            OnPropertyChanged(string.Empty);
            return;
        }
        foreach (var name in new[] { nameof(Price), nameof(CostText) }) OnPropertyChanged(name);
    }
}

public sealed partial class SessionViewModel : ObservableObject
{
    private readonly RecorderViewModel recorder;
    private SmithmagicSession session;

    public SessionViewModel(RecorderViewModel recorder, SmithmagicSession session)
    {
        this.recorder = recorder;
        this.session = session;
        ItemPicker = recorder.NewItemPicker("Objet forgemagé");
        ItemPicker.Fill(null, session.ReadName);
        ItemPicker.Picked += item => recorder.Save(this.session with { Item = SessionItem.Of(item) });
        RunePicker = ItemPickerViewModel.ForRunes([.. GameData.Runes, .. GameData.TranscendenceRunes], GameData.FindSmithmagicRune, "Ajouter une rune");
        RunePicker.Picked += rune =>
        {
            recorder.Save(this.session.Using(rune.Id, this.session.CountOf(rune.Id) + 1));
            RunePicker.Fill(null);
        };
        Receive(session);
    }

    public string Id => session.Id;
    public ItemPickerViewModel ItemPicker { get; }
    public ItemPickerViewModel RunePicker { get; }
    public ObservableCollection<UsedRuneViewModel> Runes { get; } = [];
    public GameItem? Item => session.Item is { } item ? Items.Of(item) : null;
    public bool HasItem => session.Item is not null;
    public bool HasRunes => Runes.Count > 0;
    public string Name => session.Item?.Name ?? (session.ReadName.Length > 0 ? session.ReadName : "Objet inconnu");
    public string? LevelText => session.Item?.Level is { } level ? $"Niv. {level}" : null;
    public bool CanResume => !recorder.IsRecording;
    public bool CanSave => session.ToTrade(recorder.Book.Get) is not null;

    public string? BlockedText
    {
        get
        {
            var used = session.Runes.Where(rune => rune.Count > 0).ToList();
            var unpriced = used.Where(rune => (rune.FrozenPrice ?? recorder.Book.Get(rune.RuneId)) is null).Select(rune => GameData.SmithmagicRune(rune.RuneId)?.ShortName).ToList();
            return CanSave ? null
                : session.Item is null ? "Choisis l’objet forgemagé."
                : used.Count == 0 ? "Ajoute les runes passées."
                : $"{French.MissingPrices(unpriced.Count)} : {string.Join(", ", unpriced)}";
        }
    }

    public string TotalText
    {
        get
        {
            var used = session.Runes.Where(rune => rune.Count > 0).Select(rune => (rune.Count, Price: rune.FrozenPrice ?? recorder.Book.Get(rune.RuneId))).ToList();
            var count = used.Sum(rune => rune.Count);
            var missing = used.Count(rune => rune.Price is null);
            return $"{French.Number(count)} {French.Plural(count, "rune")} · {French.AtLeast(French.Money(used.Sum(rune => rune.Count * (rune.Price ?? 0))), missing > 0)}";
        }
    }

    public void Receive(SmithmagicSession latest)
    {
        session = latest;
        if (!Runes.Select(rune => (long)rune.Rune.Id).SequenceEqual(latest.Runes.Select(rune => rune.RuneId)))
        {
            var known = Runes.ToDictionary(rune => (long)rune.Rune.Id);
            Runes.Clear();
            foreach (var rune in latest.Runes) Runes.Add(known.GetValueOrDefault(rune.RuneId) ?? new(recorder, latest.Id, rune));
        }
        foreach (var (row, rune) in Runes.Zip(latest.Runes)) row.Receive(rune);
        OnPropertyChanged(string.Empty);
        SaveCommand.NotifyCanExecuteChanged();
        ResumeCommand.NotifyCanExecuteChanged();
    }

    public void Refresh() => Receive(session);

    [RelayCommand]
    private void Change()
    {
        ItemPicker.Fill(null, Name);
        recorder.Save(session with { Item = null });
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() => recorder.SaveAsTrade(session);

    [RelayCommand(CanExecute = nameof(CanResume))]
    private void Resume() => recorder.Resume(session);

    [RelayCommand]
    private void Discard() => recorder.Discard(session);
}

public sealed partial class RecorderViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan LastReading = TimeSpan.FromSeconds(2);

    private readonly SmithmagicSessionStore sessions;
    private readonly SmithmagicRecorder recorder;
    private readonly ItemSuggestions items;
    private readonly Notifications notifications;
    private readonly IForgeWatch watch;
    private readonly DispatcherTimer ending;
    private ForgeStatus status;

    public RecorderViewModel(SmithmagicSessionStore sessions, SmithmagicRecorder recorder, PriceBook book, ItemSuggestions items, Notifications notifications, Func<Func<ForgeUpdate, Task>, IForgeWatch> watchWith)
    {
        this.sessions = sessions;
        this.recorder = recorder;
        this.items = items;
        this.notifications = notifications;
        Book = book;
        watch = watchWith(Handle);
        ending = new(LastReading, DispatcherPriority.Normal, (_, _) => EndWatching(), Dispatcher.CurrentDispatcher) { IsEnabled = false };
        ChosenItem = NewItemPicker("Objet à forgemager");
        ChosenItem.Edited += () => recorder.Choose(null);
        ChosenItem.Picked += item => recorder.Choose(SessionItem.Of(item));
        sessions.Changed += ShowSessions;
        recorder.Changed += () => OnPropertyChanged(nameof(StatusText));
        ShowSessions();
    }

    public event Action<string>? Reopened;

    public PriceBook Book { get; }
    public ItemPickerViewModel ChosenItem { get; }
    public ObservableCollection<SessionViewModel> Sessions { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsIdle))]
    public partial bool IsRecording { get; private set; }

    public bool IsIdle => !IsRecording;

    public string StatusText
    {
        get
        {
            if (!IsRecording) return "Compte les runes que tu passes en lisant leurs stocks dans l’atelier.";
            var isReading = status == ForgeStatus.Watching;
            var item = recorder.ItemInForge.Length > 0 ? recorder.ItemInForge : isReading && recorder.AreStocksRead ? "objet non reconnu" : null;
            return string.Join(" · ", new[] { Describe(status), item, isReading && !recorder.AreStocksRead ? "stocks de runes illisibles" : null }.Where(part => part is not null));
        }
    }

    public ItemPickerViewModel NewItemPicker(string label) => new(items.EquipmentAsync, label, "Aucun équipement trouvé.");

    public void Save(SmithmagicSession session) => sessions.Save(session);

    public void SetCount(string sessionId, long runeId, long count)
    {
        if (sessions.Find(sessionId) is { } session) sessions.Save(session.Using(runeId, count));
    }

    public void RemoveRune(string sessionId, SessionRune use)
    {
        SetCount(sessionId, use.RuneId, 0);
        notifications.Show($"{GameData.SmithmagicRune(use.RuneId)!.ShortName} retirée.", () => PutBack(sessionId, use));
    }

    private void PutBack(string sessionId, SessionRune use)
    {
        if (sessions.Find(sessionId) is { } session) sessions.Save(session with { Runes = [.. session.Runes.Where(rune => rune.RuneId != use.RuneId), use] });
    }

    public void SaveAsTrade(SmithmagicSession session)
    {
        if (session.ToTrade(Book.Get) is not { } trade) return;
        if (!IsRecording) EndWatching();
        sessions.SaveAsTrade(session, trade);
        notifications.Show($"Forgemagie enregistrée · {trade.ItemName} · {French.Money(trade.Amount)}");
    }

    public void Discard(SmithmagicSession session)
    {
        if (!IsRecording) EndWatching();
        sessions.Delete(session.Id);
        notifications.Show("Session retirée.", () => sessions.PutFirst(session));
    }

    public void Resume(SmithmagicSession session)
    {
        recorder.Resume(session);
        Watch();
    }

    public SmithmagicSession Reopen(Trade trade)
    {
        var session = sessions.Find(trade.Id) ?? SmithmagicSession.Of(trade);
        sessions.PutFirst(session);
        Reopened?.Invoke(session.Id);
        return session;
    }

    public void Resume(Trade trade)
    {
        Resume(sessions.Find(trade.Id) ?? Reopen(trade));
        Reopened?.Invoke(trade.Id);
    }

    public void Refresh()
    {
        foreach (var session in Sessions) session.Refresh();
    }

    public void Dispose()
    {
        ending.Stop();
        watch.Dispose();
    }

    public Task Handle(ForgeUpdate update)
    {
        status = update.Status;
        if (update.Status == ForgeStatus.NoForge) recorder.LeaveForge();
        if (update.Reading is { } reading) recorder.Handle(reading);
        OnPropertyChanged(nameof(StatusText));
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void Start()
    {
        recorder.Start();
        Watch();
    }

    [RelayCommand]
    private void Stop()
    {
        IsRecording = false;
        ending.Start();
        Refresh();
    }

    private void Watch()
    {
        ending.Stop();
        status = ForgeStatus.Connecting;
        IsRecording = true;
        watch.Start();
        Refresh();
    }

    private void EndWatching()
    {
        ending.Stop();
        watch.Stop();
    }

    private void ShowSessions()
    {
        var known = Sessions.ToDictionary(session => session.Id);
        var latest = sessions.All.Select(session => (Session: session, View: known.GetValueOrDefault(session.Id) ?? new(this, session))).ToList();
        if (!Sessions.SequenceEqual(latest.Select(entry => entry.View)))
        {
            Sessions.Clear();
            foreach (var (_, view) in latest) Sessions.Add(view);
        }
        foreach (var (session, view) in latest) view.Receive(session);
    }

    private static string Describe(ForgeStatus status) => status switch
    {
        ForgeStatus.Watching => "Lecture en cours",
        ForgeStatus.NoWindow => "Dofus n’est pas au premier plan",
        ForgeStatus.NoForge => "Atelier de forgemagie introuvable",
        ForgeStatus.Failing => "Erreur de lecture",
        _ => "Recherche de l’atelier…",
    };
}
