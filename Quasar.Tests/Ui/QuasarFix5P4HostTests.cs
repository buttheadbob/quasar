using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop;
using MudBlazor.Services;
using Quasar.Client;
using Quasar.Client.Ui;
using Quasar.Client.Ui.Toasts;
using Quasar.Components.Pages;
using Quasar.Components.Shared;
using Quasar.Ui;
using Xunit;

namespace Quasar.Tests.Ui;

public sealed class QuasarFix5P4HostTests
{
    private sealed class ScriptedJs(Func<string, object?[]?, object?> answer) : IJSRuntime
    {
        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) => InvokeAsync<T>(identifier, default, args);

        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            var value = answer(identifier, args);
            return value is Exception error ? ValueTask.FromException<T>(error) : ValueTask.FromResult((T)value!);
        }
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        internal List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lines)
                Lines.Add($"{logLevel}: {formatter(state, exception)}");
        }
    }

    [Fact]
    public async Task AppearancePageOffersRetryAfterAFailedLoad()
    {
        await using var context = new QuasarBunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        int reads = 0;
        context.Services.AddLogging();
        context.Services.AddSingleton(new DashboardSdk(new ScriptedJs((name, _) => name switch
        {
            "quasarSdk.request" => ++reads == 1 ? new JSException("transport down") : new Quasar.Models.BrandingSettings(),
            "quasarSdk.darkMode" => false,
            _ => throw new NotSupportedException(name),
        })));
        using var page = context.Render<Quasar.Client.Administration.AppearancePage>();

        await page.WaitForAssertionAsync(() => Assert.Contains("transport down", page.Find("[role=alert]").TextContent, StringComparison.Ordinal), QuasarUiTestDefaults.WaitTimeout);
        Assert.True(page.Find("fieldset").HasAttribute("disabled"));

        await page.Find("[role=alert] button").ClickAsync();

        await page.WaitForAssertionAsync(() => Assert.False(page.Find("fieldset").HasAttribute("disabled")), QuasarUiTestDefaults.WaitTimeout);
        Assert.Empty(page.FindAll("[role=alert]"));
        Assert.Equal(2, reads);
    }


    [Fact]
    public async Task ClusterPageKeepsPollingAfterAResponseThatDoesNotDeserialize()
    {
        await using var context = new QuasarBunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var time = new FakeTimeProvider();
        int reads = 0;
        context.Services.AddSingleton<TimeProvider>(time);
        context.Services.AddSingleton(new DashboardSdk(new ScriptedJs((name, _) =>
        {
            if (name != "quasarSdk.readText") throw new NotSupportedException(name);
            Interlocked.Increment(ref reads);
            return string.Empty;
        })));
        context.Services.AddMudServices();

        using var page = context.Render<ClusterDetail>(parameters => parameters.Add(p => p.UniqueName, "test"));

        // The empty response is shown on the page as the error, and the page still renders.
        await page.WaitForAssertionAsync(() => Assert.NotEmpty(page.FindAll(".mud-alert")), QuasarUiTestDefaults.WaitTimeout);
        await page.WaitForAssertionAsync(() =>
        {
            time.Advance(TimeSpan.FromSeconds(5));
            Assert.True(Volatile.Read(ref reads) >= 2, "The poll must run again after the failed read.");
        }, QuasarUiTestDefaults.WaitTimeout);

        // Leaving the page waits for the poll; a poll that faulted would throw here.
        await page.Instance.DisposeAsync();
    }

    [Fact]
    public async Task DialogHostLogsAScriptFailureWhileShowing()
    {
        await using var context = new QuasarBunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var log = new RecordingLogger<QuasarDialogInstanceHost>();
        context.Services.AddLogging();
        context.Services.AddSingleton<ILogger<QuasarDialogInstanceHost>>(log);
        context.Services.AddQuasarUi();
        using var showCall = context.JSInterop.SetupVoid("quasarUi.dialogs.show", _ => true);
        showCall.SetException(new JSException("secret page text"));
        using var cut = context.Render<QuasarDialogHost>();
        var dialogs = context.Services.GetRequiredService<IQuasarDialogService>();

        var reference = await dialogs.ShowAsync<Plain>("Broken");

        Assert.True((await reference.Result.WaitAsync(QuasarUiTestDefaults.WaitTimeout, CancellationToken.None)).Canceled);
        string line = Assert.Single(log.Lines, entry => entry.StartsWith("Warning", StringComparison.Ordinal));
        Assert.Contains("JSException", line, StringComparison.Ordinal);
        Assert.DoesNotContain("secret page text", line, StringComparison.Ordinal);
    }

    public sealed class Plain : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "x");
    }

    [Fact]
    public void ADuplicateThatRequiresInteractionIsNotMergedIntoATimedToast()
    {
        using var service = new QuasarToastService(new FakeTimeProvider(), new QuasarToastHostOptions { PreventDuplicates = true });
        service.Add("Disk full", configure: options => options.Duration = TimeSpan.FromSeconds(5));

        var kept = service.Add("Disk full", configure: options => options.RequireInteraction = true);

        Assert.Equal(2, service.Snapshot.Count);
        Assert.Contains(service.Snapshot, toast => toast.Id == kept && toast.Options.RequireInteraction);
        // The same kind of repeat still merges.
        Assert.Equal(kept, service.Add("Disk full", configure: options => options.RequireInteraction = true));
        Assert.Equal(2, service.Snapshot.Count);
    }
}
