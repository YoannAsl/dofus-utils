using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Text;
using AtelierDofus.Core.TreasureHunts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed record HuntNotice(string Heading, string Details, Action? Copy = null, bool IsBrief = false);

public sealed record HuntLineViewModel(int Index, HuntDirection? Direction, string Name, string PositionText, bool IsCurrent, bool CanCorrect, MapPosition? Position)
{
    public string Arrow => Direction switch
    {
        HuntDirection.Left => "\uE72B",
        HuntDirection.Right => "\uE72A",
        HuntDirection.Up => "\uE74A",
        HuntDirection.Down => "\uE74B",
        _ => "",
    };

    public string? ArrowText => Direction?.Towards();

    public override string ToString() => string.Join(", ", new[] { Name, ArrowText, PositionText }.Where(part => !string.IsNullOrEmpty(part)));
}

internal static class HuntWording
{
    public static string Towards(this HuntDirection direction) => direction switch
    {
        HuntDirection.Left => "vers la gauche",
        HuntDirection.Right => "vers la droite",
        HuntDirection.Up => "vers le haut",
        _ => "vers le bas",
    };

    public static string From(this HuntDirection direction, MapPosition position) => direction switch
    {
        HuntDirection.Left => $"à gauche de {position}",
        HuntDirection.Right => $"à droite de {position}",
        HuntDirection.Up => $"au-dessus de {position}",
        _ => $"en dessous de {position}",
    };
}

public sealed partial class TreasureHuntViewModel : ObservableObject, IDisposable
{
    private const int CopyAttempts = 3;
    private static readonly TimeSpan PauseBeforeCopyingAgain = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan PauseBeforeSayingSearching = TimeSpan.FromMilliseconds(150);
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
    private HuntNotice? waitingForGame;
    private HuntProgress? progress;
    private Correction? correction;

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

    public ObservableCollection<HuntLineViewModel> Lines { get; } = [];

    [ObservableProperty]
    public partial bool IsCorrecting { get; private set; }

    [ObservableProperty]
    public partial string? CorrectionLabel { get; private set; }

    [ObservableProperty]
    public partial string CorrectionName { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<string> SuggestedPositions { get; private set; } = [];

    [ObservableProperty]
    public partial string CorrectionText { get; set; } = "";

    [ObservableProperty]
    public partial string? CorrectionProblem { get; private set; }

    public Task Work { get; private set; } = Task.CompletedTask;

    public bool IsOn
    {
        get;
        set
        {
            field = value;
            if (!value) Close();
        }
    } = true;

    public void Handle(WatchEvent seen)
    {
        if (!IsOn) return;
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
            Announce(new("Panneau de chasse mal lu", Explain(read.Reading.Problem)), cancellation);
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
        waitingForGame = null;
        return working.Token;
    }

    private void Clear()
    {
        Heading = "Aucune chasse à l’écran";
        Details = "Ouvre une chasse légendaire dans Dofus : la commande de voyage de chaque indice est copiée toute seule.";
        (StepText, TravelCommand, CopyStatus, progress) = (null, null, null, null);
        Lines.Clear();
        StopCorrecting();
    }

    private async Task AdviseAsync(WatchEvent.HuntRead? read, CancellationToken cancellation)
    {
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                var advising = tracker.AdviseAsync(cancellation);
                if (await Task.WhenAny(advising, Task.Delay(PauseBeforeSayingSearching, cancellation)) != advising && attempt == 0) ShowSearching();
                var found = await advising;
                cancellation.ThrowIfCancellationRequested();
                if (found is null) return;
                await PresentAsync(found, read, cancellation);
                if (found.Advice is not HuntAdvice.NoAnswer) return;
                await pause(PausesBeforeAskingAgain[Math.Min(attempt, PausesBeforeAskingAgain.Length - 1)], cancellation);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void ShowSearching()
    {
        if (tracker.Panel is not { } panel) return;
        ShowStep(panel);
        (Heading, Details, TravelCommand, CopyStatus) = ("Recherche de l’indice…", null, null, null);
        ShowLines(new(panel, [.. panel.Lines.Select(line => new TrackedLine(French.WithCurlyApostrophes(line.Text), line.Direction, line.IsFound))], new HuntAdvice.NoAnswer()));
    }

    private void ShowLines(HuntProgress shown)
    {
        progress = shown;
        foreach (var row in shown.Lines.Select((line, index) => ToRow(line, index, shown)))
        {
            if (row.Index == Lines.Count) Lines.Add(row);
            else if (Lines[row.Index] != row) Lines[row.Index] = row;
        }
        while (Lines.Count > shown.Lines.Count) Lines.RemoveAt(Lines.Count - 1);
    }

    private async Task PresentAsync(HuntProgress found, WatchEvent.HuntRead? read, CancellationToken cancellation)
    {
        ShowStep(found.Panel);
        ShowLines(found);
        UpdateCorrection(found);

        if (found.Advice is HuntAdvice.GoTo target)
        {
            (Heading, Details, TravelCommand, CopyStatus) = (target.Clue, Describe(target), target.Target.TravelCommand, null);
            var key = (found.Panel.Step, found.Panel.Start, found.Panel.CurrentLine!.Value, target.Target);
            if (key == lastCopied) CopyStatus = "Déjà copiée";
            else await CopyWhenPossibleAsync(target, key, cancellation);
            return;
        }

        (TravelCommand, CopyStatus) = (null, null);
        if (found.Advice is HuntAdvice.StateUnknown or HuntAdvice.AttemptFailed && read?.Picture is { } picture)
        {
            pictures.Keep(picture, $"{found.Advice} {string.Join(' ', found.Panel.Lines.Select(line => line.Marker))} {found.Panel.AttemptsLeft}");
        }
        Announce(Explain(found.Advice), cancellation);
        if (OnPage(found.Advice) is var (heading, details)) (Heading, Details) = (heading, details);
    }

    private void UpdateCorrection(HuntProgress found)
    {
        var isKept = correction is { } open
            && (open.IsByHand || CorrectionText.Length > 0)
            && open.Step == (found.Panel.Step, found.Panel.Start)
            && open.Line < found.Lines.Count
            && found.Lines[open.Line].IsFound;
        var asked = found.Advice switch
        {
            HuntAdvice.PositionNeeded needed => (needed.Line, needed.Clue, Suggestions: new[] { needed.Player, needed.Expected }),
            HuntAdvice.StateUnknown state => (state.Line, state.Clue, [tracker.PlayerAround(state.Line)]),
            _ => ((int Line, string Clue, MapPosition?[] Suggestions)?)null,
        };
        if (isKept) CorrectionLabel = asked?.Line == correction!.Line ? null : CorrectionName;
        else if (asked is { } question) AskPosition(question.Line, question.Clue, isByHand: false, question.Suggestions);
        else StopCorrecting();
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
                    Show(new(target.Clue, $"{Describe(target)}\nCommande copiée, colle-la dans le chat.", CopyAgainFromGame), cancellation);
                    return;
                }
                failures++;
            }
            else
            {
                CopyStatus = "Sera copiée au retour dans Dofus";
            }
            await pause(PauseBeforeCopyingAgain, cancellation);
        }
        CopyStatus = "Presse-papiers occupé, réessaie";
        Show(new(target.Clue, $"{Describe(target)}\nLe presse-papiers est occupé, rien n’est copié.", CopyAgainFromGame), cancellation);
    }

    [RelayCommand(CanExecute = nameof(CanCopyAgain))]
    private void CopyAgain()
    {
        if (TravelCommand is not { } command) return;
        CopyStatus = copy(command) ? "Copiée" : "Presse-papiers occupé, réessaie";
    }

    private void CopyAgainFromGame()
    {
        if (TravelCommand is not { } command) return;
        CopyAgain();
        show(new(command, CopyStatus!, IsBrief: true));
    }

    private bool CanCopyAgain() => TravelCommand is not null;

    [RelayCommand]
    private void Correct(HuntLineViewModel line)
    {
        AskPosition(line.Index, line.Name, isByHand: true, line.Position is null ? tracker.PlayerAround(line.Index) : null);
        CorrectionText = line.Position is { } position ? $"{position.X},{position.Y}" : "";
    }

    [RelayCommand]
    private void UseSuggestion(string position)
    {
        CorrectionText = position;
        UsePosition();
    }

    [RelayCommand]
    private void UsePosition()
    {
        if (correction is not { } open) return;
        if (WrittenByHand().Match(CorrectionText) is not { Success: true } written)
        {
            CorrectionProblem = "Écris deux nombres, par exemple 15,-61.";
            return;
        }
        var position = new MapPosition(int.Parse(written.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(written.Groups[2].Value, CultureInfo.InvariantCulture));
        if (position != open.Doubted && Contradiction(open.Line, position) is { } contradiction)
        {
            correction = open with { Doubted = position };
            CorrectionProblem = $"{contradiction} Clique encore sur Utiliser pour la garder.";
            return;
        }
        tracker.Correct(open.Line, position);
        StopCorrecting();
        Work = AdviseAsync(null, Restart());
    }

    [RelayCommand]
    private void StopCorrecting()
    {
        correction = null;
        (IsCorrecting, CorrectionLabel, CorrectionProblem, SuggestedPositions, CorrectionText) = (false, null, null, [], "");
    }

    private string? Contradiction(int line, MapPosition position)
    {
        if (progress is not { } shown || shown.Lines[line].Direction is not { } direction) return null;
        var from = line == 0 ? shown.Panel.Start : shown.Lines[line - 1].Position;
        return from is not { } start || start.IsMostlyTowards(position, direction) ? null : $"{position} n’est pas {direction.From(start)}.";
    }

    private void AskPosition(int line, string clue, bool isByHand, params MapPosition?[] suggestions)
    {
        correction = new(line, (tracker.Panel!.Step, tracker.Panel.Start), isByHand);
        CorrectionName = $"Position de « {clue} »";
        CorrectionLabel = isByHand ? CorrectionName : null;
        (IsCorrecting, CorrectionProblem, CorrectionText) = (true, null, "");
        SuggestedPositions = [.. suggestions.OfType<MapPosition>().Select(position => position.ToString())];
    }

    private void ShowStep(HuntPanel panel) =>
        StepText = $"Étape {panel.Step}/{panel.Steps} · départ {panel.Start}{(panel.AttemptsLeft is { } left ? $" · {left} {French.Plural(left, "essai restant", "essais restants")}" : "")}";

    private void Announce(HuntNotice notice, CancellationToken cancellation)
    {
        (Heading, Details) = (notice.Heading, notice.Details);
        if (notice != lastShown) Show(notice, cancellation);
    }

    private async void Show(HuntNotice notice, CancellationToken cancellation)
    {
        waitingForGame = notice;
        try
        {
            while (!isGameInFront())
            {
                await pause(PauseBeforeCopyingAgain, cancellation);
                if (waitingForGame != notice) return;
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        waitingForGame = null;
        lastShown = notice;
        show(notice);
    }

    private static HuntLineViewModel ToRow(TrackedLine line, int index, HuntProgress progress)
    {
        var isCurrent = index == progress.Panel.CurrentLine;
        var note = line.Source switch
        {
            PositionSource.Player => " · ta position",
            PositionSource.PlayerAside => " · ta position, décalée",
            PositionSource.Assumed => " · supposée",
            PositionSource.Typed => " · indiquée",
            _ => "",
        };
        var missing = progress.Advice is HuntAdvice.AllFound or HuntAdvice.NoAnswer ? "" : isCurrent ? "À chercher" : "Position inconnue";
        return new(index, line.Direction, line.Name, line.Position is { } position ? $"{position}{note}" : missing, isCurrent, line.IsFound && progress.Advice is not HuntAdvice.AllFound, line.Position);
    }

    private static string AsideStart(bool isAside, MapPosition? from) => isAside ? $"\nDépart décalé : ta position {from}, à vérifier." : "";

    private static string Describe(HuntAdvice.GoTo target) =>
        $"{target.Distance} {French.Plural(target.Distance, "carte")} {target.Direction.Towards()} · {target.Target}{(target.IsAssumed ? $"\nDépart supposé : ta position {target.From}, à vérifier." : "")}{AsideStart(target.IsStartAside, target.From)}{(target.OutdatedSince is { } date ? $"\nDofusDB ne répond pas : sa réponse du {date.ToLocalTime().ToString("dd/MM/yyyy", French.Culture)} est utilisée." : "")}";

    private static HuntNotice Explain(HuntAdvice advice) => advice switch
    {
        HuntAdvice.LookAround { IsCreature: true } creature => new(creature.Clue, $"Avance {creature.Direction.Towards()}{(creature.From is { } start ? $" depuis {start}" : "")}, carte par carte. Clique sur son repère dès que tu le vois.{AsideStart(creature.IsStartAside, creature.From)}"),
        HuntAdvice.LookAround clue => new(clue.Clue, $"Absent de DofusDB dans cette direction. À chercher {clue.Direction.Towards()} depuis {clue.From}.{AsideStart(clue.IsStartAside, clue.From)}"),
        HuntAdvice.PositionNeeded { Expected: { } expected, Player: { } player } needed => new("Position à confirmer", $"« {needed.Clue} » : DofusDB donne {expected}, tu étais en {player}. Choisis dans Atelier Dofus."),
        HuntAdvice.PositionNeeded needed => new("Position à indiquer", $"« {needed.Clue} » est trouvé, mais sa position n’est pas connue. Indique-la dans Atelier Dofus."),
        HuntAdvice.ArrowUnread arrow => new(arrow.Clue, "Sa flèche n’a pas été reconnue. Rien n’est copié."),
        HuntAdvice.StateUnknown state => new("Repère non reconnu", $"Si « {state.Clue} » est trouvé, indique sa position dans Atelier Dofus. Rien n’est copié."),
        HuntAdvice.AttemptFailed failed => new("Essai raté", $"{AttemptsLeft(failed)} Rien n’est copié tant que la position fausse n’est pas corrigée dans Atelier Dofus."),
        HuntAdvice.NoAnswer => new("DofusDB ne répond pas", "Rien n’est copié. Nouvel essai automatique."),
        HuntAdvice.Fight => new("Dernière étape", "Plus d’indice à chercher, il reste le combat."),
        _ => new("Tous les indices sont trouvés", "Valide l’étape dans Dofus."),
    };

    private static (string Heading, string Details)? OnPage(HuntAdvice advice) => advice switch
    {
        HuntAdvice.PositionNeeded { Expected: { } expected, Player: { } player } needed => ($"Où était « {needed.Clue} » ?", $"DofusDB donne {expected}, tu étais en {player}."),
        HuntAdvice.PositionNeeded needed => ($"Où était « {needed.Clue} » ?", $"Sa position sert de départ à l’indice suivant.{(needed.Player is { } player ? $" Ta dernière position vue : {player}." : "")}"),
        HuntAdvice.StateUnknown state => ("Repère non reconnu", $"Si « {state.Clue} » est trouvé, indique sa position."),
        HuntAdvice.AttemptFailed failed => ("Essai raté", $"{AttemptsLeft(failed)} Corrige la position fausse pour reprendre les copies."),
        _ => null,
    };

    private static string AttemptsLeft(HuntAdvice.AttemptFailed failed) => $"{French.Plural(failed.AttemptsLeft, "Il reste 1 essai", $"Il reste {failed.AttemptsLeft} essais")}.";

    private static string Explain(HuntProblem? problem) => problem switch
    {
        HuntProblem.StartUnread => "La position de départ n’est pas sûre. Rien n’est copié.",
        HuntProblem.StepUnread => "Le numéro de l’étape n’est pas lisible. Rien n’est copié.",
        HuntProblem.AttemptsUnread => "Le bas du panneau n’est pas visible. Rien n’est copié.",
        HuntProblem.MarkersDisagree => "Les repères ne correspondent pas aux indices affichés. Rien n’est copié.",
        _ => "Un indice n’est pas lisible. Rien n’est copié.",
    };

    [GeneratedRegex(@"^\s*\[?\s*(-?\d{1,3})\s*[,; ]\s*(-?\d{1,3})\s*\]?\s*$")]
    private static partial Regex WrittenByHand();

    private sealed record Correction(int Line, (int, MapPosition) Step, bool IsByHand, MapPosition? Doubted = null);
}
