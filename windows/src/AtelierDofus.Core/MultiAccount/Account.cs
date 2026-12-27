using System.Text.RegularExpressions;

namespace AtelierDofus.Core.MultiAccount;

public sealed partial record Account(nint Window, string? Character)
{
    public static string? CharacterIn(string title)
    {
        var name = title.Split(" - ", 2)[0].Trim();
        return name.Length == 0 || GameName().IsMatch(name) ? null : name;
    }

    [GeneratedRegex(@"^dofus(\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex GameName();
}
