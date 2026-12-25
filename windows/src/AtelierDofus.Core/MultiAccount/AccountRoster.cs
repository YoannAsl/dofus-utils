using AtelierDofus.Core.Storage;

namespace AtelierDofus.Core.MultiAccount;

public sealed class AccountRoster(SettingsStore settings)
{
    private const string OrderSetting = "ordre-des-personnages";

    private readonly List<string> order = [.. (settings.Read(OrderSetting) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    public IReadOnlyList<Account> Accounts { get; private set; } = [];

    public void Update(IReadOnlyList<GameWindow> windows)
    {
        var seen = Accounts.Select(account => account.Window).ToList();
        var open = windows.Select(window => new Account(window.Handle, Account.CharacterIn(window.Title)))
            .OrderBy(account => seen.IndexOf(account.Window) is var place and >= 0 ? place : int.MaxValue)
            .ToList();
        var added = open.Select(account => account.Character).OfType<string>().Except(order).ToList();
        if (added.Count > 0)
        {
            order.AddRange(added);
            Save();
        }
        Accounts = InOrder(open);
    }

    public bool CanMove(Account account, int step) => NeighbourOf(account, step) is not null;

    public void Move(Account account, int step)
    {
        if (NeighbourOf(account, step) is not { } neighbour) return;
        order.Remove(account.Character!);
        order.Insert(order.IndexOf(neighbour) + (step > 0 ? 1 : 0), account.Character!);
        Save();
        Accounts = InOrder(Accounts);
    }

    private string? NeighbourOf(Account account, int step)
    {
        if (account.Character is null) return null;
        var characters = Accounts.Select(open => open.Character).OfType<string>().Distinct().ToList();
        return characters.IndexOf(account.Character) is var place and >= 0 ? characters.ElementAtOrDefault(place + step) : null;
    }

    private List<Account> InOrder(IEnumerable<Account> accounts) => [.. accounts.OrderBy(account => account.Character is { } name ? order.IndexOf(name) : int.MaxValue)];

    private void Save() => settings.Write(OrderSetting, string.Join('\n', order));
}
