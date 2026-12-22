using System.Windows;
using System.Windows.Threading;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

internal static class FormFocus
{
    private const double LeastShown = 160;

    public static void WhenReady(FrameworkElement form, Action focus) => form.Dispatcher.InvokeAsync(focus, DispatcherPriority.Input);

    public static void ShowTopOf(FrameworkElement part) => part.BringIntoView(new(0, 0, part.ActualWidth, Math.Min(part.ActualHeight, LeastShown)));

    public static void Follow<T, TRequest>(FrameworkElement form, Action<T, Action<TRequest>> subscribe, Action<T, Action<TRequest>> unsubscribe, Action<TRequest> answer) where T : class
    {
        void Request(TRequest request) => WhenReady(form, () => answer(request));
        T? followed = null;
        form.Loaded += (_, _) =>
        {
            if (followed is not null || form.DataContext is not T model) return;
            followed = model;
            subscribe(model, Request);
        };
        form.Unloaded += (_, _) =>
        {
            if (followed is not null) unsubscribe(followed, Request);
            followed = null;
        };
    }
}
