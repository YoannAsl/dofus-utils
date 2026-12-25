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
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(250);

    private readonly PriceCapture capture;
    private readonly MarketItemMatcher matcher;
    private readonly Notifications notifications;
    private CancellationTokenSource? search;
    private bool? isReducedByHand;
    private bool isOffering;
    private bool isPriceTyped;

    public ReviewsViewModel(PriceCapture capture, MarketItemMatcher matcher, Notifications notifications)
    {
        this.capture = capture;
        this.matcher = matcher;
        this.notifications = notifications;
        capture.ReviewsChanged += ShowNext;
        capture.PricesChanged += () => OnPropertyChanged(nameof(SavedPriceText));
        ShowNext();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown), nameof(IsWaiting), nameof(Title), nameof(ReadName), nameof(Lots), nameof(Remaining), nameof(Seen), nameof(Explanation))]
    public partial CaptureReview? Review { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown), nameof(IsWaiting))]
    public partial bool CoversPage { get; set; }

    [ObservableProperty]
    public partial BitmapSource? Preview { get; private set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<GameItem> Suggestions { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveLabel), nameof(SavedPriceText))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial GameItem? SelectedItem { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveLabel))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string PriceText { get; set; } = "";

    [ObservableProperty]
    public partial string? SearchStatus { get; private set; }

    public bool IsShown => Review is not null && !IsReduced;
    public bool IsWaiting => Review is not null && IsReduced;
    public int Count => capture.Reviews.Count;
    public string? Title => Review?.Problem.Title();
    public string? Explanation => Review?.Explanation();
    public string? ReadName => Review is { } review ? review.Reading.ItemName ?? "Nom illisible sur la capture." : null;
    public string Lots => string.Join("   ", (Review?.Reading.Lots ?? []).Select(lot => $"×{French.Number(lot.Quantity)} {French.Number(lot.TotalPrice)} k"));
    public string Remaining => capture.Reviews.Count > 1 ? $"À vérifier ({capture.Reviews.Count})" : "À vérifier";
    public string? Seen => Review is { } review ? $"Vu le {review.SeenAt.ToLocalTime():d MMMM à HH:mm}{(review.Times > 1 ? $", {review.Times} fois" : "")}" : null;

    public string SaveLabel => IsConfirmingADoubt ? $"Confirmer {French.Price(OfferedPrice)} k" : "Enregistrer";
    public string? SavedPriceText => SelectedItem is { } item && capture.SavedPriceOf(item) is { } price ? $"Prix enregistré : {French.Price(price)} k/u" : null;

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

    partial void OnSearchTextChanged(string value)
    {
        search?.Cancel();
        if (value == Review?.Reading.ItemName) return;
        search = new();
        _ = SearchAsync(value, TypingPause, search.Token);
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
        if (next == Review)
        {
            OnPropertyChanged(nameof(Remaining));
            return;
        }
        if (next is null) ForgetAnOpeningByHand();
        search?.Cancel();
        Review = next;
        SearchStatus = null;
        Preview = next is not null && capture.LoadImage(next) is { } image ? ImageConversion.ToBitmap(image) : null;
        SearchText = next?.Reading.ItemName ?? "";
        Suggestions = [];
        SelectedItem = null;
        OfferPrice();
        if (next is null) return;
        search = new();
        _ = SuggestAsync(next, search.Token);
    }

    private void OfferPrice()
    {
        isOffering = true;
        PriceText = OfferedPrice?.ToString() ?? "";
        isOffering = isPriceTyped = false;
    }

    private async Task SuggestAsync(CaptureReview review, CancellationToken cancellation)
    {
        await SearchAsync(review.Reading.ItemName ?? "", TimeSpan.Zero, cancellation);
        try
        {
            var recognized = await matcher.RecognizeAsync(review.Reading.ItemName, review.Reading.Level, cancellation);
            if (recognized is not null && !cancellation.IsCancellationRequested) SelectedItem ??= Suggestions.FirstOrDefault(item => item.Id == recognized.Id);
        }
        catch (Exception error) when (error is OperationCanceledException or System.Net.Http.HttpRequestException)
        {
        }
    }

    private async Task SearchAsync(string text, TimeSpan delay, CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(delay, cancellation);
            SearchStatus = "Recherche…";
            var found = await matcher.FindClosestAsync(text, SuggestionCount, cancellation);
            cancellation.ThrowIfCancellationRequested();
            Suggestions = found;
            SearchStatus = found.Count == 0 ? "Aucun objet trouvé." : null;
        }
        catch (OperationCanceledException)
        {
        }
        catch (System.Net.Http.HttpRequestException)
        {
            SearchStatus = "Catalogue DofusDB indisponible.";
        }
    }
}
