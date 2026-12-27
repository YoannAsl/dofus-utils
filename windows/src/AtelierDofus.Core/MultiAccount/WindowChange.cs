namespace AtelierDofus.Core.MultiAccount;

public enum SharedInputResult
{
    Asked,
    NotShared,
    TookTooLong,
}

public interface IForeground
{
    nint Front { get; }

    bool IsHung(nint window);

    bool Ask(nint window);

    SharedInputResult AskSharingInputWith(nint front, nint window);

    void WaitABit();
}

public sealed class WindowChange(IForeground foreground, ClickModeLog log)
{
    public const int LongestWait = 20;

    public bool BringForward(nint window)
    {
        var before = foreground.Front;
        if (before == window) return true;
        if (foreground.Ask(window) && HasLeft(before))
        {
            log.Note("Appel normal : accepté");
            return true;
        }
        log.Note("Appel normal : refusé");
        return BringForwardSharingInput(before, window);
    }

    private bool BringForwardSharingInput(nint before, nint window)
    {
        if (before == 0)
        {
            log.Note("Second moyen : impossible, aucune fenêtre n’était devant");
            return false;
        }
        if (foreground.IsHung(before) || foreground.IsHung(window))
        {
            log.Note("Second moyen : pas essayé, une fenêtre ne répond pas");
            return false;
        }
        var result = foreground.AskSharingInputWith(before, window);
        var succeeded = result == SharedInputResult.NotShared ? HasLeftNow(before) : HasLeft(before);
        log.Note($"Second moyen : {(succeeded ? "accepté" : "refusé")}{result switch
        {
            SharedInputResult.NotShared => ", rattachement impossible",
            SharedInputResult.TookTooLong => ", réponse trop lente",
            _ => "",
        }}");
        return succeeded;
    }

    private bool HasLeft(nint before)
    {
        for (var wait = 0; wait < LongestWait; wait++)
        {
            if (HasLeftNow(before)) return true;
            foreground.WaitABit();
        }
        return HasLeftNow(before);
    }

    private bool HasLeftNow(nint before) => foreground.Front is var front && front != 0 && front != before;
}
