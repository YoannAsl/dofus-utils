using System.Collections.ObjectModel;
using System.Globalization;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public enum EntryKind
{
    Craft,
    Sale,
    Shatter,
    Smithmagic,
}

public enum TrackingTab
{
    Ledgers,
    History,
}

public sealed partial class RowDetails : ObservableObject
{
    [ObservableProperty]
    public partial bool IsOpen { get; set; }
}

public sealed record LedgerRow(GameItem Item, bool IsKnown, double Crafted, double Sold, double Shattered, double Stock, double? StockValue, double? StockUnitCost, double Spent, double CraftCost, double Smithmagic, double Bought, double? UnitCost, double Income, double NetRevenue, double? UnitSale, double RuneValue, int RuneMissing, double? Margin, double UncostedSales, double Balance, RowDetails Details)
{
    public string Name => Item.Name;
    public string DetailsText => string.Join(Environment.NewLine, new[]
    {
        Item.Level is { } level ? $"Niv. {level}" : "",
        Line("Dépensé", Crafted > 0 ? $"craft {French.Money(CraftCost)}" : "", Smithmagic > 0 ? $"FM {French.Money(Smithmagic)}" : "", Bought > 0 ? $"achat {French.Money(Bought)}" : "", UnitCost is { } cost && Crafted > 1 ? $"{French.Money(cost)} / u" : ""),
        Line("Encaissé", Sold > 0 ? $"ventes {French.Money(NetRevenue)}" : "", UnitSale is { } sale && Sold > 1 ? $"{French.Money(sale)} / u" : "", Shattered > 0 ? $"runes {French.AtLeast(French.Money(RuneValue), IsIncomplete)}" : "", RuneMissing > 0 ? French.MissingPrices(RuneMissing) : ""),
        Line("Stock", StockValue is > 0 and var value ? $"≈ {French.Money(value)} au prix HDV" : ""),
        Line("Marge", UncostedSales > 0 ? $"{French.Number((long)UncostedSales)} {French.Plural((long)UncostedSales, "vente")} sans craft noté" : ""),
    }.Where(line => line.Length > 0));
    public bool HasDetails => DetailsText.Length > 0;
    public string SpentText => Spent > 0 ? French.Money(Spent) : "–";
    public bool HasIncome => Sold > 0 || Shattered > 0;
    public bool IsIncomplete => RuneMissing > 0;
    public bool IsComplete => !IsIncomplete;
    public string IncomeText => HasIncome ? French.AtLeast(French.Money(Income), IsIncomplete) : "–";

    public static LedgerRow Of(ItemLedger ledger, long? price, RowDetails details) => new(
        Items.Of(ledger), ledger.ItemId is not null, ledger.Crafted, ledger.Sold, ledger.Shattered, ledger.Stock, price * ledger.Stock, ledger.StockUnitCost, ledger.Spent, ledger.CraftCost, ledger.Smithmagic, ledger.Bought,
        ledger.UnitCost, ledger.Income, ledger.NetRevenue, ledger.UnitSale, ledger.RuneValue, ledger.RuneMissing, ledger.Margin, ledger.UncostedSales, ledger.Balance, details);

    private static string Line(string title, params string[] parts) => parts.Where(part => part.Length > 0).ToList() is { Count: > 0 } known ? $"{title} : {string.Join(" · ", known)}" : "";
}

public sealed record HistoryRow(string Id, EntryKind Kind, string Date, GameItem Item, string Runes, long Quantity, double Net, long Fees, int RuneMissing, bool IsEditing, GameSale? InGame = null)
{
    public string Name => Item.Name;
    public string DateText => SiteDate.Parse(Date) is { } date ? date.ToLocalTime().ToString("dd/MM/yy", French.Culture) : Date;
    public bool WasAlreadyNoted => InGame is { State: GameSaleState.AlreadyNoted };
    public string Note => InGame is not { } sale ? Runes : WasAlreadyNoted ? $"Déjà notée · {SoldInGame(sale)}" : $"Lue dans le jeu · {TimeInGame(sale):HH:mm}";
    public string KindLabel => Kind switch { EntryKind.Craft => "Craft", EntryKind.Smithmagic => "FM", EntryKind.Shatter => "Brisage", _ => "Vente" };
    public bool IsSmithmagic => Kind == EntryKind.Smithmagic;
    public string QuantityText => IsSmithmagic ? "–" : French.Number(Quantity);
    public string AmountNote => Fees > 0 ? $"taxe {French.Money(Fees)}" : RuneMissing > 0 ? French.MissingPrices(RuneMissing) : "";
    public double? Unit => IsSmithmagic ? null : Math.Abs(Net) / Quantity;
    public string UnitText => Unit is { } unit ? French.AtLeast(French.Money(unit), IsIncomplete) : "–";
    public bool IsIncomplete => RuneMissing > 0;
    public bool IsComplete => !IsIncomplete;

    public static HistoryRow Of(Trade trade, bool isEditing, GameSale? inGame = null) => new(
        trade.Id,
        trade.Kind switch { TradeKind.Craft => EntryKind.Craft, TradeKind.Smithmagic => EntryKind.Smithmagic, _ => EntryKind.Sale },
        trade.Date, Items.Of(trade), Describe(trade.Runes.Select(rune => (rune.RuneId, rune.Count))), trade.Quantity,
        trade.Kind == TradeKind.Sale ? trade.Amount - trade.Fees : -trade.Amount, trade.Fees, 0, isEditing, inGame);

    public static HistoryRow Of(Shatter shatter, bool isEditing)
    {
        var outcome = ShatterOutcome.Of(shatter);
        return new(shatter.Id, EntryKind.Shatter, shatter.Date, Items.Of(shatter), Describe(shatter.Runes.Select(rune => (rune.RuneId, rune.Quantity))), shatter.Quantity, outcome.Value, 0, outcome.Missing, isEditing);
    }

    public static string SoldInGame(GameSale sale) => TimeInGame(sale).ToString("dd/MM 'à' HH:mm", French.Culture);

    private static DateTime TimeInGame(GameSale sale) => DateTime.Parse(sale.Row.SoldAt, CultureInfo.InvariantCulture);

    private static string Describe(IEnumerable<(long RuneId, long Count)> runes) =>
        string.Join(" · ", runes.Select(rune => $"{French.Number(rune.Count)} × {GameData.SmithmagicRune(rune.RuneId)?.ShortName ?? $"n°{rune.RuneId}"}"));
}

public sealed class WaitingSaleRow(GameSale sale)
{
    public GameSale Sale { get; } = sale;
    public string Name => Sale.Item.Name;
    public string? IconUrl => Sale.Item.IconId is { } icon and > 0 ? DofusDbClient.IconUrl((int)icon) : null;
    public string Text => $"{HistoryRow.SoldInGame(Sale)}{(Sale.Row.Quantity > 1 ? $" · ×{French.Number(Sale.Row.Quantity)}" : "")} · {French.Money(Sale.Row.Amount)}";

    public override string ToString() => $"{Name} · {Text}";
}

public sealed class UnsoldRow
{
    public UnsoldRow(IReadOnlyList<HistoryRecord> lots, long? marketPrice)
    {
        Lots = lots;
        var sale = lots[0].Sale;
        var unitPrice = (long)Rounding.Whole((double)sale.Price / sale.Quantity);
        Name = sale.ItemName;
        IconUrl = sale.IconUrl;
        Text = string.Join(" · ", new[]
        {
            (lots.Count, sale.Quantity) switch
            {
                (1, 1) => "",
                (1, _) => $"Lot de {French.Number(sale.Quantity)}",
                (_, 1) => $"{French.Number(lots.Count)} exemplaires",
                _ => $"{French.Number(lots.Count)} lots de {French.Number(sale.Quantity)}",
            },
            $"{French.Money(sale.Price)}{(sale.Quantity > 1 ? $" le lot, soit {French.Price(unitPrice)} k/u" : lots.Count > 1 ? " l’un" : "")}",
            DateTime.Parse(sale.ListedAt, CultureInfo.InvariantCulture).ToString("dd/MM 'à' HH:mm", French.Culture),
            string.Join(", ", lots.Select(lot => lot.Character).OfType<string>().Distinct()) is { Length: > 0 } characters ? $"vu sur {characters}" : "",
        }.Where(part => part.Length > 0));
        IsAboveMarket = unitPrice > marketPrice;
        MarketText = marketPrice is not { } market ? "Pas de prix HDV enregistré"
            : IsAboveMarket ? $"Plus cher que le prix HDV enregistré : {French.Price(unitPrice)} contre {French.Price(market)} k/u"
            : $"Prix HDV enregistré : {French.Price(market)} k/u";
    }

    public IReadOnlyList<HistoryRecord> Lots { get; }
    public string Name { get; }
    public string? IconUrl { get; }
    public string Text { get; }
    public string MarketText { get; }
    public bool IsAboveMarket { get; }
    public string Key => $"{string.Join(',', Lots.Select(lot => lot.Id))}|{Text}|{MarketText}";

    public override string ToString() => $"{Name} · {Text} · {MarketText}";
}

public sealed partial class TrackingViewModel : ObservableObject
{
    private readonly TradeLog log;
    private readonly PriceBook book;
    private readonly GameSaleStore gameSales;
    private readonly GameHistoryStore gameHistory;
    private readonly Notifications notifications;
    private readonly Dictionary<string, RowDetails> details = [];

    public TrackingViewModel(TradeLog log, PriceStore prices, PriceBook book, GameSaleStore gameSales, GameHistoryStore gameHistory, Notifications notifications, TradeFormViewModel trade, ShatterFormViewModel shatter, RecorderViewModel recorder)
    {
        this.log = log;
        this.book = book;
        this.gameSales = gameSales;
        this.gameHistory = gameHistory;
        this.notifications = notifications;
        Trade = trade;
        Shatter = shatter;
        Recorder = recorder;
        log.Changed += Refresh;
        gameSales.Changed += ShowGameSales;
        gameHistory.Changed += ShowUnsold;
        prices.Changed += Refresh;
        prices.Changed += ShowUnsold;
        trade.PropertyChanged += (_, change) => { if (change.PropertyName == nameof(trade.Editing)) ShowEditing(); };
        shatter.PropertyChanged += (_, change) => { if (change.PropertyName == nameof(shatter.Editing)) ShowEditing(); };
        Refresh();
        ShowGameSales();
        ShowUnsold();
    }

    public TradeFormViewModel Trade { get; }
    public ShatterFormViewModel Shatter { get; }
    public RecorderViewModel Recorder { get; }
    public SortableRows<LedgerRow> Ledgers { get; } = new(LedgerValue);
    public SortableRows<HistoryRow> History { get; } = new(HistoryValue, "Date", isDescending: true);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTrade), nameof(IsShatter), nameof(IsSmithmagic), nameof(IsNoting), nameof(NewEntry), nameof(FormTitle), nameof(EmptyAction))]
    public partial EntryKind? Kind { get; set; }

    [ObservableProperty]
    public partial TrackingTab Tab { get; set; }

    [ObservableProperty]
    public partial LedgerTotals Totals { get; private set; } = LedgerTotals.Of([], _ => null);

    [ObservableProperty]
    public partial bool ShowsWaitingSales { get; set; }

    public ObservableCollection<WaitingSaleRow> WaitingSales { get; } = [];
    public bool HasWaitingSales => WaitingSales.Count > 0;
    public bool HasSeveralWaitingSales => WaitingSales.Count > 1;
    public string WaitingSalesTitle => $"{French.Number(WaitingSales.Count)} {French.Plural(WaitingSales.Count, "vente")} à vérifier : pas assez de crafts disponibles à la date de la vente";

    [ObservableProperty]
    public partial bool ShowsUnsold { get; set; }

    public ObservableCollection<UnsoldRow> Unsold { get; } = [];
    public bool HasUnsold => Unsold.Count > 0;
    public bool HasSeveralUnsold => Unsold.Count > 1;
    public string UnsoldTitle => $"{UnsoldCount(gameHistory.ToPutBack.Count)} à remettre en vente";

    [ObservableProperty]
    public partial bool HasEntries { get; private set; }

    public bool IsNoting => Kind is not null;

    public EntryKind? NewEntry
    {
        get => Trade.IsEditing || Shatter.IsEditing ? null : Kind;
        set
        {
            Kind = value;
            LeaveEditedEntry();
        }
    }

    public bool IsTrade => Kind is EntryKind.Craft or EntryKind.Sale;
    public bool IsShatter => Kind == EntryKind.Shatter;
    public bool IsSmithmagic => Kind == EntryKind.Smithmagic;

    public string FormTitle => Kind switch
    {
        EntryKind.Craft => Trade.IsEditing ? "Modifier le craft" : "Noter un craft",
        EntryKind.Sale => Trade.IsEditing ? "Modifier la vente" : "Noter une vente",
        EntryKind.Shatter => Shatter.IsEditing ? "Modifier le brisage" : "Noter un brisage",
        EntryKind.Smithmagic => "Suivi de forgemagie",
        _ => "",
    };

    public string SpentText => French.Money(Totals.Spent);
    public string SpentNote => Parts("Coût total des crafts.", leaveOutASinglePart: true,
        Totals.CraftCost > 0 ? $"Crafts {French.Money(Totals.CraftCost)}" : "",
        Totals.Smithmagic > 0 ? $"FM {French.Money(Totals.Smithmagic)}" : "",
        Totals.Bought > 0 ? $"Achats {French.Money(Totals.Bought)}" : "");
    public string IncomeText => French.AtLeast(French.Money(Totals.Income), IsIncomplete);
    public string IncomeNote => Parts("Ventes nettes de taxes et runes des brisages.", leaveOutASinglePart: false,
        Totals.NetRevenue != 0 || Totals.Fees > 0 ? $"Ventes {French.Money(Totals.NetRevenue)}{(Totals.Fees > 0 ? $" net de {French.Money(Totals.Fees)} de taxes" : "")}" : "",
        Totals.RuneValue > 0 || Totals.RuneMissing > 0 ? $"Runes {French.AtLeast(French.Money(Totals.RuneValue), IsIncomplete)}{(Totals.RuneMissing > 0 ? $" · {French.MissingPrices(Totals.RuneMissing)}" : "")}" : "");
    public double? Balance => HasEntries ? Totals.Balance : null;
    public bool IsIncomplete => Totals.RuneMissing > 0;
    public bool IsComplete => !IsIncomplete;
    public string? EmptyMessage => HasEntries ? null : "Aucun objet suivi : note un craft ou une vente pour commencer.";
    public string? EmptyAction => HasEntries || IsNoting ? null : "Noter un craft";
    public string StockValueText => Totals.Stock <= 0 ? "Aucun" : Totals.StockValue > 0 || Totals.Unpriced == 0 ? $"{(Totals.Unpriced > 0 ? "≥" : "≈")} {French.Money(Totals.StockValue)}" : "–";
    public string? StockNote => Totals.Stock > 0 ? $"{French.Number((long)Totals.Stock)} {French.Plural((long)Totals.Stock, "objet")} au prix HDV{(Totals.Unpriced > 0 ? $" · {French.MissingPrices(Totals.Unpriced)}" : "")}" : null;

    public void Delete(HistoryRow row)
    {
        if (row.Kind == EntryKind.Shatter)
        {
            log.DeleteShatter(row.Id);
            Shatter.Forget(row.Id);
            return;
        }
        log.DeleteTrade(row.Id);
        Trade.Forget(row.Id);
    }

    public void NoteShatter(GameItem item, long quantity, double? unitCost, double? coefficient, IEnumerable<(Rune Rune, long Quantity)> runes)
    {
        Kind = EntryKind.Shatter;
        Shatter.Start(item, quantity, unitCost, coefficient, runes);
    }

    public void NoteSale(GameItem item, long quantity, long? amount = null)
    {
        Kind = EntryKind.Sale;
        Trade.Start(TradeKind.Sale, item, quantity, amount);
    }

    partial void OnKindChanged(EntryKind? oldValue, EntryKind? newValue)
    {
        LeaveEditedEntry();
        if (newValue is EntryKind.Craft or EntryKind.Sale) Trade.Use(newValue == EntryKind.Sale ? TradeKind.Sale : TradeKind.Craft);
    }

    [RelayCommand]
    private void Close()
    {
        LeaveEditedEntry();
        Kind = null;
    }

    private void LeaveEditedEntry()
    {
        if (Trade.IsEditing) Trade.ClearCommand.Execute(null);
        if (Shatter.IsEditing) Shatter.ClearCommand.Execute(null);
    }

    [RelayCommand]
    private void NoteFirstCraft()
    {
        Kind = EntryKind.Craft;
        Trade.AskForItem();
    }

    [RelayCommand]
    private void NoteCraft(LedgerRow row)
    {
        Kind = EntryKind.Craft;
        Trade.Start(TradeKind.Craft, row.Item, 1);
    }

    [RelayCommand]
    private void NoteSale(LedgerRow row) => NoteSale(row.Item, row.Stock > 0 ? (long)row.Stock : 1);

    [RelayCommand]
    private void NoteShatterOf(LedgerRow row) => NoteShatter(row.Item, row.Stock > 0 ? (long)row.Stock : 1, row.StockUnitCost, null, []);

    [RelayCommand]
    private void Edit(HistoryRow row)
    {
        Kind = row.Kind;
        if (log.Shatters.FirstOrDefault(shatter => row.Kind == EntryKind.Shatter && shatter.Id == row.Id) is { } shatter) Shatter.Edit(shatter);
        else if (log.Trades.FirstOrDefault(trade => trade.Id == row.Id) is not { } trade) return;
        else if (trade.Kind == TradeKind.Smithmagic) Recorder.Reopen(trade);
        else Trade.Edit(trade);
    }

    [RelayCommand]
    private void AddAnother(HistoryRow row)
    {
        if (row is { WasAlreadyNoted: true, InGame: { } sale }) Add(sale);
    }

    [RelayCommand]
    private void AddWaiting(WaitingSaleRow row) => Add(row.Sale);

    [RelayCommand]
    private void IgnoreWaiting(WaitingSaleRow row) => Ignore([row.Sale]);

    [RelayCommand]
    private void IgnoreAllWaiting() => Ignore([.. WaitingSales.Select(row => row.Sale)]);

    private void Add(GameSale sale)
    {
        var added = gameSales.AddAsAnotherSale(sale);
        notifications.Show($"Vente ajoutée · {sale.Item.Name} · {French.Money(sale.Row.Amount)}", () => gameSales.TakeBack([added], [sale]));
    }

    private void Ignore(IReadOnlyList<GameSale> sales)
    {
        gameSales.Ignore(sales);
        notifications.Show($"{French.Number(sales.Count)} {French.Plural(sales.Count, "vente")} {French.Plural(sales.Count, "ignorée")}", () => gameSales.Restore(sales));
    }

    private void ShowGameSales()
    {
        var waiting = gameSales.All.Where(sale => sale.State == GameSaleState.Waiting).OrderByDescending(sale => sale.Row.SoldAt, StringComparer.Ordinal).ToList();
        KeyedRows.Match(WaitingSales, waiting, row => (row.Sale.Row, row.Sale.Copy), sale => (sale.Row, sale.Copy), sale => new(sale), (_, _) => { });
        if (WaitingSales.Count == 0) ShowsWaitingSales = false;
        foreach (var name in new[] { nameof(HasWaitingSales), nameof(HasSeveralWaitingSales), nameof(WaitingSalesTitle) }) OnPropertyChanged(name);
        ShowHistory();
    }

    [RelayCommand]
    private void PutBackOnSale(UnsoldRow row) => Handle(row.Lots, UnsoldHandling.PutBackOnSale, $"{UnsoldCount(row.Lots.Count)} remis en vente · {row.Name}");

    [RelayCommand]
    private void IgnoreUnsold(UnsoldRow row) => Handle(row.Lots, UnsoldHandling.Ignored, $"{UnsoldCount(row.Lots.Count)} {French.Plural(row.Lots.Count, "ignoré")} · {row.Name}");

    [RelayCommand]
    private void IgnoreAllUnsold() => Handle(gameHistory.ToPutBack, UnsoldHandling.Ignored, $"{UnsoldCount(gameHistory.ToPutBack.Count)} {French.Plural(gameHistory.ToPutBack.Count, "ignoré")}");

    private void Handle(IReadOnlyList<HistoryRecord> lots, UnsoldHandling handling, string message)
    {
        gameHistory.Handle(lots, handling);
        notifications.Show(message, () => gameHistory.Handle(lots, null));
    }

    private void ShowUnsold()
    {
        var groups = gameHistory.ToPutBack
            .GroupBy(record => (record.Sale.ListedAt, record.Sale.ItemId, record.Sale.ItemName, record.Sale.Quantity, record.Sale.Price))
            .Select(group => new UnsoldRow([.. group], group.Key.ItemId is { } id ? book.Get(id) : null))
            .ToList();
        KeyedRows.Match(Unsold, groups, row => row.Key, row => row.Key, row => row, (_, _) => { });
        if (Unsold.Count == 0) ShowsUnsold = false;
        foreach (var name in new[] { nameof(HasUnsold), nameof(HasSeveralUnsold), nameof(UnsoldTitle) }) OnPropertyChanged(name);
    }

    private static string UnsoldCount(int count) => $"{French.Number(count)} {French.Plural(count, "invendu")}";

    [RelayCommand]
    private void ResumeSmithmagic(HistoryRow row)
    {
        if (log.Trades.FirstOrDefault(trade => trade.Id == row.Id) is not { } trade) return;
        Kind = EntryKind.Smithmagic;
        Recorder.Resume(trade);
    }

    private void Refresh()
    {
        var ledgers = ItemLedger.Summarize(log.Trades, log.Shatters);
        Totals = LedgerTotals.Of(ledgers, book.Get);
        HasEntries = log.Trades.Count + log.Shatters.Count > 0;
        Ledgers.Show([.. ledgers.Select(ledger => LedgerRow.Of(ledger, ledger.ItemId is { } id ? book.Get(id) : null, DetailsOf(ledger.Key)))]);
        ShowHistory();
        foreach (var name in new[] { nameof(SpentText), nameof(SpentNote), nameof(IncomeText), nameof(IncomeNote), nameof(Balance), nameof(IsIncomplete), nameof(IsComplete), nameof(StockValueText), nameof(StockNote), nameof(EmptyMessage), nameof(EmptyAction) }) OnPropertyChanged(name);
        Trade.Refresh();
        Shatter.Refresh();
        Recorder.Refresh();
    }

    private RowDetails DetailsOf(string key) => details.TryGetValue(key, out var known) ? known : details[key] = new();

    private void ShowEditing()
    {
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(NewEntry));
        ShowHistory();
    }

    private void ShowHistory()
    {
        var inGame = gameSales.All.Where(sale => sale.TradeId is not null).ToDictionary(sale => sale.TradeId!);
        History.Show([.. log.Trades.Select(trade => HistoryRow.Of(trade, trade.Id == Trade.Editing?.Id, inGame.GetValueOrDefault(trade.Id)))
            .Concat(log.Shatters.Select(shatter => HistoryRow.Of(shatter, shatter.Id == Shatter.Editing?.Id)))]);
    }

    private static string Parts(string none, bool leaveOutASinglePart, params string[] parts)
    {
        var known = parts.Where(part => part.Length > 0).ToList();
        return known.Count > (leaveOutASinglePart ? 1 : 0) ? string.Join(" · ", known) : none;
    }

    private static IComparable? LedgerValue(LedgerRow row, string column) => column switch
    {
        "Name" => row.Name,
        "Crafted" => row.Crafted,
        "Sold" => row.Sold,
        "Shattered" => row.Shattered,
        "Stock" => row.Stock,
        "Spent" => row.Spent,
        "Income" => row.HasIncome ? row.Income : null,
        "Margin" => row.Margin,
        _ => row.Balance,
    };

    private static IComparable? HistoryValue(HistoryRow row, string column) => column switch
    {
        "Date" => row.Date,
        "Kind" => row.KindLabel,
        "Name" => row.Name,
        "Quantity" => row.IsSmithmagic ? null : (double)row.Quantity,
        "Amount" => row.Net,
        _ => row.Unit,
    };
}
