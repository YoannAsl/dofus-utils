using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Windows.Input;
using System.Windows.Threading;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed record CatalogCategory(string Label, string SearchHint, IReadOnlyList<int> CategoryIds)
{
    public bool IsSavedPrices => CategoryIds.Count == 0;
}

public sealed partial class PricesViewModel : ObservableObject
{
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(250);

    private readonly DofusDbClient catalog;
    private readonly PriceStore prices;
    private readonly KnownItemStore knownItems;
    private readonly BackupTransfer transfer;
    private readonly CraftListStore crafts;
    private readonly Notifications notifications;
    private readonly PriceBook book;
    private readonly TradeLog log;
    private readonly Action<GameItem, bool> openShatter;
    private readonly Action<GameItem, long?> noteSale;
    private readonly DispatcherTimer passingTime = new() { Interval = TimeSpan.FromMinutes(1) };
    private IReadOnlyList<ItemType> itemTypes = [];
    private Task<IReadOnlyList<ItemType>>? typesForSavedPrices;
    private CancellationTokenSource? loading;
    private readonly Stack<(string Place, Action Return)> wayBack = [];

    public PricesViewModel(DofusDbClient catalog, PriceStore prices, KnownItemStore knownItems, BackupTransfer transfer, CraftListStore crafts, Notifications notifications, TradeLog log, Action<GameItem, bool> openShatter, Action<GameItem, long?> noteSale)
    {
        this.catalog = catalog;
        this.prices = prices;
        this.knownItems = knownItems;
        this.transfer = transfer;
        this.crafts = crafts;
        this.notifications = notifications;
        this.log = log;
        this.openShatter = openShatter;
        this.noteSale = noteSale;
        book = new(prices, knownItems);
        Category = Categories[0];
        TypeChoices = [AllTypes];
        SelectedType = AllTypes;
        prices.Changed += OnPricesChanged;
        log.Changed += () => Detail?.Refresh();
        passingTime.Tick += (_, _) => { foreach (var row in Rows) row.RefreshAge(); Detail?.Refresh(); };
        passingTime.Start();
        Reload();
    }

    private static CatalogCategory WholeCatalog { get; } = new("Tout le catalogue", "Chercher dans tout le catalogue", [0, 1, 2]);
    private static Choice<int?> AllTypes { get; } = new("Tous les types", null);

    public IReadOnlyList<CatalogCategory> Categories { get; } =
    [
        new("Prix enregistrés", "Chercher dans tes prix", []),
        WholeCatalog,
        new("Ressources et consommables", "Chercher une ressource ou un consommable", [1, 2]),
        new("Ressources et runes", "Chercher une ressource ou une rune", [2]),
        new("Consommables", "Chercher un consommable", [1]),
        new("Équipements", "Chercher un équipement", [0]),
    ];

    public ObservableCollection<PriceRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSort), nameof(CanFilterByType))]
    public partial CatalogCategory Category { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFilterByType))]
    public partial IReadOnlyList<Choice<int?>> TypeChoices { get; private set; }

    [ObservableProperty]
    public partial Choice<int?>? SelectedType { get; set; }

    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyAction), nameof(EmptyCommand), nameof(CanRetryBelow))]
    public partial string? EmptyMessage { get; private set; }

    [ObservableProperty]
    public partial bool CanSearchCatalog { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyAction), nameof(EmptyCommand), nameof(CanRetryBelow))]
    public partial bool HasFailed { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageText), nameof(HasPages))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand), nameof(NextPageCommand))]
    public partial int Page { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageText), nameof(HasPages))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand), nameof(NextPageCommand))]
    public partial int PageCount { get; private set; }

    [ObservableProperty]
    public partial ItemDetailViewModel? Detail { get; private set; }

    public string? BackText => wayBack.TryPeek(out var last) ? $"Retour à « {last.Place} »" : null;

    public string? EmptyAction => EmptyMessage is null ? null : HasFailed ? "Réessayer" : HasNoPrice ? "Chercher dans le catalogue" : null;
    public ICommand EmptyCommand => HasFailed ? RetryCommand : SearchCatalogCommand;
    public bool CanRetryBelow => HasFailed && EmptyMessage is null;

    public bool CanSort => Category.IsSavedPrices;
    public bool CanFilterByType => !Category.IsSavedPrices && TypeChoices.Count > 1;
    public bool HasPages => PageCount > 1;
    public string PageText => $"Page {Page + 1} / {PageCount}";

    private bool HasNoPrice => Category.IsSavedPrices && prices.All.Count == 0;
    private bool HasPreviousPage => Page > 0;
    private bool HasNextPage => Page + 1 < PageCount;

    partial void OnSearchTextChanged(string value) => ReloadFromFirstPage(TypingPause);

    partial void OnCategoryChanged(CatalogCategory value)
    {
        TypeChoices = [AllTypes];
        SelectedType = AllTypes;
        ShowNothing(because: null);
        ReloadFromFirstPage(TimeSpan.Zero);
    }

    partial void OnSelectedTypeChanged(Choice<int?>? value)
    {
        if (value is not null && !Category.IsSavedPrices) ReloadFromFirstPage(TimeSpan.Zero);
    }

    [RelayCommand]
    private void SearchCatalog() => Category = WholeCatalog;

    [RelayCommand]
    private void Retry() => Reload();

    [RelayCommand(CanExecute = nameof(HasPreviousPage))]
    private void PreviousPage()
    {
        Page--;
        Reload();
    }

    [RelayCommand(CanExecute = nameof(HasNextPage))]
    private void NextPage()
    {
        Page++;
        Reload();
    }

    [RelayCommand]
    private void Open(PriceRowViewModel row)
    {
        ForgetWayBack();
        ShowDetail(row.Item, row.TypeName);
    }

    [RelayCommand]
    private void GoBack()
    {
        if (!wayBack.TryPop(out var last)) return;
        last.Return();
        OnPropertyChanged(nameof(BackText));
    }

    [RelayCommand]
    private void CloseDetail()
    {
        ForgetWayBack();
        Detail = null;
    }

    [RelayCommand]
    private void NoteSale(GameItem item) => noteSale(item, book.Get(item));

    [RelayCommand]
    private void OpenShatter(GameItem item) => openShatter(item, false);

    [RelayCommand]
    private void OpenMissingRune(GameItem item) => openShatter(item, true);

    [RelayCommand]
    private void AddToCraftList(GameItem item)
    {
        crafts.Add(item);
        notifications.Show($"Ajouté à la liste de craft · {item.Name}");
    }

    public void OpenFrom(string place, GameItem item, Action goBack)
    {
        ForgetWayBack();
        OpenWithWayBack(place, item, goBack);
    }

    public void OpenFromDetail(GameItem item)
    {
        if (Detail?.Item.Id == item.Id) return;
        if (Detail is { } open) OpenWithWayBack(open.Item.Name, item, () => { });
        else ShowDetail(item);
    }

    private void OpenWithWayBack(string place, GameItem item, Action goBack)
    {
        var before = Detail;
        wayBack.Push((place, () =>
        {
            Detail = before;
            Detail?.Refresh();
            goBack();
        }));
        ShowDetail(item);
        OnPropertyChanged(nameof(BackText));
    }

    private void ForgetWayBack()
    {
        wayBack.Clear();
        OnPropertyChanged(nameof(BackText));
    }

    private void ShowDetail(GameItem item)
    {
        var known = knownItems.Find(item.Id) is { TypeId: not null } saved ? saved : item;
        ShowDetail(known, known.TypeName ?? itemTypes.FirstOrDefault(type => type.Id == known.TypeId)?.Name ?? "");
    }

    private void ShowDetail(GameItem item, string typeName)
    {
        Detail = new(book, log, catalog, item, typeName);
        _ = Detail.LoadAsync();
    }

    public void Import(string path)
    {
        try
        {
            var backup = WebBackupReader.Read(File.ReadAllText(path));
            var imported = transfer.Import(backup);
            var alreadySaved = imported.AlreadySaved > 0 ? $" ({French.Number(imported.AlreadySaved)} {French.Plural(imported.AlreadySaved, "déjà enregistré")})" : "";
            notifications.Show($"Import terminé : {French.Number(imported.Added)} prix {French.Plural(imported.Added, "ajouté")}{alreadySaved}, {LogText(backup)}.");
        }
        catch (InvalidBackupException error)
        {
            var more = error.Problems.Count > 1 ? $" Et {error.Problems.Count - 1} autres problèmes." : "";
            notifications.Show($"Import impossible, rien n’a été modifié. {error.Problems[0]}{more}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            notifications.Show("Import impossible : le fichier ne peut pas être lu.");
        }
    }

    public void Export(string path)
    {
        try
        {
            var backup = transfer.Snapshot();
            File.WriteAllText(path, transfer.ExportForWebApp(backup));
            notifications.Show($"Export terminé : {French.Number(backup.Prices.Count)} prix, {LogText(backup)}.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            notifications.Show("Export impossible : le fichier ne peut pas être écrit.");
        }
    }

    public void ClearPrices()
    {
        prices.Clear();
        notifications.Show("Prix effacés.");
    }

    private static string LogText(WebBackup backup) =>
        $"{French.Number(backup.Shatters.Count)} {French.Plural(backup.Shatters.Count, "brisage")}, {French.Number(backup.ShatterCoefficients.Count)} {French.Plural(backup.ShatterCoefficients.Count, "coefficient")}, {French.Number(backup.Trades.Count)} {French.Plural(backup.Trades.Count, "opération")} de suivi";

    private void OnPricesChanged()
    {
        foreach (var row in Rows) row.Refresh();
        Detail?.Refresh();
        if (!Category.IsSavedPrices) return;
        var shown = Rows.Select(row => (long)row.Item.Id).ToHashSet();
        if (prices.All.Count == 0 || prices.All.Keys.Any(id => !shown.Contains(id))) Reload();
    }

    private void ReloadFromFirstPage(TimeSpan delay)
    {
        Page = 0;
        Reload(delay);
    }

    private void Reload(TimeSpan delay = default)
    {
        loading?.Cancel();
        loading = new();
        _ = LoadAsync(delay, loading.Token);
    }

    private async Task LoadAsync(TimeSpan delay, CancellationToken cancellation)
    {
        try
        {
            if (delay > TimeSpan.Zero)
            {
                Status = "Recherche…";
                await Task.Delay(delay, cancellation);
            }
            HasFailed = CanSearchCatalog = false;
            if (Category.IsSavedPrices) await LoadSavedPricesAsync(cancellation);
            else await LoadCatalogAsync(cancellation);
        }
        catch (OperationCanceledException)
        {
        }
        catch (HttpRequestException)
        {
            Status = "Catalogue DofusDB indisponible.";
            HasFailed = true;
            if (!Category.IsSavedPrices) ShowNothing(because: "DofusDB ne répond pas : réessaie dans un instant.");
        }
    }

    private void ShowNothing(string? because)
    {
        Rows.Clear();
        PageCount = 0;
        EmptyMessage = because;
    }

    private async Task LoadSavedPricesAsync(CancellationToken cancellation)
    {
        PageCount = 0;
        ShowSavedPrices();
        var unnamed = prices.All.Keys.Where(id => id <= int.MaxValue && knownItems.Find(id)?.TypeId is null).Select(id => (int)id).ToList();
        if (unnamed.Count > 0)
        {
            knownItems.Remember(await catalog.GetByIdsAsync(unnamed, cancellation));
            cancellation.ThrowIfCancellationRequested();
            ShowSavedPrices();
        }
        if (itemTypes.Count == 0 && Rows.Any(row => row.Item is { TypeName: null, TypeId: not null })) await NameTypesAsync(cancellation);
        await LoadCraftCostsAsync(cancellation);
    }

    private async Task NameTypesAsync(CancellationToken cancellation)
    {
        try
        {
            itemTypes = await (typesForSavedPrices ??= catalog.GetItemTypesAsync(CancellationToken.None)).WaitAsync(cancellation);
            cancellation.ThrowIfCancellationRequested();
            ShowSavedPrices();
        }
        catch (HttpRequestException)
        {
        }
    }

    private void ShowSavedPrices()
    {
        var wanted = GameText.Normalize(SearchText.Trim());
        var items = prices.All.Keys
            .Where(id => id <= int.MaxValue)
            .Select(id => knownItems.Find(id) ?? new GameItem((int)id, GameItem.FallbackName(id)))
            .Where(item => GameText.Normalize(item.Name).Contains(wanted, StringComparison.Ordinal) || $"{item.Id}" == wanted)
            .OrderBy(item => item.Name, StringComparer.Create(French.Culture, ignoreCase: true));
        var typeNames = itemTypes.ToDictionary(type => type.Id, type => type.Name);
        Show(items, item => item.TypeName ?? (item.TypeId is { } typeId ? typeNames.GetValueOrDefault(typeId) : null) ?? "–");
        Status = $"{French.Number(Rows.Count)} prix {French.Plural(Rows.Count, "enregistré")}";
        EmptyMessage = Rows.Count > 0 ? null
            : prices.All.Count > 0 ? "Aucun prix enregistré pour cette recherche : continue dans tout le catalogue."
            : "Aucun prix enregistré : ouvre un objet dans l’hôtel de vente de Dofus, son prix apparaîtra ici.";
        CanSearchCatalog = wanted.Length > 0 && prices.All.Count > 0;
    }

    private async Task LoadCatalogAsync(CancellationToken cancellation)
    {
        Status = itemTypes.Count == 0 ? "Chargement du catalogue…" : "Recherche…";
        if (itemTypes.Count == 0) itemTypes = await catalog.GetItemTypesAsync(cancellation);
        var categoryTypes = itemTypes.Where(type => Category.CategoryIds.Contains(type.CategoryId)).ToList();
        if (TypeChoices.Count == 1)
        {
            TypeChoices = [AllTypes, .. categoryTypes.OrderBy(type => type.Name, StringComparer.Create(French.Culture, ignoreCase: true)).Select(type => new Choice<int?>(type.Name, type.Id))];
        }

        IReadOnlyList<int> typeIds = SelectedType?.Value is { } chosen ? [chosen] : [.. categoryTypes.Select(type => type.Id)];
        var page = await catalog.SearchCatalogAsync(new(SearchText, typeIds, Page), cancellation);
        cancellation.ThrowIfCancellationRequested();
        var typeNames = itemTypes.ToDictionary(type => type.Id, type => type.Name);
        Show(page.Items, item => (item.TypeId is { } typeId ? typeNames.GetValueOrDefault(typeId) : null) ?? item.TypeName ?? "–");
        PageCount = (page.Total + DofusDbClient.PageSize - 1) / DofusDbClient.PageSize;
        Status = page.Total == 0 ? "Aucun objet trouvé." : $"{French.Number(page.Total)} {French.Plural(page.Total, "objet")}";
        EmptyMessage = page.Total == 0 ? "Aucun objet trouvé : essaie un autre nom ou un autre type." : null;
        await LoadCraftCostsAsync(cancellation);
    }

    private void Show(IEnumerable<GameItem> items, Func<GameItem, string> typeName)
    {
        var wanted = items.Select(item => (Item: item, TypeName: typeName(item))).ToList();
        var kept = wanted.ToHashSet();
        for (var index = Rows.Count - 1; index >= 0; index--)
        {
            if (!kept.Contains((Rows[index].Item, Rows[index].TypeName))) Rows.RemoveAt(index);
        }
        foreach (var (index, row) in wanted.Index())
        {
            var isShown = index < Rows.Count && Rows[index].Item == row.Item && Rows[index].TypeName == row.TypeName;
            if (!isShown) Rows.Insert(index, new(book, row.Item, row.TypeName));
        }
        while (Rows.Count > wanted.Count) Rows.RemoveAt(Rows.Count - 1);
    }

    private async Task LoadCraftCostsAsync(CancellationToken cancellation)
    {
        var craftable = Rows.Where(row => row.NeedsRecipe).ToList();
        foreach (var batch in craftable.Chunk(DofusDbClient.PageSize))
        {
            IReadOnlyDictionary<int, IReadOnlyList<RecipeIngredient>> recipes;
            try
            {
                recipes = await catalog.GetRecipesAsync([.. batch.Select(row => row.Item.Id)], cancellation);
            }
            catch (HttpRequestException)
            {
                recipes = new Dictionary<int, IReadOnlyList<RecipeIngredient>>();
            }
            cancellation.ThrowIfCancellationRequested();
            foreach (var row in batch) row.ReceiveRecipe(recipes.GetValueOrDefault(row.Item.Id));
        }
    }
}
