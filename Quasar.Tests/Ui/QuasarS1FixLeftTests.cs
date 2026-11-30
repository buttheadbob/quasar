using System.Text.RegularExpressions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quasar.Client.Ui.Dialogs;
using Quasar.Ui;
using Quasar.Ui.Components;
using Xunit;

namespace Quasar.Tests.Ui;

// Further regression tests for the kit.
public sealed partial class QuasarS1FixLeftTests
{
    private sealed class Row
    {
        public string Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;
    }

    // ---- the reorder script finds the dragged item only from a grip ----

    // A script pin: it proves the grip check is written, not that a drag in a browser uses it. The browser harness moves rows
    // with their buttons; dragging by the grip is not exercised there.
    [Fact]
    public async Task TheReorderScriptPinsTheGripCheckBeforeItLooksForTheItem()
    {
        var script = await QuasarSourceText.ReadCodeAsync("Quasar", "wwwroot", "quasar-ui.js");

        Assert.Contains("const fromGrip = !!target && !!target.closest('.quasar-table-grip, .quasar-reorder-handle');", script, StringComparison.Ordinal);
        Assert.Contains("const item = fromGrip ? target.closest('[data-quasar-reorder-item]') : null;", script, StringComparison.Ordinal);
    }

    // ---- every browser call of the kit's controls carries a cancellation token ----

    // A call on the JavaScript runtime (a member named js or jsruntime, in any case), whatever its first argument is (a
    // literal or a name), with a generic result that may itself be generic: the cancellation token must be the next
    // argument, and a call with no further argument has none.
    internal static Regex UncancelledBrowserCall => UncancelledBrowserCallPattern;

    [GeneratedRegex(
        @"\b_?(?:js|jsruntime)\.Invoke(?:Void)?Async(?:<(?:[^<>]|<(?:[^<>]|<[^<>]*>)*>)*>)?\(\s*(?:""[^""]*""|[A-Za-z_][\w.]*)\s*(?:\)|,(?>\s*)(?!CancellationToken))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 10000)]
    private static partial Regex UncancelledBrowserCallPattern { get; }

    [Fact]
    public void EveryBrowserCallInTheKitCarriesACancellationToken()
    {
        var root = QuasarSourceText.RepositoryPath("Quasar.Ui.Abstractions");
        var call = UncancelledBrowserCall;
        var separator = Path.DirectorySeparatorChar;
        var missing = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(path => (path.EndsWith(".razor", StringComparison.Ordinal) || path.EndsWith(".cs", StringComparison.Ordinal))
                && !path.Contains(separator + "obj" + separator, StringComparison.Ordinal)
                && !path.Contains(separator + "bin" + separator, StringComparison.Ordinal)))
        {
            if (call.IsMatch(File.ReadAllText(file)))
                missing.Add(Path.GetRelativePath(root, file));
        }

        Assert.Empty(missing);
    }

    // The scan above finds the runtime by the member's name, so a member under another name would be a blind spot. This
    // test fails when such a member appears, instead of the scan silently skipping its calls.
    [GeneratedRegex(
        @"\bIJSRuntime\s+(?<name>[A-Za-z_][\w]*)",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 10000)]
    private static partial Regex JavaScriptRuntimeMember { get; }

    [Fact]
    public void EveryJavaScriptRuntimeMemberIsNamedSoTheCancellationScanSeesIt()
    {
        var member = JavaScriptRuntimeMember;
        var root = QuasarSourceText.RepositoryPath("Quasar.Ui.Abstractions");
        var separator = Path.DirectorySeparatorChar;
        var wronglyNamed = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(path => (path.EndsWith(".razor", StringComparison.Ordinal) || path.EndsWith(".cs", StringComparison.Ordinal))
                && !path.Contains(separator + "obj" + separator, StringComparison.Ordinal)
                && !path.Contains(separator + "bin" + separator, StringComparison.Ordinal)))
        {
            foreach (Match match in member.Matches(File.ReadAllText(file)))
            {
                var name = match.Groups["name"].Value;
                if (!string.Equals(name, "js", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(name, "jsruntime", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(name, "_js", StringComparison.OrdinalIgnoreCase))
                    wronglyNamed.Add(Path.GetRelativePath(root, file) + ": " + name);
            }
        }

        // The sample shows the search finds a member, so an empty list means every member is named well rather than that
        // nothing was read.
        Assert.Equal("runtime", member.Match("private readonly IJSRuntime runtime;").Groups["name"].Value);
        Assert.Empty(wronglyNamed);
    }

    // ---- the dialog service has no entry without a mounted host ----

    [Fact]
    public async Task ACancelledTokenRecordsACancelAndTheHostFinishesIt()
    {
        using var service = new QuasarDialogService();
        service.HostMounted();
        using var source = new CancellationTokenSource();
        var reference = await service.ShowAsync<QuasarMessageBoxDialog>("T", cancellationToken: source.Token);

        await source.CancelAsync();
        Assert.False(reference.Result.IsCompleted);
        var entry = Assert.Single(service.Entries);
        Assert.True(entry.CloseRequested);
        service.FinishClose(entry.Id);

        Assert.True((await reference.Result.WaitAsync(QuasarUiTestDefaults.WaitTimeout, TimeProvider.System, CancellationToken.None)).Canceled);
        Assert.Empty(service.Entries);
    }

    [Fact]
    public async Task ARecordedChoiceWinsOverALaterCancelledToken()
    {
        using var service = new QuasarDialogService();
        service.HostMounted();
        using var source = new CancellationTokenSource();
        var reference = await service.ShowAsync<QuasarMessageBoxDialog>("T", cancellationToken: source.Token);
        var entry = Assert.Single(service.Entries);

        service.RequestClose(entry, QuasarDialogResult.Ok(true));
        await source.CancelAsync();
        service.FinishClose(entry.Id);

        var result = await reference.Result.WaitAsync(QuasarUiTestDefaults.WaitTimeout, TimeProvider.System, CancellationToken.None);
        Assert.False(result.Canceled);
    }

    [Fact]
    public async Task TheLastHostLeavingCompletesTheOpenDialogAsCancelled()
    {
        using var service = new QuasarDialogService();
        service.HostMounted();
        var reference = await service.ShowAsync<QuasarMessageBoxDialog>("T");

        service.HostUnmounted();

        Assert.True((await reference.Result.WaitAsync(QuasarUiTestDefaults.WaitTimeout, TimeProvider.System, CancellationToken.None)).Canceled);
        Assert.Empty(service.Entries);
    }

    // ---- a refused link address is written to the log ----

    private static (BunitContext Context, QuasarLogCapture Log) Logged()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var capture = new QuasarLogCapture();
        context.Services.GetRequiredService<ILoggerFactory>().AddProvider(capture);
        return (context, capture);
    }

    private static int RefusalLines(QuasarLogCapture log) =>
        log.Entries.Count(line => line.Level == LogLevel.Warning && line.Message.Contains("is not an address the kit", StringComparison.Ordinal));

    [Fact]
    public void AButtonWithARefusedAddressWritesOneWarningAndNoAddress()
    {
        var (context, log) = Logged();
        using var _ = context;

        using var cut = context.Render<QuasarButton>(p => p.Add(x => x.Href, "javascript:alert(secret-1)"));
        cut.Render(p => p.Add(x => x.Disabled, true));

        Assert.Equal(1, RefusalLines(log));
        Assert.DoesNotContain(log.Entries, line => line.Message.Contains("secret-1", StringComparison.Ordinal));
        Assert.Null(cut.Find("a").GetAttribute("href"));
    }

    [Fact]
    public void ASafeAddressWritesNoWarning()
    {
        var (context, log) = Logged();
        using var _ = context;

        using var button = context.Render<QuasarButton>(p => p.Add(x => x.Href, "/servers"));
        using var iconButton = context.Render<QuasarIconButton>(p => p.Add(x => x.Href, "https://example.org").Add(x => x.Label, "Go").Add(x => x.Icon, QuasarIcons.Close));
        using var listItem = context.Render<QuasarListItem>(p => p.Add(x => x.Href, "mailto:a@b.c"));
        using var breadcrumbs = context.Render<QuasarBreadcrumbs>(p => p.Add(x => x.Trail, new[] { new QuasarBreadcrumbItem("A", "/a"), new QuasarBreadcrumbItem("B") }));
        using var avatar = context.Render<QuasarAvatar>(p => p.Add(x => x.Name, "Ann").Add(x => x.ImageUrl, "/a.png"));

        Assert.Equal(0, log.Entries.Count(line => line.Level == LogLevel.Warning));
    }

    [Fact]
    public void EachInstanceWithARefusedAddressWritesItsOwnWarningOnce()
    {
        var (context, log) = Logged();
        using var _ = context;

        using var first = context.Render<QuasarButton>(p => p.Add(x => x.Href, "javascript:one"));
        using var second = context.Render<QuasarButton>(p => p.Add(x => x.Href, "javascript:one"));
        first.Render(p => p.Add(x => x.Href, "javascript:one").Add(x => x.Disabled, true));
        using var firstItem = context.Render<QuasarListItem>(p => p.Add(x => x.Href, "javascript:one"));
        using var secondItem = context.Render<QuasarListItem>(p => p.Add(x => x.Href, "javascript:one"));
        using var firstAvatar = context.Render<QuasarAvatar>(p => p.Add(x => x.Name, "Ann").Add(x => x.ImageUrl, "javascript:one"));
        using var secondAvatar = context.Render<QuasarAvatar>(p => p.Add(x => x.Name, "Bob").Add(x => x.ImageUrl, "javascript:one"));

        Assert.Equal(2, log.Entries.Count(line => line.Category == "QuasarButton" && line.Message.Contains("Href is not an address", StringComparison.Ordinal)));
        Assert.Equal(2, log.Entries.Count(line => line.Category == "QuasarListItem" && line.Message.Contains("Href is not an address", StringComparison.Ordinal)));
        Assert.Equal(2, log.Entries.Count(line => line.Category == "QuasarAvatar" && line.Message.Contains("ImageUrl is not an address", StringComparison.Ordinal)));
    }

    [Fact]
    public void AnIconButtonAListItemABreadcrumbTrailAndAnAvatarWriteAWarningForARefusedAddress()
    {
        var (context, log) = Logged();
        using var _ = context;

        using var iconButton = context.Render<QuasarIconButton>(p => p.Add(x => x.Href, "javascript:x").Add(x => x.Label, "Go").Add(x => x.Icon, QuasarIcons.Close));
        using var listItem = context.Render<QuasarListItem>(p => p.Add(x => x.Href, "javascript:x"));
        using var trail = context.Render<QuasarBreadcrumbs>(p => p.Add(x => x.Trail, new[] { new QuasarBreadcrumbItem("A", "javascript:x"), new QuasarBreadcrumbItem("B") }));
        using var avatar = context.Render<QuasarAvatar>(p => p.Add(x => x.Name, "Ann").Add(x => x.ImageUrl, "javascript:x"));

        Assert.Equal(1, log.Entries.Count(line => line.Category == "QuasarIconButton" && line.Message.Contains("Href is not an address", StringComparison.Ordinal)));
        Assert.Equal(1, log.Entries.Count(line => line.Category == "QuasarListItem" && line.Message.Contains("Href is not an address", StringComparison.Ordinal)));
        Assert.Equal(1, log.Entries.Count(line => line.Category == "QuasarBreadcrumbs" && line.Message.Contains("Href is not an address", StringComparison.Ordinal)));
        Assert.Equal(1, log.Entries.Count(line => line.Category == "QuasarAvatar" && line.Message.Contains("ImageUrl is not an address", StringComparison.Ordinal)));
        Assert.Empty(trail.FindAll("a"));
    }

    // ---- QuasarStableRows.Reuse given the same row objects again ----

    [Fact]
    public void TheSameRowObjectsGivenAgainGiveBackTheInstancesTheCallerHolds()
    {
        var rows = new QuasarStableRows<Row>(row => row.Id);
        var given = new[] { new Row { Id = "a", Name = "A" }, new Row { Id = "b", Name = "B" } };
        var first = rows.Reuse(given);

        // The caller edits a row it holds (a result instance) and reads the same list again: the same instance, edit visible.
        first[0].Name = "edited";
        var again = rows.Reuse(given);

        Assert.Same(first[0], again[0]);
        Assert.Same(first[1], again[1]);
        Assert.Equal("edited", again[0].Name);
    }

    [Fact]
    public void ANewListOfFreshCopiesStillReplacesAnEditedInstance()
    {
        var rows = new QuasarStableRows<Row>(row => row.Id);
        var first = rows.Reuse([new() { Id = "a", Name = "A" }]);
        first[0].Name = "edited";

        var second = rows.Reuse([new() { Id = "a", Name = "A" }]);

        Assert.Equal("A", second[0].Name);
    }
}
