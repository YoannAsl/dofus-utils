using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtelierDofus.App.ViewModels;

public interface ISortableRows
{
    string? SortedBy { get; }
    bool IsDescending { get; }

    void SortBy(string column);
}

public sealed partial class SortableRows<T>(Func<T, string, IComparable?> valueOf, string? sortedBy = null, bool isDescending = false) : ObservableObject, ISortableRows
{
    private IReadOnlyList<T> rows = [];

    [ObservableProperty]
    public partial IReadOnlyList<T> Shown { get; private set; } = [];

    public string? SortedBy { get; private set; } = sortedBy;
    public bool IsDescending { get; private set; } = isDescending;

    public void Show(IReadOnlyList<T> latest)
    {
        rows = latest;
        Refresh();
    }

    public void SortBy(string column)
    {
        IsDescending = SortedBy == column && !IsDescending;
        SortedBy = column;
        Refresh();
    }

    private void Refresh()
    {
        var sorted = SortedBy is { } column ? TableOrder.Sort(rows, row => valueOf(row, column), IsDescending) : rows;
        if (!sorted.SequenceEqual(Shown)) Shown = sorted;
    }
}
