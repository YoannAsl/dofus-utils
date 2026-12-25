using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Runtime.CompilerServices;
using AtelierDofus.App.Capture;
using AtelierDofus.App.ViewModels;
using AtelierDofus.App.Views;

namespace AtelierDofus.Screenshots;

internal sealed class PendingWork : EventListener
{
    private const string TaskEvents = "System.Threading.Tasks.TplEventSource";
    private const EventKeywords StartsAndEnds = (EventKeywords)8;
    private const string MethodPrefix = "Async: ";

    private static readonly HashSet<string> Followed = [.. typeof(App.App).Assembly.GetTypes().Where(IsPageWork).Select(type => type.Name)];

    private readonly ConcurrentDictionary<int, string> running = new();

    public string? Name => running.Values.FirstOrDefault();

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == TaskEvents) EnableEvents(source, EventLevel.Informational, StartsAndEnds);
    }

    protected override void OnEventWritten(EventWrittenEventArgs seen)
    {
        if (seen.Payload is not [int id, ..]) return;
        if (seen.EventName == "TraceOperationEnd") running.TryRemove(id, out _);
        else if (seen.EventName == "TraceOperationBegin" && seen.Payload[1] is string name && name.StartsWith(MethodPrefix, StringComparison.Ordinal) && Followed.Contains(name[MethodPrefix.Length..])) running[id] = name[MethodPrefix.Length..];
    }

    private static bool IsPageWork(Type type) =>
        type.IsAssignableTo(typeof(IAsyncStateMachine)) && (type.Namespace == typeof(ShellViewModel).Namespace || type.Namespace == typeof(MainWindow).Namespace || type.DeclaringType == typeof(CaptureCoordinator));
}
