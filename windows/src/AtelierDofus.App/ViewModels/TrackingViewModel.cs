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

public sealed record LedgerRow(GameItem Item, bool IsKnown, double Crafted, double Sold, double Shattered, double Stock, double? StockValue, double? StockUnitCost, double Spent, double CraftCost, double Smithmagic, double Bought, double? UnitCost, double Income, double NetRevenue, double? UnitSale, double RuneValue, int RuneMissing, double? Margin, double UncostedSales, double Balance)
{
    public string Name => Item.Name;
    public string? LevelText => Item.Level is { } level ? $"Niv. {level}" : null;
    public string StockNote => StockValue is > 0 and var value ? $"≈ {French.Money(value)}" : "";
    public string SpentText => Spent > 0 ? French.Money(Spent) : "–";
    public string SpentNote => Lines(Crafted > 0 ? $"Craft {French.Money(CraftCost)}" : "", Smithmagic > 0 ? $"FM {French.Money(Smithmagic)}" : "", Bought > 0 ? $"Achat {French.Money(Bought)}" : "", UnitCost is { } unit && Crafted > 1 ? $"{French.Money(unit)} / u" : "");
    public bool HasIncome => Sold > 0 || Shattered > 0;
    public string IncomeText => HasIncome ? French.Money(Income) : "–";
    public string IncomeNote => Lines(Sold > 0 ? $"Ventes {French.Money(NetRevenue)}" : "", UnitSale is { } unit && Sold > 1 ? $"{French.Money(unit)} / u" : "", Shattered > 0 ? $"Runes {French.Money(RuneValue)}{(RuneMissing > 0 ? $" · {French.MissingPrices(RuneMissing)}" : "")}" : "");
    public string MarginNote => UncostedSales > 0 ? $"{French.Number((long)UncostedSales)} {French.Plural((long)UncostedSales, "vente")} sans craft noté" : "";

    public static LedgerRow Of(ItemLedger ledger, long? price) => new(
        Items.Of(ledger), ledger.ItemId is not null, ledger.Crafted, ledger.Sold, ledger.Shattered, ledger.Stock, price * ledger.Stock, ledger.StockUnitCost, ledger.Spent, ledger.CraftCost, ledger.Smithmagic, ledger.Bought,
        ledger.UnitCost, ledger.Income, ledger.NetRevenue, ledger.UnitSale, ledger.RuneValue, ledger.RuneMissing, ledger.Margin, ledger.UncostedSales, ledger.Balance);

    private static string Lines(params string[] lines) => string.Join(Environment.NewLine, lines.Where(line => line.Length > 0));
}

public sealed record HistoryRow(string Id, EntryKind Kind, string Date, GameItem Item, string Runes, long Quantity, double Net, long Fees, int RuneMissing, bool IsEditing)
{
    public string Name => Item.Name;
    public string DateText => SiteDate.Parse(Date) is { } date ? date.ToLocalTime().ToString("dd/MM/yy", French.Culture) : Date;
    public string KindLabel => Kind switch { EntryKind.Craft => "Craft", EntryKind.Smithmagic => "FM", EntryKind.Shatter => "Brisage", _ => "Vente" };
    public bool IsSmithmagic => Kind == EntryKind.Smithmagic;
    public string QuantityText => IsSmithmagic ? "–" : French.Number(Quantity);
    public string AmountNote => Fees > 0 ? $"dont {French.Money(Fees)} de taxe" : RuneMissing > 0 ? French.MissingPrices(RuneMissing) : "";
    public double? Unit => IsSmithmagic ? null : Math.Abs(Net) / Quantity;
    public string UnitText => Unit is { } unit ? French.Money(unit) : "–";

    public static HistoryRow Of(Trade trade, bool isEditing) => new(
        trade.Id,
        trade.Kind switch { TradeKind.Craft => EntryKind.Craft, TradeKind.Smithmagic => EntryKind.Smithmagic, _ => EntryKind.Sale },
        trade.Date, Items.Of(trade), Describe(trade.Runes.Select(rune => (rune.RuneId, rune.Count))), trade.Quantity,
        trade.Kind == TradeKind.Sale ? trade.Amount - trade.Fees : -trade.Amount, trade.Fees, 0, isEditing);

    public static HistoryRow Of(Shatter shatter, bool isEditing)
    {
        var outcome = ShatterOutcome.Of(shatter);
        return new(shatter.Id, EntryKind.Shatter, shatter.Date, Items.Of(shatter), Describe(shatter.Runes.Select(rune => (rune.RuneId, rune.Quantity))), shatter.Quantity, outcome.Value, 0, outcome.Missing, isEditing);
    }

    private static string Describe(IEnumerable<(long RuneId, long Count)> runes) =>
        string.Join(" · ", runes.Select(rune => $"{French.Number(rune.Count)} × {GameData.SmithmagicRune(rune.RuneId)?.ShortName ?? $"n°{rune.RuneId}"}"));
}

public sealed partial class TrackingViewModel : ObservableObject
{
    private readonly TradeLog log;
    private readonly PriceBook book;

    public TrackingViewModel(TradeLog log, PriceStore prices, PriceBook book, TradeFormViewModel trade, ShatterFormViewModel shatter, RecorderViewModel recorder)
    {
        this.log = log;
        this.book = book;
        Trade = trade;
        Shatter = shatter;
        Recorder = recorder;
        log.Changed += Refresh;
        prices.Changed += Refresh;
        trade.PropertyChanged += (_, change) => { if (change.PropertyName == nameof(trade.Editing)) ShowHistory(); };
        shatter.PropertyChanged += (_, change) => { if (change.PropertyName == nameof(shatter.Editing)) ShowHistory(); };
        Refresh();
    }

    public TradeFormViewModel Trade { get; }
    public ShatterFormViewModel Shatter { get; }
    public RecorderViewModel Recorder { get; }
    public SortableRows<LedgerRow> Ledgers { get; } = new(LedgerValue);
    public SortableRows<HistoryRow> History { get; } = new(HistoryValue, "Date", isDescending: true);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTrade), nameof(IsShatter), nameof(IsSmithmagic))]
    public partial EntryKind Kind { get; set; }

    [ObservableProperty]
    public partial LedgerTotals Totals { get; private set; } = LedgerTotals.Of([], _ => null);

    [ObservableProperty]
    public partial bool HasEntries { get; private set; }

    public bool IsTrade => Kind is EntryKind.Craft or EntryKind.Sale;
    public bool IsShatter => Kind == EntryKind.Shatter;
    public bool IsSmithmagic => Kind == EntryKind.Smithmagic;

    public string SpentText => French.Money(Totals.Spent);
    public string SpentNote => Parts("Coût total des crafts.", leaveOutASinglePart: true,
        Totals.CraftCost > 0 ? $"Crafts {French.Money(Totals.CraftCost)}" : "",
        Totals.Smithmagic > 0 ? $"FM {French.Money(Totals.Smithmagic)}" : "",
        Totals.Bought > 0 ? $"Achats {French.Money(Totals.Bought)}" : "");
    public string IncomeText => French.Money(Totals.Income);
    public string IncomeNote => Parts("Ventes nettes de taxes et runes des brisages.", leaveOutASinglePart: false,
        Totals.NetRevenue != 0 || Totals.Fees > 0 ? $"Ventes {French.Money(Totals.NetRevenue)}{(Totals.Fees > 0 ? $" net de {French.Money(Totals.Fees)} de taxes" : "")}" : "",
        Totals.RuneValue > 0 || Totals.RuneMissing > 0 ? $"Runes {French.Money(Totals.RuneValue)}{(Totals.RuneMissing > 0 ? $" · {French.MissingPrices(Totals.RuneMissing)}" : "")}" : "");
    public double? Balance => HasEntries ? Totals.Balance : null;
    public string BalanceNote => "Encaissé moins dépensé.";
    public string? EmptyMessage => HasEntries ? null : "Aucun objet suivi.";
    public string StockText => $"{French.Number((long)Totals.Stock)} {French.Plural((long)Totals.Stock, "objet")}";
    public string? StockNote => Totals.Stock > 0 ? $"≈ {French.Money(Totals.StockValue)} au prix HDV{(Totals.Unpriced > 0 ? $" · {French.MissingPrices(Totals.Unpriced)}" : "")}" : null;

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

    partial void OnKindChanged(EntryKind oldValue, EntryKind newValue)
    {
        if (newValue is EntryKind.Craft or EntryKind.Sale) Trade.Use(newValue == EntryKind.Sale ? TradeKind.Sale : TradeKind.Craft);
    }

    [RelayCommand]
    private void NoteCraft(LedgerRow row)
    {
        Kind = EntryKind.Craft;
        Trade.Start(TradeKind.Craft, row.Item, 1);
    }

    [RelayCommand]
    private void NoteSale(LedgerRow row)
    {
        Kind = EntryKind.Sale;
        Trade.Start(TradeKind.Sale, row.Item, row.Stock > 0 ? (long)row.Stock : 1);
    }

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
        Ledgers.Show([.. ledgers.Select(ledger => LedgerRow.Of(ledger, ledger.ItemId is { } id ? book.Get(id) : null))]);
        ShowHistory();
        foreach (var name in new[] { nameof(SpentText), nameof(SpentNote), nameof(IncomeText), nameof(IncomeNote), nameof(Balance), nameof(StockText), nameof(StockNote), nameof(EmptyMessage) }) OnPropertyChanged(name);
        Trade.Refresh();
        Shatter.Refresh();
        Recorder.Refresh();
    }

    private void ShowHistory() => History.Show([.. log.Trades.Select(trade => HistoryRow.Of(trade, trade.Id == Trade.Editing?.Id))
        .Concat(log.Shatters.Select(shatter => HistoryRow.Of(shatter, shatter.Id == Shatter.Editing?.Id)))]);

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
