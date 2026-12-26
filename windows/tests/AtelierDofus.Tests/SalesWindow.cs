using AtelierDofus.Core.Ocr;

namespace AtelierDofus.Tests;

internal sealed record WrittenSale(string When, string Name, string Price, string Quantity = "1", SaleState? State = SaleState.Sold);

internal sealed record SalesWindow(params WrittenSale[] Sales)
{
    public const double RowHeight = 36.6;

    public string Sold { get; init; } = $"{Sales.Count(sale => sale.State != SaleState.Unsold)}";
    public string Unsold { get; init; } = Sales.Count(sale => sale.State == SaleState.Unsold) is > 0 and var unsold ? $"{unsold}" : "O";
    public string Filter { get; init; } = "Vendus et invendus";
    public string? Total { get; init; }
    public double ScrolledBy { get; init; }

    public PlacedText At(int x, int y) => new(Document, x, y)
    {
        Badges = [.. Visible.Where(shown => shown.Sale.State != SaleState.Sold).Select(shown => (new OcrBox(667, shown.Y - 4, 61, 17), shown.Sale.State == SaleState.Unsold))],
    };

    private IEnumerable<(int Index, WrittenSale Sale, double Y)> Visible => Sales.Index().Select(row => (row.Index, row.Item, 125 + row.Index * RowHeight - ScrolledBy)).Where(row => row.Item3 is >= 108 and <= 535);

    public OcrDocument Document
    {
        get
        {
            var lines = new List<OcrLine>
            {
                Text("Historique des ventes", 348, 8, 16),
                Text("Rechercher", 39, 47),
                Text(Filter, 245, 47),
                Text("Toutes les catégories", 394, 47),
                Text("Date", 29, 93),
                Text("Nom", 194, 93),
                Text("Catégorie", 449, 93),
                Text("Quantité", 588, 93),
                EndingAt("Prix", 831, 93),
                Text("Ventes / invendus hors ligne", 32, 582),
                EndingAt($"Vendus : {Sold} • Invendus : {Unsold}", 867, 559),
                EndingAt($"Total : {Total ?? Sales.Where(sale => sale.State != SaleState.Unsold).Sum(sale => long.TryParse(sale.Price.Replace(" ", ""), out var price) ? price : 0).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")).Replace('\u202f', ' ')} K", 867, 580),
            };
            foreach (var (index, sale, y) in Visible)
            {
                if (sale.When.Length > 0) lines.Add(Text(sale.When, 29, y));
                if (sale.Name.Length > 0) lines.Add(Text(sale.Name, 221, y));
                lines.Add(Text("Équipement", 456, y));
                if (sale.Quantity.Length > 0) lines.Add(EndingAt(sale.Quantity, 641, y));
                if (sale.Price.Length > 0) lines.Add(EndingAt(sale.Price, 835, y));
                if (index % 2 == 0) lines.Add(Text("K", 839, y));
            }
            return new(lines);
        }
    }

    private static double WidthOf(string word) => word.Length * 6;

    private static OcrLine EndingAt(string text, double right, double y)
    {
        var words = text.Split(' ');
        return Text(text, right - words.Sum(WidthOf) - (words.Length - 1) * 4, y);
    }

    private static OcrLine Text(string text, double x, double y, double height = 9)
    {
        var words = new List<OcrWord>();
        foreach (var word in text.Split(' '))
        {
            words.Add(new(word, new(x, y, WidthOf(word), height)));
            x += WidthOf(word) + 4;
        }
        return new(text, words);
    }
}
