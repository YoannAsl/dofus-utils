using System.Windows;
using System.Windows.Threading;

namespace AtelierDofus.Tests;

internal static class AppThread
{
    private static readonly Lazy<Dispatcher> Dispatcher = new(Start);

    public static void Run(Action action) => Dispatcher.Value.Invoke(action);

    public static void LetBindingsUpdate() => Dispatcher.Value.Invoke(() => { }, DispatcherPriority.ContextIdle);

    private static Dispatcher Start()
    {
        var started = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            try
            {
                var app = new Application
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown,
                    Resources = (ResourceDictionary)Application.LoadComponent(new Uri("/AtelierDofus;component/Views/Shared.xaml", UriKind.Relative)),
                };
                started.SetResult(app.Dispatcher);
            }
            catch (Exception error)
            {
                started.SetException(error);
                return;
            }
            System.Windows.Threading.Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return started.Task.GetAwaiter().GetResult();
    }
}
