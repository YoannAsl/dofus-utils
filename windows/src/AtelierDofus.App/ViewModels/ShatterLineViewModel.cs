using System.Globalization;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.Trading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed partial class ShatterLineViewModel : ObservableObject
{
    private readonly PriceBook book;
    private readonly Action changed;
    private ShatterLine line;
    private bool isTyping;

    public ShatterLineViewModel(ShatterLine line, bool isUnread, PriceBook book, Action changed)
    {
        this.line = line;
        this.book = book;
        this.changed = changed;
        ShowJet(line.Jet);
        IsUnread = isUnread;
        ExoChoices = line.IsExo ? GameData.BaseRunes : [];
    }

    public ShatterLine Line
    {
        get => line;
        private set
        {
            line = value;
            foreach (var name in new[] { nameof(Rune), nameof(Label), nameof(JetLabel), nameof(HasRune), nameof(GivesRune), nameof(Price) }) OnPropertyChanged(name);
            changed();
        }
    }

    public string Label => line.Label;
    public string JetLabel => $"Jet {Label}";
    public bool IsExo => line.IsExo;
    public bool IsMalus => line.IsMalus;
    public bool HasRune => line.Rune is not null;
    public bool GivesRune => HasRune && !IsMalus;
    public string LowestText => (IsMalus ? line.To : line.From) is { } lowest ? French.Number(Signed(lowest)) : "";
    public string HighestText => (IsMalus ? line.From : line.To) is { } highest ? French.Number(Signed(highest)) : "";

    public Rune? Rune
    {
        get => line.Rune;
        set
        {
            if (value is null || value == line.Rune) return;
            IsUnread = false;
            Line = line with { Rune = value };
        }
    }

    public long? Price
    {
        get => GivesRune ? book.Get(line.Rune!.Id) : null;
        set
        {
            if (GivesRune) book.Set(line.Rune!.ToItem(), value);
        }
    }

    [ObservableProperty]
    public partial string JetText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsUnread { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<Rune> ExoChoices { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RunesText), nameof(KamasText), nameof(FocusedRunesText), nameof(FocusedKamasText), nameof(UnfocusedText))]
    public partial ShatterRow? Row { get; private set; }

    [ObservableProperty]
    public partial int? Rank { get; private set; }

    public string RunesText => Count(Row?.WithoutFocus.Runes);
    public string KamasText => Kamas(Row?.WithoutFocus.Kamas);
    public string FocusedRunesText => Count(Row?.WithFocus.Runes);
    public string? UnfocusedText => Row is null ? null : $"Sans focus : {RunesText} runes{(KamasText.Length > 0 ? $" · {KamasText}" : "")}";
    public string FocusedKamasText => Kamas(Row?.WithFocus.Kamas);

    public ShatterInput Input => new(Math.Max(0, line.Jet), line.Rune!.Effect!.Weight, line.Rune.Value, line.IsMalus, line.IsExo, Price);

    public void Show(ShatterRow? row, int? rank)
    {
        (Row, Rank) = (row, rank);
        OnPropertyChanged(nameof(Price));
    }

    public void OfferExos(IReadOnlySet<Rune> usedElsewhere)
    {
        var choices = GameData.BaseRunes.Where(rune => rune == line.Rune || !usedElsewhere.Contains(rune)).ToList();
        if (!choices.SequenceEqual(ExoChoices)) ExoChoices = choices;
    }

    public void Use(ShatterJet jet)
    {
        IsUnread = false;
        ShowJet(line.WithJet(jet).Jet);
    }

    [RelayCommand]
    private void Decrease() => Step(-1);

    [RelayCommand]
    private void Increase() => Step(1);

    [RelayCommand]
    private void FinishJet() => ShowJet(line.Clamp(JetText.Trim().Length == 0 ? line.Jet : Typed(JetText) ?? 0));

    partial void OnJetTextChanged(string value)
    {
        if (isTyping || Typed(value) is not { } jet) return;
        IsUnread = false;
        Line = line with { Jet = jet };
    }

    private void Step(int by)
    {
        IsUnread = false;
        ShowJet(line.Clamp(line.Jet + Signed(by)));
    }

    private void ShowJet(long jet)
    {
        isTyping = true;
        JetText = Signed(jet).ToString(CultureInfo.InvariantCulture);
        isTyping = false;
        if (jet != line.Jet) Line = line with { Jet = jet };
    }

    private long? Typed(string text)
    {
        if (!long.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var typed)) return null;
        var jet = Math.Clamp(typed, int.MinValue, int.MaxValue);
        return IsMalus ? Math.Abs(jet) : jet;
    }

    private long Signed(long value) => IsMalus ? -value : value;

    private static string Count(double? runes) => runes is { } count ? French.Decimal(count) : "";

    private static string Kamas(double? kamas) => kamas is { } value ? French.Money(value) : "";
}
