using System.Windows;
using System.Windows.Threading;
using AtelierDofus.App.ViewModels;

namespace AtelierDofus.App.Views;

internal static class FormFocus
{
    public static void WhenReady(FrameworkElement form, Action focus) => form.Dispatcher.InvokeAsync(focus, DispatcherPriority.Input);

    public static void Follow<T>(FrameworkElement form, Action<T, Action<FormField>> subscribe, Action<T, Action<FormField>> unsubscribe, Action<FormField> focus) where T : class
    {
        void Request(FormField field) => WhenReady(form, () => focus(field));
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
