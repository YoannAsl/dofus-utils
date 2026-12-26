using System.Diagnostics;
using AtelierDofus.Core.Breeding;
using AtelierDofus.Core.Capture;
using AtelierDofus.Core.Imaging;
using AtelierDofus.Core.Storage;
using AtelierDofus.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtelierDofus.App.ViewModels;

public sealed record ColourStock(string Colour, int Males, int Females);

public sealed record GenerationStock(string Title, IReadOnlyList<ColourStock> Colours);

public sealed class ObtainedColourViewModel(MountColour colour, StableViewModel stable) : ObservableObject
{
    public MountColour Colour => colour;

    public bool IsObtained
    {
        get => stable.IsObtained(colour);
        set => stable.SetObtained([colour], value);
    }

    public void Refresh() => OnPropertyChanged(nameof(IsObtained));
}

public sealed class ObtainedGenerationViewModel(IGrouping<int, MountColour> generation, StableViewModel stable) : ObservableObject
{
    public string Title { get; } = $"Génération {generation.Key}";
    public IReadOnlyList<ObtainedColourViewModel> Colours { get; } = [.. generation.Select(colour => new ObtainedColourViewModel(colour, stable))];

    public bool? AreObtained
    {
        get => generation.All(stable.IsObtained) ? true : generation.Any(stable.IsObtained) ? null : false;
        set
        {
            stable.SetObtained([.. generation], AreObtained != true);
            OnPropertyChanged();
        }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(AreObtained));
        foreach (var colour in Colours) colour.Refresh();
    }
}

public sealed partial class StableViewModel : ObservableObject
{
    private static readonly CaptureReport NothingRead = new(0, 0, [], []);

    private readonly MountFamily family;
    private readonly StableStore store;
    private readonly IScreenTextReader reader;
    private readonly Notifications notifications;
    private readonly Action planReady;
    private readonly SemaphoreSlim oneBatchAtATime = new(1, 1);
    private int batchesToRead;
    private CaptureReport earlierBatches = NothingRead;
    private CancellationTokenSource? planning;
    private Stable stable;
    private HashSet<string> obtained;

    public StableViewModel(MountFamily family, StableStore store, IScreenTextReader reader, Notifications notifications, Action planReady)
    {
        this.family = family;
        this.store = store;
        this.reader = reader;
        this.notifications = notifications;
        this.planReady = planReady;
        stable = store.Of(family);
        obtained = [.. stable.Obtained];
        Reading = MountNames.ReadDraft(stable.Draft, family);
        Obtained = [.. family.Generations.Where(generation => generation.Key >= 2).Select(generation => new ObtainedGenerationViewModel(generation, this))];
        store.Changed += Refresh;
    }

    public IReadOnlyList<ObtainedGenerationViewModel> Obtained { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReadText), nameof(Inventory), nameof(HasNames), nameof(IsEmpty), nameof(CompletedText), nameof(RefusedText), nameof(ReportedText), nameof(HasUnusedNames))]
    [NotifyCanExecuteChangedFor(nameof(ComputeCommand))]
    public partial MountListReading Reading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ComputeText), nameof(RecomputeText))]
    public partial bool IsComputing { get; private set; }

    [ObservableProperty]
    public partial string? CaptureStatus { get; private set; }

    [ObservableProperty]
    public partial string? CorrectedText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnusedNames))]
    public partial string? UnreadableText { get; private set; }

    [ObservableProperty]
    public partial string? ReadingProblem { get; private set; }

    [ObservableProperty]
    public partial string? Problem { get; private set; }

    public string Draft
    {
        get => stable.Draft;
        set
        {
            if (value != stable.Draft) store.SetDraft(family, value);
        }
    }

    public bool IsForGenetons
    {
        get => stable.Objective == BreedingObjective.Genetons;
        set
        {
            if (value) store.SetObjective(family, BreedingObjective.Genetons);
        }
    }

    public bool IsForSuccess
    {
        get => stable.Objective == BreedingObjective.Success;
        set
        {
            if (value) store.SetObjective(family, BreedingObjective.Success);
        }
    }

    public bool AvoidsObtained
    {
        get => stable.AvoidsObtained;
        set => store.SetAvoidsObtained(family, value);
    }

    public bool HasUnusedNames => (RefusedText ?? UnreadableText ?? ReportedText) is not null;
    public bool IsEmpty => !HasNames;
    public bool HasNames => Reading.Codes.Count > 0;
    public string RecomputeText => IsComputing ? "Calcul en cours…" : "Recalculer";
    public string ComputeText => IsComputing ? "Calcul en cours…" : "Calculer les reproductions";
    public string MissingText => stable.MissingIn(family).Count() is var missing ? $"Naissances déjà obtenues · {BreedingText.Counted(missing, "couleur")} à faire naître" : "";
    public string? ReadText => HasNames ? $"{BreedingText.Counted(Reading.Codes.Count, "monture lue", "montures lues")}, {BreedingText.Counted(Inventory.Sum(generation => generation.Colours.Count), "couleur")}" : null;
    public string? CompletedText => Reading.Completed.Count > 0 ? $"{BreedingText.Counted(Reading.Completed.Count, "nom coupé complété", "noms coupés complétés")} (2e parent = couleur de la monture)" : null;
    public string? RefusedText => Reading.Refused.Count > 0 ? $"Non pris en compte, à vérifier en jeu : {string.Join(", ", Reading.Refused)}" : null;
    public string? ReportedText => Reading.Unreadable.Count > 0 ? $"Signalés illisibles dans la liste collée : {string.Join(", ", Reading.Unreadable)}" : null;

    public IReadOnlyList<GenerationStock> Inventory =>
    [
        .. Reading.Codes
            .Select(code => MountNames.Parse(code, family)!)
            .GroupBy(mount => mount.Colour)
            .OrderBy(mounts => mounts.Key.Generation)
            .ThenBy(mounts => mounts.Key.Label, French.Alphabetical)
            .GroupBy(mounts => mounts.Key.Generation, mounts => new ColourStock(mounts.Key.Label, mounts.Count(mount => mount.Sex == Sex.Male), mounts.Count(mount => mount.Sex == Sex.Female)))
            .Select(generation => new GenerationStock($"G{generation.Key}", [.. generation])),
    ];

    private bool HasContent => stable.Draft.Length > 0 || stable.Plan is not null;

    public bool IsObtained(MountColour colour) => obtained.Contains(colour.Id);

    public void SetObtained(IReadOnlyCollection<MountColour> colours, bool isObtained) => store.SetObtained(family, colours, isObtained);

    public async Task ReadImagesAsync(IEnumerable<PixelImage> images)
    {
        if (batchesToRead++ == 0)
        {
            earlierBatches = NothingRead;
            (Problem, ReadingProblem, CorrectedText, UnreadableText) = (null, null, null, null);
        }
        await oneBatchAtATime.WaitAsync();
        var batch = NothingRead;
        CaptureStatus = "Lecture de la capture…";
        try
        {
            foreach (var image in images)
            {
                var capture = await StableCapture.ReadAsync(reader, image, family);
                if (capture.Names.Count > 0) store.AddNames(family, capture.Names);
                batch = batch.And(new(1, capture.Names.Count, capture.Corrected, capture.Unreadable));
                CaptureStatus = $"Lecture des captures… {BreedingText.Counted(earlierBatches.Added + batch.Added, "monture ajoutée", "montures ajoutées")}.";
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Trace.TraceError($"Étable : {error}");
            ReadingProblem = $"Lecture impossible : {error.Message}";
        }
        finally
        {
            reader.ReleaseBuffers();
            Show(earlierBatches = earlierBatches.And(batch));
            batchesToRead--;
            oneBatchAtATime.Release();
        }
    }

    private void Show(CaptureReport report)
    {
        CaptureStatus = report.Added > 0 ? $"{BreedingText.Counted(report.Added, "monture ajoutée", "montures ajoutées")}." : report.Read > 0 ? "Aucun nom de monture lu sur cette capture." : null;
        CorrectedText = report.Corrected.Count > 0 ? $"Corrigés, à vérifier : {string.Join("   ", report.Corrected.Select(name => $"{name.From} → {name.To}"))}" : null;
        UnreadableText = report.Unreadable.Count > 0 ? $"Illisibles, à ajouter à la main : {string.Join(", ", report.Unreadable)}" : null;
    }

    [RelayCommand(CanExecute = nameof(HasNames), AllowConcurrentExecutions = true)]
    private async Task ComputeAsync()
    {
        planning?.Cancel();
        var current = planning = new();
        var request = stable.RequestFor(family);
        IsComputing = true;
        Problem = null;
        try
        {
            var plan = await Task.Run(() => StablePlanner.Plan(request, current.Token), current.Token);
            if (current.IsCancellationRequested) return;
            store.SetPlan(family, plan, request);
            planReady();
        }
        catch (OperationCanceledException)
        {
        }
        catch (UnplannableStableException error)
        {
            if (!current.IsCancellationRequested) Problem = error.Message;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Trace.TraceError($"Étable : {error}");
            if (!current.IsCancellationRequested) Problem = $"Calcul impossible : {error.Message}";
        }
        finally
        {
            if (current == planning) IsComputing = false;
            current.Dispose();
            if (current == planning) planning = null;
        }
    }

    [RelayCommand(CanExecute = nameof(HasContent))]
    private void Clear()
    {
        planning?.Cancel();
        var cleared = stable;
        store.Clear(family);
        earlierBatches = NothingRead;
        (CaptureStatus, CorrectedText, UnreadableText, Problem, ReadingProblem) = (null, null, null, null, null);
        notifications.Show($"Étable vidée · {family.Label}", () => store.PutBack(family, cleared));
    }

    private void Refresh()
    {
        var before = stable;
        stable = store.Of(family);
        if (before.Draft != stable.Draft)
        {
            Reading = MountNames.ReadDraft(stable.Draft, family);
            OnPropertyChanged(nameof(Draft));
        }
        if (!before.Obtained.SequenceEqual(stable.Obtained))
        {
            obtained = [.. stable.Obtained];
            foreach (var generation in Obtained) generation.Refresh();
        }
        foreach (var name in new[] { nameof(IsForGenetons), nameof(IsForSuccess), nameof(AvoidsObtained), nameof(MissingText) }) OnPropertyChanged(name);
        ClearCommand.NotifyCanExecuteChanged();
    }

    private sealed record CaptureReport(int Read, int Added, IReadOnlyList<NameCorrection> Corrected, IReadOnlyList<string> Unreadable)
    {
        public CaptureReport And(CaptureReport next) => new(Read + next.Read, Added + next.Added, [.. Corrected, .. next.Corrected], [.. Unreadable, .. next.Unreadable]);
    }
}
