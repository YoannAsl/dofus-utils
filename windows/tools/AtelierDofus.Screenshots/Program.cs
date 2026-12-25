using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Screenshots;

internal static class Program
{
    private const int Done = 0;
    private const int StepFailed = 1;
    private const int WrongUse = 2;
    private static readonly TimeSpan LongestRun = TimeSpan.FromMinutes(5);

    [STAThread]
    private static int Main(string[] arguments)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            var request = Request.From(arguments);
            if (HiddenDesktop.IsCurrent) return TakePictures(request);
            Directory.CreateDirectory(request.Pictures);
            if (HiddenDesktop.RunAgain(LongestRun) is { } code) return code;
            Console.Error.WriteLine($"Stopped after {LongestRun.TotalMinutes} minutes.");
            return StepFailed;
        }
        catch (WrongUseException error)
        {
            Console.Error.WriteLine(error.Message);
            return WrongUse;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int TakePictures(Request request)
    {
        Trace.Listeners.Add(new ConsoleTraceListener(useErrorStream: true));
        using var work = new PendingWork();
        Assembly.SetEntryAssembly(typeof(App.App).Assembly);
        var app = new App.App();
        app.Startup += (_, _) => app.Dispatcher.InvokeAsync(async () => Environment.Exit(await RunAsync(app, work, request)));
        app.InitializeComponent();
        app.Run();
        Console.Error.WriteLine("The app closed before the end of the steps. Another Atelier Dofus may be using this data folder.");
        return StepFailed;
    }

    private static async Task<int> RunAsync(App.App app, PendingWork work, Request request)
    {
        var current = "start";
        try
        {
            var screen = new Screen(app, work);
            await screen.SettleAsync();
            var steps = new StepRunner(screen, request.Pictures);
            foreach (var step in request.Steps)
            {
                current = step.ToString();
                await steps.RunAsync(step);
            }
            return Done;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Failed at \"{current}\": {(error is StepException ? error.Message : error)}");
            return StepFailed;
        }
    }
}

internal sealed record Request(string Pictures, IReadOnlyList<Step> Steps)
{
    private const string Usage = """
        Usage: AtelierDofus.Screenshots --data-dir <folder> --out <folder> <step>...

        Quote each step. A name is the label on the control or its accessible name. Add #2 for the second match.
          "page Prix"            open a page from the menu
          "press Historique"     click a button, tab, checkbox, list, menu item or column title
          "type Objet = gelano"  replace the text of a field
          "key Enter"            press a key in the field that has the focus
          "row 2"                select a row of the table
          "hover Gelano"         show the pointer over something, until the next step that is not a picture
          "scroll 100"           scroll the tallest area, in percent
          "size 900x560"         resize the window
          "theme dark"           light or dark
          "game picture.png"     let the app read a picture of the game, as if it were on screen
          "accounts Alba, Brune" list these made-up characters in Multicompte, as if their windows were open
          "focus"                write which control has the focus
          "shot name"            save name.png, the window without its title bar
          "overlay name"         save name.png, the message shown over the game
        """;

    public static Request From(string[] arguments)
    {
        var folders = new Dictionary<string, string>();
        var steps = new List<Step>();
        for (var index = 0; index < arguments.Length; index++)
        {
            if (!arguments[index].StartsWith("--", StringComparison.Ordinal)) steps.Add(Step.From(arguments[index]));
            else if (arguments[index] is "--data-dir" or "--out" && index + 1 < arguments.Length) folders[arguments[index]] = Path.GetFullPath(arguments[++index]);
            else throw new WrongUseException($"Unknown option \"{arguments[index]}\".\n\n{Usage}");
        }
        if (!folders.TryGetValue("--data-dir", out var data) || !folders.TryGetValue("--out", out var pictures) || steps.Count == 0) throw new WrongUseException(Usage);
        foreach (var folder in folders.Values)
        {
            if (FolderIdentity.IsWithin(folder, DataDirectory.Default.Path)) throw new WrongUseException($"{folder} is in your real data folder. Use a new temporary folder.");
        }
        return new(pictures, steps);
    }
}

internal sealed record Step(string Action, string Argument)
{
    public static Step From(string text)
    {
        var parts = text.Trim().Split(' ', 2);
        var step = new Step(parts[0], parts.Length > 1 ? parts[1].Trim() : "");
        return StepRunner.Problem(step) is { } problem ? throw new WrongUseException($"\"{text}\": {problem}") : step;
    }

    public override string ToString() => $"{Action} {Argument}".TrimEnd();
}

internal sealed class WrongUseException(string message) : Exception(message);

internal sealed class StepException(string message) : Exception(message);
