namespace AtelierDofus.Core.Ocr;

public enum DateOrder
{
    MonthFirst,
    DayFirst,
}

public readonly record struct WrittenDate(int First, int Second, int Year, int Hour, int Minute)
{
    private static readonly TimeSpan ClockDrift = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan OldestSale = TimeSpan.FromDays(366);
    private static readonly TimeSpan Recent = TimeSpan.FromDays(2);

    public DateTime? In(DateOrder order, DateTime now)
    {
        var (month, day) = order == DateOrder.MonthFirst ? (First, Second) : (Second, First);
        if (Year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(Year, month) || Hour > 23 || Minute > 59) return null;
        var date = new DateTime(Year, month, day, Hour, Minute, 0, DateTimeKind.Unspecified);
        return date > now + ClockDrift || date < now - OldestSale ? null : date;
    }

    public static (DateOrder? Order, bool IsProven) OrderOf(IEnumerable<WrittenDate> dates, DateTime now, DateOrder? remembered)
    {
        var read = dates.Where(date => date.In(DateOrder.MonthFirst, now) is not null || date.In(DateOrder.DayFirst, now) is not null).ToList();
        if (read.Count == 0) return (null, false);
        var possible = Enum.GetValues<DateOrder>().Where(order => read.TrueForAll(date => date.In(order, now) is not null)).ToList();
        if (possible.Count < 2) return (possible.Count == 1 ? possible[0] : null, possible.Count == 1);
        if (remembered is not null) return (remembered, false);
        if (read.TrueForAll(date => date.First == date.Second)) return (possible[0], false);
        var recent = possible.Where(order => read.Exists(date => now - date.In(order, now) < Recent)).ToList();
        return (recent.Count == 1 ? recent[0] : null, false);
    }
}
