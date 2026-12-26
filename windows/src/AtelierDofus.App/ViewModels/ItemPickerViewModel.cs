using System.Net.Http;
using AtelierDofus.Core.Items;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed partial class ItemPickerViewModel(Func<string, CancellationToken, Task<IReadOnlyList<GameItem>>> search, string label, string emptyLabel, Func<string, GameItem?>? recognize = null, IReadOnlyList<GameItem>? offered = null) : ObservableObject
{
    private const int MostSuggestions = 8;
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(250);

    private CancellationTokenSource? searching;
    private bool isFilling;

    public event Action<GameItem>? Picked;
    public event Action? Edited;
    public event Action? Left;

    public string Label { get; } = label;

    [ObservableProperty]
    public partial string Text { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Description), nameof(HasItem))]
    public partial GameItem? Item { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<GameItem> Suggestions { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Highlighted))]
    public partial int HighlightedIndex { get; private set; } = -1;

    [ObservableProperty]
    public partial string? Status { get; private set; }

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    public GameItem? Highlighted => HighlightedIndex >= 0 ? Suggestions[HighlightedIndex] : null;
    public bool HasItem => Item is not null;
    public string? Description => Item?.Level is { } level ? $"Niv. {level}" : null;

    public static ItemPickerViewModel ForRunes(IReadOnlyList<Rune> runes, Func<string, Rune?> find, string label) => new(
        (text, _) => Task.FromResult(SearchRunes(runes, text)), label, "Aucune rune trouvée.", text => find(text)?.ToItem());

    public static ItemPickerViewModel ForDenseRunes(string label)
    {
        IReadOnlyList<GameItem> offered = [.. GameData.DenseRunes.Select(rune => rune.ToItem() with { Level = null, TypeName = $"{rune.Effect!.Label} · {French.Decimal(rune.Density)} dens." })];
        return new((text, _) => Task.FromResult<IReadOnlyList<GameItem>>([.. offered.Where(rune => GameText.Normalize($"{rune.Name} {rune.TypeName}").Contains(GameText.Normalize(text.Trim()), StringComparison.Ordinal))]),
            label, "Aucune rune trouvée.", text => GameData.FindRune(text)?.ToItem(), offered);
    }

    public void Browse()
    {
        if (offered is null) return;
        Suggestions = offered;
        Status = null;
        IsOpen = true;
    }

    public void MoveHighlight(int step)
    {
        var next = HighlightedIndex + step;
        if (next >= 0 && next < Suggestions.Count) HighlightedIndex = next;
    }

    public void Leave()
    {
        Close();
        Left?.Invoke();
    }

    public void Fill(GameItem? item, string? text = null)
    {
        searching?.Cancel();
        isFilling = true;
        Text = text ?? item?.Name ?? "";
        isFilling = false;
        Item = item;
        IsOpen = false;
    }

    [RelayCommand]
    private void Pick(GameItem item)
    {
        Fill(item);
        Picked?.Invoke(item);
    }

    [RelayCommand]
    private void PickHighlightedOrFirst()
    {
        if (Highlighted is { } highlighted) Pick(highlighted);
        else if (Suggestions == offered) Close();
        else if (IsOpen && Suggestions.Count > 0) Pick(Suggestions[0]);
    }

    [RelayCommand]
    private void Close()
    {
        searching?.Cancel();
        IsOpen = false;
    }

    partial void OnSuggestionsChanged(IReadOnlyList<GameItem> value) => HighlightedIndex = -1;

    partial void OnIsOpenChanged(bool value) => HighlightedIndex = -1;

    partial void OnTextChanged(string value)
    {
        if (isFilling) return;
        Item = recognize?.Invoke(value);
        searching?.Cancel();
        Edited?.Invoke();
        if (string.IsNullOrWhiteSpace(value))
        {
            IsOpen = false;
            Browse();
            return;
        }
        Suggestions = [];
        Status = "Recherche…";
        IsOpen = true;
        searching = new();
        _ = SearchAsync(value, searching.Token);
    }

    private async Task SearchAsync(string text, CancellationToken cancellation)
    {
        try
        {
            if (recognize is null) await Task.Delay(TypingPause, cancellation);
            var found = await search(text, cancellation);
            cancellation.ThrowIfCancellationRequested();
            Suggestions = found;
            Status = found.Count == 0 ? emptyLabel : null;
        }
        catch (OperationCanceledException)
        {
        }
        catch (HttpRequestException)
        {
            Status = "Catalogue DofusDB indisponible.";
        }
    }

    private static IReadOnlyList<GameItem> SearchRunes(IReadOnlyList<Rune> runes, string text)
    {
        var wanted = GameText.Normalize(text.Trim());
        if (wanted.StartsWith("rune ", StringComparison.Ordinal)) wanted = wanted["rune ".Length..].TrimStart();
        return [.. runes
            .Select(rune => (Rune: rune, Name: GameText.Normalize(rune.ShortName), Effect: GameText.Normalize(rune.Effect?.Label)))
            .Where(rune => rune.Name.Contains(wanted, StringComparison.Ordinal) || rune.Effect.Contains(wanted, StringComparison.Ordinal))
            .OrderBy(rune => rune.Name == wanted ? 0 : rune.Name.StartsWith(wanted, StringComparison.Ordinal) ? 1 : rune.Name.Contains(wanted, StringComparison.Ordinal) ? 2 : 3)
            .ThenBy(rune => rune.Name, StringComparer.Ordinal)
            .Take(MostSuggestions)
            .Select(rune => rune.Rune.ToItem())];
    }
}
