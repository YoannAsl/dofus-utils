using System.Windows.Media.Imaging;
using AtelierDofus.App.Capture;
using AtelierDofus.App.Platform;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Prices;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed partial class ReviewsViewModel : ObservableObject
{
    private const int SuggestionCount = 8;

    private readonly PriceCapture capture;
    private readonly MarketItemMatcher matcher;
    private readonly Notifications notifications;
    private CancellationTokenSource? recognizing;
    private GameItem? replacedItem;
    private bool? isReducedByHand;
    private bool isOffering;
    private bool isPriceTyped;

    public ReviewsViewModel(PriceCapture capture, MarketItemMatcher matcher, Notifications notifications)
    {
        this.capture = capture;
        this.matcher = matcher;
        this.notifications = notifications;
        Picker = new((text, cancellation) => matcher.FindClosestAsync(text, SuggestionCount, cancellation), "Objet de la capture", "Aucun objet trouvé.");
        Picker.Picked += Use;
        capture.ReviewsChanged += ShowNext;
        capture.PricesChanged += () => OnPropertyChanged(nameof(SavedPriceText));
        ShowNext();
    }

    public ItemPickerViewModel Picker { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown), nameof(IsWaiting), nameof(Title), nameof(ReadName), nameof(Lots), nameof(Remaining), nameof(Seen), nameof(Explanation))]
    public partial CaptureReview? Review { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown), nameof(IsWaiting))]
    public partial bool CoversPage { get; set; }

    [ObservableProperty]
    public partial BitmapSource? Preview { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeItem), nameof(CanKeepItem), nameof(IsRecognizing), nameof(ReadName))]
    public partial bool IsChoosingItem { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveLabel), nameof(SavedPriceText), nameof(CanChangeItem), nameof(IsRecognizing), nameof(ReadName))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial GameItem? SelectedItem { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveLabel))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string PriceText { get; set; } = "";

    public bool IsShown
    {
        get => Review is not null && !IsReduced;
        set => ReduceByHand(!value);
    }

    public bool CanChangeItem => SelectedItem is not null && !IsChoosingItem;
    public bool CanKeepItem => IsChoosingItem && replacedItem is not null;
    public bool IsRecognizing => Review is not null && SelectedItem is null && !IsChoosingItem;
    public bool IsWaiting => Review is not null;
    public int Count => capture.Reviews.Count;
    public string? Title => Review?.Problem.Title();
    public string? Explanation => Review?.Explanation();
    public string? ReadName => Review is { } review ? review.Reading.ItemName is not { } name ? "Nom illisible sur la capture." : name == SelectedItem?.Name ? null : $"Nom lu : {name}" : null;
    public string Lots => string.Join("   ", (Review?.Reading.Lots ?? []).Select(lot => $"×{French.Number(lot.Quantity)} · {French.Number(lot.TotalPrice)} k"));
    public string Remaining => capture.Reviews.Count > 1 ? $"Captures à vérifier ({capture.Reviews.Count})" : "Capture à vérifier";
    public string WaitingText => $"Captures à vérifier : {capture.Reviews.Count}";
    public string? Seen => Review is { } review ? $"Vu le {review.SeenAt.ToLocalTime():d MMMM à HH:mm}{(review.Times > 1 ? $", {review.Times} fois" : "")}" : null;

    public string SaveLabel => IsConfirmingADoubt ? $"Confirmer {French.Price(OfferedPrice)} k" : "Enregistrer";
    public string SavedPriceText => SelectedItem is { } item && capture.SavedPriceOf(item) is { } price ? $"{French.Price(price)} k" : SelectedItem is null ? "–" : "Aucun";

    private long? OfferedPrice => Review is not { Reading: { HasUnreadPrices: false } reading } ? null : PriceRules.FromReading(reading, SelectedItem?.Id ?? 0);
    private bool IsConfirmingADoubt => Review?.Problem == CaptureProblem.PriceSuspicious && OfferedPrice is { } offered && PriceRules.Parse(PriceText) == offered;
    private bool IsReduced => isReducedByHand ?? CoversPage;
    private bool CanSave => SelectedItem is not null && PriceRules.Parse(PriceText) is not null;

    partial void OnCoversPageChanged(bool value) => ForgetAnOpeningByHand();

    partial void OnSelectedItemChanged(GameItem? value)
    {
        if (value is not null && !isPriceTyped && Review is { Reading.HasUnreadPrices: false }) OfferPrice();
    }

    partial void OnPriceTextChanged(string oldValue, string newValue)
    {
        var isOnlySpaced = PriceRules.Parse(newValue) is { } price && price == PriceRules.Parse(oldValue);
        if (!isOffering && !isOnlySpaced) isPriceTyped = newValue.Trim().Length > 0;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (Review is not { } review || SelectedItem is not { } item || PriceRules.Parse(PriceText) is not { } price) return;
        if (capture.Resolve(review, item, price) is not { } saved)
        {
            notifications.Show($"{item.Name} : un prix plus récent est déjà enregistré, il est conservé.");
            return;
        }
        notifications.Show(saved.Summary(), () => capture.Undo(saved));
    }

    [RelayCommand]
    private void ChangeItem()
    {
        replacedItem = SelectedItem;
        SelectedItem = null;
        OpenChoice(replacedItem?.Name);
    }

    [RelayCommand]
    private void KeepItem()
    {
        if (replacedItem is { } item) Use(item);
    }

    [RelayCommand]
    private void StepBack()
    {
        if (CanKeepItem) KeepItem();
        else Reduce();
    }

    [RelayCommand]
    private void Reduce() => ReduceByHand(true);

    [RelayCommand]
    private void Expand() => ReduceByHand(false);

    [RelayCommand]
    private void Dismiss()
    {
        if (Review is not { } review) return;
        var image = capture.LoadImage(review);
        capture.Dismiss(review);
        notifications.Show($"Capture ignorée{(review.Reading.ItemName is { } name ? $" · {name}" : "")}", () => capture.PutBack(review, image));
    }

    private void ReduceByHand(bool? isReduced)
    {
        isReducedByHand = isReduced;
        foreach (var name in new[] { nameof(IsShown), nameof(IsWaiting) }) OnPropertyChanged(name);
    }

    private void ForgetAnOpeningByHand()
    {
        if (isReducedByHand == false) ReduceByHand(null);
    }

    private void ShowNext()
    {
        var next = capture.Reviews.Count > 0 ? capture.Reviews[0] : null;
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(WaitingText));
        if (next == Review)
        {
            OnPropertyChanged(nameof(Remaining));
            return;
        }
        if (next is null) ForgetAnOpeningByHand();
        Review = next;
        Preview = next is not null && capture.LoadImage(next) is { } image ? ImageConversion.ToBitmap(image) : null;
        recognizing?.Cancel();
        replacedItem = null;
        IsChoosingItem = false;
        Picker.Fill(null);
        SelectedItem = null;
        OfferPrice();
        if (next is null) return;
        if (next.Problem is CaptureProblem.ItemUnknown or CaptureProblem.CatalogUnavailable) OpenChoice(next.Reading.ItemName);
        recognizing = new();
        _ = RecognizeAsync(next, recognizing.Token);
    }

    private void Use(GameItem item)
    {
        replacedItem = null;
        Picker.Fill(null);
        SelectedItem = item;
        IsChoosingItem = false;
    }

    private void OfferPrice()
    {
        isOffering = true;
        PriceText = OfferedPrice?.ToString() ?? "";
        isOffering = isPriceTyped = false;
    }

    private void OpenChoice(string? name)
    {
        IsChoosingItem = true;
        Picker.Fill(null);
        Picker.Text = name ?? "";
    }

    private async Task RecognizeAsync(CaptureReview review, CancellationToken cancellation)
    {
        var name = review.Reading.ItemName;
        try
        {
            if (await matcher.RecognizeAsync(name, review.Reading.Level, cancellation) is { } recognized)
            {
                var closest = await matcher.FindClosestAsync(name, SuggestionCount, cancellation);
                if (cancellation.IsCancellationRequested || SelectedItem is not null || (IsChoosingItem && Picker.Text != name)) return;
                SelectedItem = closest.FirstOrDefault(item => item.Id == recognized.Id) ?? recognized;
                IsChoosingItem = false;
            }
        }
        catch (Exception error) when (error is OperationCanceledException or System.Net.Http.HttpRequestException)
        {
        }
        if (!cancellation.IsCancellationRequested && SelectedItem is null && !IsChoosingItem) OpenChoice(name);
    }
}
