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
    private readonly PriceCapture capture;
    private readonly DofusDbClient catalog;
    private readonly Notifications notifications;
    private CancellationTokenSource? search;

    public ReviewsViewModel(PriceCapture capture, DofusDbClient catalog, Notifications notifications)
    {
        this.capture = capture;
        this.catalog = catalog;
        this.notifications = notifications;
        capture.ReviewsChanged += ShowNext;
        ShowNext();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReview), nameof(Title), nameof(ReadName), nameof(Lots), nameof(Remaining), nameof(Preview))]
    public partial CaptureReview? Review { get; private set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<GameItem> Suggestions { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial GameItem? SelectedItem { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string PriceText { get; set; } = "";

    [ObservableProperty]
    public partial string? SearchStatus { get; private set; }

    public bool HasReview => Review is not null;
    public string? Title => Review?.Problem.Title();
    public string? ReadName => Review is { } review ? review.Reading.ItemName ?? "Nom illisible sur la capture." : null;
    public string Lots => string.Join("   ", (Review?.Reading.Lots ?? []).Select(lot => $"×{French.Number(lot.Quantity)} {French.Number(lot.TotalPrice)} k"));
    public string Remaining => capture.Reviews.Count > 1 ? $"À vérifier ({capture.Reviews.Count})" : "À vérifier";
    public BitmapSource? Preview => Review is { } review ? ImageConversion.ToBitmap(review.Preview) : null;

    private bool CanSave => SelectedItem is not null && PriceRules.Parse(PriceText) is not null;

    partial void OnSelectedItemChanged(GameItem? value)
    {
        if (value is not null && Review is { } review) PriceText = PriceRules.FromReading(review.Reading, value.Id)?.ToString() ?? "";
    }

    partial void OnSearchTextChanged(string value)
    {
        search?.Cancel();
        if (value == Review?.Reading.ItemName) return;
        search = new();
        _ = SearchAsync(value, search.Token);
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (Review is not { } review || SelectedItem is not { } item || PriceRules.Parse(PriceText) is not { } price) return;
        var saved = capture.Resolve(review, item, price);
        notifications.Show(saved.Summary(), () => capture.Undo(saved));
    }

    [RelayCommand]
    private void Dismiss()
    {
        if (Review is { } review) capture.Dismiss(review);
    }

    private void ShowNext()
    {
        var next = capture.Reviews.Count > 0 ? capture.Reviews[0] : null;
        if (next == Review)
        {
            OnPropertyChanged(nameof(Remaining));
            return;
        }
        search?.Cancel();
        Review = next;
        SearchStatus = null;
        SearchText = next?.Reading.ItemName ?? "";
        Suggestions = next?.Candidates.Take(8).ToList() ?? [];
        SelectedItem = Suggestions is [var only] ? only : null;
        if (SelectedItem is null) PriceText = next is null ? "" : PriceRules.FromReading(next.Reading, 0)?.ToString() ?? "";
    }

    private async Task SearchAsync(string text, CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(250, cancellation);
            SearchStatus = "Recherche…";
            var found = await catalog.SearchByNameAsync(text, cancellation);
            Suggestions = found;
            SelectedItem = found is [var only] ? only : null;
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
