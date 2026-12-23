using System.Globalization;
using System.Net.Http;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.TreasureHunts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed record HuntNotice(string Heading, string Details, Action? Copy = null);

public sealed record HuntLineViewModel(int Index, string Arrow, string Name, string PositionText, bool IsCurrent, bool CanCorrect);

public sealed partial class TreasureHuntViewModel : ObservableObject, IDisposable
{
    private const int CopyAttempts = 3;
    private static readonly TimeSpan PauseBeforeCopyingAgain = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan[] PausesBeforeAskingAgain = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)];

    private readonly HuntTracker tracker;
    private readonly HuntPictures pictures;
    private readonly Func<string, bool> copy;
    private readonly Func<bool> isGameInFront;
    private readonly Action<HuntNotice> show;
    private readonly Func<TimeSpan, CancellationToken, Task> pause;
    private CancellationTokenSource? working;
    private (int Step, MapPosition Start, int Line, MapPosition Target)? lastCopied;
    private HuntNotice? lastShown;
    private int? lineToCorrect;

    public TreasureHuntViewModel(HuntTracker tracker, HuntPictures pictures, Func<string, bool> copy, Func<bool> isGameInFront, Action<HuntNotice> show, Func<TimeSpan, CancellationToken, Task>? pause = null)
    {
        this.tracker = tracker;
        this.pictures = pictures;
        this.copy = copy;
        this.isGameInFront = isGameInFront;
        this.show = show;
        this.pause = pause ?? Task.Delay;
        Clear();
    }

    [ObservableProperty]
    public partial string Heading { get; private set; } = "";

    [ObservableProperty]
    public partial string? Details { get; private set; }

    [ObservableProperty]
    public partial string? StepText { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyAgainCommand))]
    public partial string? TravelCommand { get; private set; }

    [ObservableProperty]
    public partial string? CopyStatus { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<HuntLineViewModel> Lines { get; private set; } = [];

    [ObservableProperty]
    public partial string? CorrectionLabel { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<string> SuggestedPositions { get; private set; } = [];

    [ObservableProperty]
    public partial string CorrectionText { get; set; } = "";

    [ObservableProperty]
    public partial string? CorrectionProblem { get; private set; }

    public Task Work { get; private set; } = Task.CompletedTask;

    public void Handle(WatchEvent seen)
    {
        if (seen is WatchEvent.HuntRead read) Follow(read);
        else if (seen is WatchEvent.HuntClosed) Close();
    }

    public void Dispose() => working?.Cancel();

    private void Follow(WatchEvent.HuntRead read)
    {
        var cancellation = Restart();
        if (read.Reading.Panel is not { } panel)
        {
            Clear();
            if (read.Picture is { } picture && read.Reading.Problem is HuntProblem.MarkersDisagree or HuntProblem.LinesUnread) pictures.Keep(read.Picture!, $"{read.Reading.Problem}");
            Announce(new("Panneau de chasse mal lu", Explain(read.Reading.Problem)));
            return;
        }
        tracker.Observe(panel, read.Player);
        Work = AdviseAsync(read, cancellation);
    }

    private void Close()
    {
        Restart();
        Clear();
    }

    private CancellationToken Restart()
    {
        working?.Cancel();
        working = new();
        return working.Token;
    }

    private void Clear()
    {
        Heading = "Aucune chasse à l’écran";
        Details = "Ouvre une chasse légendaire dans Dofus : la commande de voyage de chaque indice est copiée toute seule.";
        (StepText, TravelCommand, CopyStatus, Lines) = (null, null, null, []);
        StopCorrecting();
    }

    private async Task AdviseAsync(WatchEvent.HuntRead? read, CancellationToken cancellation)
    {
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    var progress = await tracker.AdviseAsync(cancellation);
                    cancellation.ThrowIfCancellationRequested();
                    if (progress is not null) await PresentAsync(progress, read, cancellation);
                    return;
                }
                catch (HttpRequestException)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var wait = PausesBeforeAskingAgain[Math.Min(attempt, PausesBeforeAskingAgain.Length - 1)];
                    ShowStep(tracker.Panel!);
                    TravelCommand = null;
                    CopyStatus = null;
                    var notice = new HuntNotice("DofusDB ne répond pas", $"Rien n’est copié. Nouvel essai dans {(int)wait.TotalSeconds} s.");
                    if (attempt == 0) Announce(notice);
                    else (Heading, Details) = (notice.Heading, notice.Details);
                    await pause(wait, cancellation);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task PresentAsync(HuntProgress progress, WatchEvent.HuntRead? read, CancellationToken cancellation)
    {
        ShowStep(progress.Panel);
        Lines = [.. progress.Lines.Select((line, index) => ToRow(line, index, progress))];
        if (progress.Advice is HuntAdvice.PositionNeeded needed) AskPosition(needed.Line, needed.Clue, needed.Player, needed.Expected);
        else StopCorrecting();

        if (progress.Advice is HuntAdvice.GoTo target)
        {
            (Heading, Details, TravelCommand, CopyStatus) = (target.Clue, Describe(target), target.Target.TravelCommand, null);
            var key = (progress.Panel.Step, progress.Panel.Start, progress.Panel.CurrentLine!.Value, target.Target);
            if (key == lastCopied) CopyStatus = "Déjà copiée";
            else await CopyWhenPossibleAsync(target, key, cancellation);
            return;
        }

        (TravelCommand, CopyStatus) = (null, null);
        if (progress.Advice is HuntAdvice.StateUnknown or HuntAdvice.AttemptFailed && read?.Picture is { } picture)
        {
            pictures.Keep(picture, $"{progress.Advice} {string.Join(' ', progress.Panel.Lines.Select(line => line.Marker))} {progress.Panel.AttemptsLeft}");
        }
        Announce(Explain(progress.Advice));
    }

    private async Task CopyWhenPossibleAsync(HuntAdvice.GoTo target, (int, MapPosition, int, MapPosition) key, CancellationToken cancellation)
    {
        for (var failures = 0; failures < CopyAttempts;)
        {
            if (isGameInFront())
            {
                if (copy(target.Target.TravelCommand))
                {
                    lastCopied = key;
                    CopyStatus = "Copiée";
                    Show(new(target.Clue, $"{Describe(target)}\nCommande copiée, colle-la dans le chat.", CopyAgain));
                    return;
                }
                failures++;
            }
            else
            {
                CopyStatus = "Copiée dès que Dofus sera au premier plan";
            }
            await pause(PauseBeforeCopyingAgain, cancellation);
        }
        CopyStatus = "Presse-papiers occupé, réessaie";
        Show(new(target.Clue, $"{Describe(target)}\nLe presse-papiers est occupé, rien n’est copié.", CopyAgain));
    }

    [RelayCommand(CanExecute = nameof(CanCopyAgain))]
    private void CopyAgain()
    {
        if (TravelCommand is not { } command) return;
        CopyStatus = copy(command) ? "Copiée" : "Presse-papiers occupé, réessaie";
    }

    private bool CanCopyAgain() => TravelCommand is not null;

    [RelayCommand]
    private void Correct(HuntLineViewModel line) => AskPosition(line.Index, line.Name, null, null);

    [RelayCommand]
    private void UseSuggestion(string position)
    {
        CorrectionText = position;
        UsePosition();
    }

    [RelayCommand]
    private void UsePosition()
    {
        if (lineToCorrect is not { } line) return;
        if (WrittenByHand().Match(CorrectionText) is not { Success: true } written)
        {
            CorrectionProblem = "Écris deux nombres, par exemple 15,-61.";
            return;
        }
        tracker.Correct(line, new(int.Parse(written.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(written.Groups[2].Value, CultureInfo.InvariantCulture)));
        StopCorrecting();
        Work = AdviseAsync(null, Restart());
    }

    [RelayCommand]
    private void StopCorrecting()
    {
        lineToCorrect = null;
        (CorrectionLabel, CorrectionProblem, SuggestedPositions, CorrectionText) = (null, null, [], "");
    }

    private void AskPosition(int line, string clue, params MapPosition?[] suggestions)
    {
        lineToCorrect = line;
        CorrectionLabel = $"Position de « {clue} »";
        CorrectionProblem = null;
        CorrectionText = "";
        SuggestedPositions = [.. suggestions.OfType<MapPosition>().Select(position => position.ToString())];
    }

    private void ShowStep(HuntPanel panel) =>
        StepText = $"Étape {panel.Step}/{panel.Steps} · départ {panel.Start}{(panel.AttemptsLeft is { } left ? $" · {left} {French.Plural(left, "essai restant", "essais restants")}" : "")}";

    private void Announce(HuntNotice notice)
    {
        (Heading, Details) = (notice.Heading, notice.Details);
        if (notice != lastShown) Show(notice);
    }

    private void Show(HuntNotice notice)
    {
        lastShown = notice;
        if (isGameInFront()) show(notice);
    }

    private static HuntLineViewModel ToRow(TrackedLine line, int index, HuntProgress progress)
    {
        var note = line.Source switch
        {
            PositionSource.Player => " · ta position",
            PositionSource.Assumed => " · supposée",
            PositionSource.Typed => " · corrigée",
            _ => "",
        };
        return new(index, Arrow(line.Direction), line.Name, line.Position is { } position ? $"{position}{note}" : "Position inconnue", index == progress.Panel.CurrentLine, line.IsFound);
    }

    private static string Describe(HuntAdvice.GoTo target) =>
        $"{target.Distance} {French.Plural(target.Distance, "carte")} {Towards(target.Direction)} · {target.Target}{(target.IsAssumed ? $"\nDépart supposé : ta position {target.From}, à vérifier." : "")}{(target.OutdatedSince is { } date ? $"\nDofusDB ne répond pas : sa réponse du {date.ToLocalTime().ToString("dd/MM/yyyy", French.Culture)} est utilisée." : "")}";

    private static HuntNotice Explain(HuntAdvice advice) => advice switch
    {
        HuntAdvice.LookAround { IsCreature: true } creature => new(creature.Clue, $"À chercher carte par carte {Towards(creature.Direction)} depuis {creature.From}. Clique sur son repère dès que tu le vois, avant de repartir."),
        HuntAdvice.LookAround clue => new(clue.Clue, $"Absent de DofusDB dans cette direction. À chercher {Towards(clue.Direction)} depuis {clue.From}."),
        HuntAdvice.PositionNeeded { Expected: { } expected, Player: { } player } needed => new("Position à confirmer", $"« {needed.Clue} » : DofusDB donne {expected}, tu étais en {player}. Choisis dans Atelier Dofus."),
        HuntAdvice.PositionNeeded needed => new("Position à indiquer", $"« {needed.Clue} » a été trouvé, mais sa position n’est pas connue. Indique-la dans Atelier Dofus."),
        HuntAdvice.ArrowUnread arrow => new(arrow.Clue, "Sa flèche n’a pas été reconnue. Rien n’est copié."),
        HuntAdvice.StateUnknown state => new("Repère inconnu", $"Celui de « {state.Clue} » n’est ni blanc ni jaune, ou son état a changé. Rien n’est copié."),
        HuntAdvice.AttemptFailed failed => new("Essai raté", $"{French.Plural(failed.AttemptsLeft, "Il reste 1 essai", $"Il reste {failed.AttemptsLeft} essais")}. Rien n’est copié tant que la position fausse n’est pas corrigée dans Atelier Dofus."),
        HuntAdvice.Fight => new("Place au combat", "Plus rien à copier."),
        _ => new("Tous les indices sont trouvés", "Rien à copier, valide l’étape dans Dofus."),
    };

    private static string Explain(HuntProblem? problem) => problem switch
    {
        HuntProblem.StartUnread => "La position de départ n’est pas sûre. Rien n’est copié.",
        HuntProblem.StepUnread => "Le numéro de l’étape n’est pas lisible. Rien n’est copié.",
        HuntProblem.AttemptsUnread => "Le bas du panneau n’est pas visible. Rien n’est copié.",
        HuntProblem.MarkersDisagree => "Les repères ne correspondent pas aux indices affichés. Rien n’est copié.",
        _ => "Un indice n’est pas lisible. Rien n’est copié.",
    };

    private static string Towards(HuntDirection direction) => direction switch
    {
        HuntDirection.Left => "vers la gauche",
        HuntDirection.Right => "vers la droite",
        HuntDirection.Up => "vers le haut",
        _ => "vers le bas",
    };

    private static string Arrow(HuntDirection? direction) => direction switch
    {
        HuntDirection.Left => "\uE72B",
        HuntDirection.Right => "\uE72A",
        HuntDirection.Up => "\uE74A",
        HuntDirection.Down => "\uE74B",
        _ => "",
    };

    [GeneratedRegex(@"^\s*\[?\s*(-?\d{1,3})\s*[,; ]\s*(-?\d{1,3})\s*\]?\s*$")]
    private static partial Regex WrittenByHand();
}
