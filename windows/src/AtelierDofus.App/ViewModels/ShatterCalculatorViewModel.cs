using System.Collections.ObjectModel;
using System.Globalization;
using System.Net.Http;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Smithmagic;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed record ShatterNote(GameItem Item, long? UnitCost, double? Coefficient, IReadOnlyList<(Rune Rune, long Quantity)> Runes);

public sealed record FocusChoice(ShatterLineViewModel? Line, string Label);

public sealed partial class ShatterCalculatorViewModel : ObservableObject
{
    private const double UsualCoefficient = 100;
    private const int RankedOptions = 3;
    private const int UpscaleBelowWidth = 2400;
    private static readonly int[] CaptureUpscales = [3, 2];

    private readonly TradeLog log;
    private readonly PriceBook book;
    private readonly CraftCosts costs;
    private readonly DofusDbClient dofusDb;
    private readonly ItemSuggestions items;
    private readonly IScreenTextReader reader;
    private readonly Action<ShatterNote> note;
    private FocusChoice? chosenFocus;
    private (ItemCapture Capture, int? ItemId)? pending;
    private IReadOnlyList<RecipeIngredient>? recipe;
    private int latestLoad;
    private (GameItem Item, ItemCapture? Capture)? failed;
    private ItemVerdict verdict = new(null, null, null, false);
    private bool isCoefficientEdited;
    private bool isRefreshing;
    private Action? goBack;

    public ShatterCalculatorViewModel(TradeLog log, PriceStore prices, PriceBook book, CraftCosts costs, DofusDbClient dofusDb, ItemSuggestions items, IScreenTextReader reader, Action<ShatterNote> note)
    {
        this.log = log;
        this.book = book;
        this.costs = costs;
        this.dofusDb = dofusDb;
        this.items = items;
        this.reader = reader;
        this.note = note;
        Picker = new(items.EquipmentAsync, "Objet à briser", "Aucun équipement trouvé.");
        Picker.Picked += _ => ForgetWayBack();
        Picker.Picked += item => _ = SelectAsync(item, pending is { } waiting && (waiting.ItemId ?? item.Id) == item.Id ? waiting.Capture : null);
        prices.Changed += Refresh;
        log.Changed += ShowSavedCoefficient;
    }

    public event Action? SearchRequested;
    public event Action? MissingPriceRequested;

    public ItemPickerViewModel Picker { get; }
    public ObservableCollection<ShatterLineViewModel> Lines { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyMessage), nameof(EmptyAction))]
    public partial string? Status { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItem), nameof(ItemText), nameof(Price), nameof(EmptyMessage), nameof(EmptyAction))]
    [NotifyCanExecuteChangedFor(nameof(NoteCommand))]
    public partial GameItem? Item { get; private set; }

    [ObservableProperty]
    public partial string CoefficientText { get; set; } = "100";

    [ObservableProperty]
    public partial IReadOnlyList<FocusChoice> FocusChoices { get; private set; } = [];

    [ObservableProperty]
    public partial FocusChoice? Focus { get; set; }

    [ObservableProperty]
    public partial ShatterForecast? Forecast { get; private set; }

    [ObservableProperty]
    public partial string? BackText { get; private set; }

    public bool AwaitsMissingPrice { get; private set; }

    public string? EmptyMessage => HasItem || Status is not null ? null
        : failed is var (item, _) ? $"DofusDB ne répond pas : réessaie dans un instant pour voir {item.Name}."
        : "Cherche un équipement pour savoir combien ses runes rapportent.";
    public string? EmptyAction => EmptyMessage is not null && failed is not null ? "Réessayer" : null;

    public bool HasItem => Item is not null;
    public string? ItemText => Item is { } item ? $"Niv. {(item.Level is { } level ? $"{level}" : "–")} · n°{item.Id}" : null;

    public long? Price
    {
        get => Item is { } item ? book.Get(item) : null;
        set
        {
            if (Item is { } item) book.Set(item, value);
        }
    }

    public bool IsIncomplete => Forecast is { Missing: > 0 };
    public string BestText => verdict.Shatter is { } shatter ? EstimateText.Money(shatter) : "–";
    public string BestNote => Forecast switch
    {
        null => CoefficientProblem ?? "Renseigne le coefficient.",
        { BestKnown: { } best } => $"{French.AtLeast(French.Money(best.Value), IsIncomplete)} de runes, moins 2 % de taxe. {(best.FocusedLine is { } index ? $"Focus {ActiveLines[index].Label}" : "Sans focus")}",
        _ => "Renseigne le prix des runes.",
    };
    public IReadOnlyList<ShatterConclusion> Conclusions
    {
        get
        {
            if (!HasItem) return [];
            if (Forecast is null) return [ShatterConclusion.Missing(CoefficientProblem ?? "Renseigne le coefficient pour connaître le gain.")];
            if (verdict.Shatter is null) return [ShatterConclusion.Missing("Renseigne le prix des runes pour connaître le gain.")];
            var known = new List<ShatterConclusion>();
            if (Price is { } price && verdict.ShatterGainOver(price) is { } purchase) known.Add(ShatterConclusion.OfPurchase(purchase, IsCoefficientKnown));
            if (verdict.GainOf(ItemUse.Shatter) is { } craft) known.Add(ShatterConclusion.OfCraft(craft, IsCoefficientKnown));
            return known.Count > 0 ? known : [ShatterConclusion.Missing(verdict.Craft is null ? "Renseigne le prix de l’objet pour connaître le gain." : "Renseigne le prix de l’objet ou les prix manquants pour connaître le gain.")];
        }
    }
    public string? CoefficientProblem => HasItem && Coefficient is null && CoefficientText.Trim().Length > 0 ? "Le coefficient doit être un nombre supérieur à 0." : null;
    public bool IsCoefficientKnown => isCoefficientEdited || Item is { } item && log.CoefficientOf(item.Id) is not null;
    public double? Profit => Cost is { } cost ? verdict.ShatterGainOver(cost)?.Value : null;
    public string? ProfitNote => !HasItem || Price is not null ? null : CraftCost is { } cost ? $"Face au coût de craft : {French.Money(cost)}. Aucun prix HDV enregistré." : "Renseigne le prix de l’objet.";
    public string BreakEvenText => BreakEven is { } coefficient ? $"{(IsIncomplete ? "≤ " : "")}{French.Number((long)coefficient)} %" : "–";
    public string? BreakEvenNote => BreakEven is not { } coefficient ? null
        : !IsCoefficientKnown ? "À comparer au coefficient affiché en jeu."
        : Coefficient >= coefficient ? "Le coefficient actuel est rentable."
        : IsIncomplete ? "À confirmer avec les prix manquants."
        : "Le coefficient actuel n’est pas rentable.";
    public ShatterLineViewModel? FirstUnpriced => Lines.FirstOrDefault(IsUnpriced);
    public string? MissingText => French.MissingPrices([.. Lines.Where(IsUnpriced).Select(line => line.Rune!.ShortName)]);
    public string TotalText => Forecast switch
    {
        null => "Coefficient requis",
        { TotalWithoutFocus: { } total } => French.Money(total),
        { KnownWithoutFocus: { } known } => $"{French.AtLeast(French.Money(known), true)} · {French.MissingPrices(Forecast.Missing)}",
        _ => $"Prix requis · {French.MissingPrices(Forecast.Missing)}",
    };
    public int? TotalRank => RankOf(null);

    private long? CraftCost => recipe is null ? null : costs.KnownCostOf(recipe);
    private long? Cost => Price ?? CraftCost;
    private double? Coefficient => FormNumbers.Coefficient(CoefficientText);
    private double? BreakEven => Cost is { } cost && Coefficient is { } coefficient ? verdict.BreakEvenCoefficient(cost, coefficient) : null;
    private List<ShatterLineViewModel> ActiveLines => [.. Lines.Where(line => line.HasRune)];

    public void Open(GameItem item, bool goesToMissingPrice = false)
    {
        ForgetWayBack();
        AwaitsMissingPrice = goesToMissingPrice;
        Picker.Fill(item);
        _ = SelectAsync(item, capture: null);
    }

    public void OfferWayBack(string place, Action goBack) => (this.goBack, BackText) = (goBack, $"Retour à « {place} »");

    public ShatterLineViewModel? TakeMissingPrice()
    {
        if (!AwaitsMissingPrice || !HasItem) return null;
        AwaitsMissingPrice = false;
        return FirstUnpriced;
    }

    public async Task ReadImageAsync(PixelImage image)
    {
        var load = ++latestLoad;
        ForgetWayBack();
        pending = null;
        Status = "Lecture de la capture…";
        try
        {
            var texts = new List<string>();
            foreach (var upscale in image.Width >= UpscaleBelowWidth ? [1] : CaptureUpscales) texts.AddRange((await reader.ReadAsync(image, image.Bounds, upscale)).Lines.Select(line => line.Text));
            var capture = ItemCapture.Read(texts);
            if (load != latestLoad) return;
            if (capture.Effects.Count == 0)
            {
                Status = "Aucune caractéristique lue sur cette capture. Capture l’infobulle de l’objet en entier.";
                return;
            }
            var found = await FindAsync(capture);
            if (load != latestLoad) return;
            if (found is null && Item is { } current && capture.Name.Length == 0) found = current;
            if (found is not null)
            {
                Picker.Fill(found);
                await SelectAsync(found, capture);
                return;
            }
            pending = (capture, null);
            Status = $"{(capture.Name.Length > 0 ? $"« {capture.Name} » non reconnu." : "Nom de l’objet illisible.")} Choisis l’objet : les jets lus y seront appliqués.";
            Picker.Fill(null);
            SearchRequested?.Invoke();
            Picker.Text = capture.Name;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (load == latestLoad) Status = $"Capture illisible : {error.Message}";
        }
    }

    [RelayCommand]
    private void GoBack()
    {
        var back = goBack;
        ForgetWayBack();
        back?.Invoke();
    }

    private void ForgetWayBack() => (goBack, BackText) = (null, null);

    [RelayCommand]
    private Task RetryAsync() => failed is var (item, capture) ? SelectAsync(item, capture) : Task.CompletedTask;

    [RelayCommand]
    private void UseJets(ShatterJet jet)
    {
        foreach (var line in Lines.ToList()) line.Use(jet);
    }

    [RelayCommand]
    private void AddExo()
    {
        Lines.Add(NewLine(ShatterLine.Exo(), isUnread: false));
        Refresh();
    }

    [RelayCommand]
    private void RemoveExo(ShatterLineViewModel line)
    {
        Lines.Remove(line);
        Refresh();
    }

    [RelayCommand]
    private void RememberCoefficient()
    {
        if (Item is not { } item || Coefficient is not { } coefficient || !isCoefficientEdited) return;
        isCoefficientEdited = false;
        log.SaveCoefficient(item.Id, coefficient);
    }

    [RelayCommand(CanExecute = nameof(HasItem))]
    private void Note()
    {
        var runes = new OrderedDictionary<Rune, long>();
        foreach (var line in Lines.Where(line => line.Row is not null && (Focus?.Line is null || Focus.Line == line)))
        {
            var quantity = (long)Rounding.Whole((Focus?.Line is null ? line.Row!.Value.WithoutFocus.Runes : line.Row!.Value.WithFocus.Runes) ?? 0);
            if (quantity > 0) runes[line.Rune!] = runes.GetValueOrDefault(line.Rune!) + quantity;
        }
        note(new(Item!, Cost, Coefficient, [.. runes.Select(entry => (entry.Key, entry.Value))]));
    }

    partial void OnCoefficientTextChanged(string value)
    {
        isCoefficientEdited = true;
        Refresh();
    }

    partial void OnFocusChanged(FocusChoice? value)
    {
        if (!isRefreshing && value is not null) chosenFocus = value;
    }

    private async Task SelectAsync(GameItem item, ItemCapture? capture)
    {
        var load = ++latestLoad;
        pending = null;
        failed = null;
        Item = null;
        recipe = null;
        Status = "Chargement des caractéristiques…";
        try
        {
            var loaded = await dofusDb.GetWithEffectsAsync(item.Id);
            if (load != latestLoad) return;
            var built = ShatterLine.Of(loaded);
            var read = capture is null ? new(built, new HashSet<int>()) : ShatterLine.Apply(built, capture.Effects);
            Show(loaded.Item with { HasRecipe = item.HasRecipe }, read);
            Status = built.Count == 0 ? "Cet objet n’a aucune caractéristique qui donne des runes." : capture is null ? null : Summary(read);
            if (AwaitsMissingPrice) MissingPriceRequested?.Invoke();
            if (!item.HasRecipe) return;
            var found = await costs.RecipeOfAsync(item);
            if (load != latestLoad) return;
            recipe = found;
            Refresh();
        }
        catch (HttpRequestException)
        {
            if (load != latestLoad) return;
            if (capture is not null) pending = (capture, item.Id);
            failed = (item, capture);
            Status = null;
        }
    }

    private void Show(GameItem item, ReadJets read)
    {
        chosenFocus = null;
        Lines.Clear();
        foreach (var (index, line) in read.Lines.Index()) Lines.Add(NewLine(line, read.Unread.Contains(index)));
        Item = item;
        CoefficientText = FormNumbers.CoefficientText(log.CoefficientOf(item.Id) ?? UsualCoefficient);
        isCoefficientEdited = false;
        Refresh();
    }

    private void ShowSavedCoefficient()
    {
        if (isCoefficientEdited || Item is not { } item || log.CoefficientOf(item.Id) is not { } saved || saved == Coefficient) return;
        CoefficientText = FormNumbers.CoefficientText(saved);
        isCoefficientEdited = false;
    }

    private ShatterLineViewModel NewLine(ShatterLine line, bool isUnread) => new(line, isUnread, book, Refresh);

    private void Refresh()
    {
        if (isRefreshing) return;
        isRefreshing = true;
        var active = ActiveLines;
        Forecast = Item is { } item && Coefficient is { } coefficient ? ShatterForecast.Of(item, coefficient, active.Select(line => line.Line), book.Get) : null;
        verdict = ItemVerdict.Of(Price, Forecast, recipe is null ? null : costs.CostOf(recipe), HasItem);
        var used = active.Select(line => line.Rune!).ToHashSet();
        foreach (var line in Lines)
        {
            var index = active.IndexOf(line);
            line.Show(index < 0 ? null : Forecast?.Rows[index], index < 0 ? null : RankOf(index));
            if (line.IsExo) line.OfferExos(used);
        }
        ShowFocusChoices(active);
        foreach (var name in new[] { nameof(Price), nameof(IsIncomplete), nameof(MissingText), nameof(BestText), nameof(BestNote), nameof(Conclusions), nameof(CoefficientProblem), nameof(IsCoefficientKnown), nameof(Profit), nameof(ProfitNote), nameof(BreakEvenText), nameof(BreakEvenNote), nameof(TotalText), nameof(TotalRank) }) OnPropertyChanged(name);
        isRefreshing = false;
    }

    private void ShowFocusChoices(List<ShatterLineViewModel> active)
    {
        var without = new FocusChoice(null, Forecast?.KnownWithoutFocus is { } total ? $"Sans focus · {French.AtLeast(French.Money(total), IsIncomplete)}" : "Sans focus");
        var choices = new List<FocusChoice> { without };
        choices.AddRange(active.Where(line => line is { IsMalus: false, IsExo: false }).Select(line => new FocusChoice(line, $"Focus {line.Label}{(line.Row?.WithFocus.Kamas is { } kamas ? $" · {French.Money(kamas)}" : "")}")));
        FocusChoices = choices;
        var best = Forecast?.BestKnown?.FocusedLine is { } index ? active[index] : null;
        Focus = (chosenFocus is null ? null : choices.Find(choice => choice.Line == chosenFocus.Line)) ?? choices.Find(choice => choice.Line == best);
    }

    private static bool IsUnpriced(ShatterLineViewModel line) => line is { GivesRune: true, Price: null };

    private int? RankOf(int? focusedLine)
    {
        var rank = Forecast?.Options.Take(RankedOptions).Index().Where(option => option.Item.FocusedLine == focusedLine).Select(option => (int?)option.Index + 1).FirstOrDefault();
        return rank;
    }

    private async Task<GameItem?> FindAsync(ItemCapture capture)
    {
        if (capture.Name.Length == 0) return null;
        try
        {
            var found = await items.EquipmentAsync(capture.Name);
            var exact = found.Where(item => ForgeItem.IsExactName(item.Name, capture.Name)).ToList();
            var candidates = exact.Count > 0 ? exact : [.. found];
            var atLevel = candidates.Where(item => capture.Level is not null && item.Level == capture.Level).ToList();
            return atLevel.Count == 1 ? atLevel[0] : candidates.Count == 1 ? candidates[0] : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    private static string Summary(ReadJets read)
    {
        var unread = read.Lines.Index().Where(line => read.Unread.Contains(line.Index)).Select(line => line.Item.Label).ToList();
        var exos = read.Lines.Count(line => line.IsExo);
        var parts = new List<string> { "Jets lus sur la capture." };
        if (exos > 0) parts.Add($"{exos} {French.Plural(exos, "exo ajouté", "exos ajoutés")}.");
        if (unread.Count > 0) parts.Add($"{French.Plural(unread.Count, "Non lu")} : {string.Join(", ", unread)}. Vérifie {French.Plural(unread.Count, "ce jet", "ces jets")}.");
        return string.Join(' ', parts);
    }
}
