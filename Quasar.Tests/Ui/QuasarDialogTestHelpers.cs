using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Quasar.Ui;

namespace Quasar.Tests.Ui;

internal static class QuasarDialogTestHelpers
{
    // The synchronous Show is the call under test in these tests, so it is made from a method that does not await.
    public static IQuasarDialogReference ShowWithoutAwaiting<TDialog>(IQuasarDialogService dialogs, string? title)
        where TDialog : IComponent
    {
        // A method group is converted, not invoked, so this is the synchronous Show itself.
        Func<string?, QuasarDialogParameters?, QuasarDialogOptions?, CancellationToken, IQuasarDialogReference> show = dialogs.Show<TDialog>;
        return show(title, null, null, CancellationToken.None);
    }
}

internal sealed class ListLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Text)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception)));
}
