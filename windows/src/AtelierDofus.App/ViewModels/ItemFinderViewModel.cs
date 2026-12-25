using System.Collections.ObjectModel;
using System.Net.Http;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AtelierDofus.App.Capture;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Inventories;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.MultiAccount;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed partial class FoundItemViewModel(FoundItem found, bool isSure) : ObservableObject
{
    public string Character { get; } = found.Character;
    public string Place { get; } = found.Place == ItemPlace.Bank ? "Banque" : "Inventaire";
    public string Quantity { get; } = found.Item.Quantity is { } quantity ? $"× {French.Number(quantity)}" : "Quantité non lue";
    public BitmapSource Picture { get; } = ImageConversion.ToBitmap(found.Item.Picture.ToImage());
    public bool IsUnsure { get; } = !isSure;

    [ObservableProperty]
    public partial string Seen { get; private set; } = SeenAgo(found);

    public void Refresh() => Seen = SeenAgo(found);

    private static string SeenAgo(FoundItem found) => $"Vu {French.Ago(DateTimeOffset.Now - found.Item.SeenAt)}";
}

public sealed partial class ItemFinderViewModel : ObservableObject, IDisposable
{
    private const string ReadingSetting = "lecture-inventaires";
    private const int MostNames = 3;
    private const int MostResults = 40;
    private static readonly TimeSpan AgePace = TimeSpan.FromSeconds(30);

    private readonly SettingsStore settings;
    private readonly CharacterItemsArchive archive;
    private readonly ItemSuggestions items;
    private readonly ItemIconStore icons;
    private readonly AccountSwitcher switcher;
    private readonly IInventoryWatch watch;
    private readonly Dispatcher dispatcher;
    private readonly DispatcherTimer ages;
    private CancellationTokenSource? searching;
    private IReadOnlyList<CharacterItems> characters = [];

    public ItemFinderViewModel(SettingsStore settings, CharacterItemsArchive archive, ItemSuggestions items, ItemIconStore icons, AccountSwitcher switcher, IInventoryWatch watch, Dispatcher dispatcher)
    {
        this.settings = settings;
        this.archive = archive;
        this.items = items;
        this.icons = icons;
        this.switcher = switcher;
        this.watch = watch;
        this.dispatcher = dispatcher;
        ages = new(AgePace, DispatcherPriority.Background, (_, _) => ShowAges(), dispatcher);
        Picker = new(items.AnyAsync, "Objet à retrouver", "Aucun objet trouvé.");
        Picker.Picked += item => _ = SearchAsync(item);
        Picker.Edited += Clear;
        archive.Changed += OnRead;
        IsReading = settings.ReadFlag(ReadingSetting, fallback: true);
        if (IsReading) watch.Start();
    }

    public ItemPickerViewModel Picker { get; }

    public ObservableCollection<FoundItemViewModel> Results { get; } = [];

    [ObservableProperty]
    public partial bool IsReading { get; set; }

    [ObservableProperty]
    public partial string? Status { get; private set; }

    [ObservableProperty]
    public partial string? NotSeen { get; private set; }

    [ObservableProperty]
    public partial string? OpeningProblem { get; private set; }

    public void Dispose()
    {
        archive.Changed -= OnRead;
        ages.Stop();
        searching?.Cancel();
        watch.Dispose();
    }

    partial void OnIsReadingChanged(bool value)
    {
        settings.Write(ReadingSetting, value.ToString());
        if (value) watch.Start();
        else watch.Stop();
    }

    [RelayCommand]
    private void Open(FoundItemViewModel found) => OpeningProblem = switcher.GoTo(found.Character) switch
    {
        SwitchResult.None => $"{found.Character} n’est pas ouvert.",
        SwitchResult.Refused => "Windows a refusé de changer de fenêtre.",
        _ => null,
    };

    private void OnRead() => dispatcher.InvokeAsync(() =>
    {
        if (Picker.Item is { } item) _ = SearchAsync(item);
    });

    private void Clear()
    {
        searching?.Cancel();
        Results.Clear();
        (Status, NotSeen, OpeningProblem) = (null, null, null);
    }

    private async Task SearchAsync(GameItem item)
    {
        searching?.Cancel();
        searching = new();
        var cancellation = searching.Token;
        OpeningProblem = null;
        if (item.IconId is not { } iconId)
        {
            Show([], [], "DofusDB n’a pas d’image pour cet objet.");
            return;
        }
        if (Results.Count == 0) Status = "Recherche…";
        try
        {
            var icon = await icons.GetAsync(iconId, cancellation);
            if (icon is null)
            {
                Show([], [], "L’image de cet objet est illisible.");
                return;
            }
            var (read, found) = await Task.Run(() =>
            {
                var all = archive.LoadAll();
                return (all, ItemSearch.Find(icon, all));
            }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            var lookalikes = items.OthersWithIcon(item);
            Show(read, [.. found.Take(MostResults).Select(match => new FoundItemViewModel(match, match.IsSure && lookalikes.Count == 0))], read.Count == 0 ? "Aucun inventaire lu. Ouvre un inventaire ou une banque dans Dofus." : LookalikesIn(lookalikes, found.Count));
        }
        catch (OperationCanceledException)
        {
        }
        catch (HttpRequestException)
        {
            Show([], [], "Image de l’objet indisponible : DofusDB ne répond pas.");
        }
    }

    private void Show(IReadOnlyList<CharacterItems> read, IReadOnlyList<FoundItemViewModel> found, string? status)
    {
        characters = [.. read.Where(character => !found.Any(result => result.Character == character.Character)).OrderBy(character => character.Character, French.Alphabetical)];
        Results.Clear();
        foreach (var result in found) Results.Add(result);
        Status = status;
        ShowAges();
    }

    private void ShowAges()
    {
        foreach (var result in Results) result.Refresh();
        NotSeen = characters.Count == 0 ? null : string.Join(Environment.NewLine, characters.Select(character => $"Pas vu chez {character.Character} ({ReadingsOf(character)})"));
    }

    private static string ReadingsOf(CharacterItems character)
    {
        return $"inventaire {ReadingOf(ItemPlace.Inventory, "jamais lu")}, banque {ReadingOf(ItemPlace.Bank, "jamais lue")}";

        string ReadingOf(ItemPlace place, string never) => character.LastSeen(place) is { } seen ? $"lu{(place == ItemPlace.Bank ? "e" : "")} {French.Ago(DateTimeOffset.Now - seen)}" : never;
    }

    private static string? LookalikesIn(IReadOnlyList<string> names, int found) =>
        names.Count == 0 || found == 0 ? null : $"Même image que {string.Join(", ", names.Take(MostNames))}{(names.Count > MostNames ? "…" : "")}";
}
