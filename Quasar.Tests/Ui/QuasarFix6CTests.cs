using System.Globalization;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Quasar.Client.Ui.Dialogs;
using Quasar.Client.Ui.Toasts;
using Quasar.Components.Shared;
using Quasar.Ui;
using Quasar.Ui.Components;
using Quasar.Ui.Testing;
using Xunit;

namespace Quasar.Tests.Ui;

/// <summary>
/// Tests of the stage-2 review fixes that concern the native controls' browser script and stylesheet, the native dialog
/// and toast host, and the recording test services. bUnit runs no browser and loads no stylesheet, so a script or
/// stylesheet fix is pinned by the text of the file (with its comments removed) and the markup the selectors rely on is
/// pinned by rendering it. Those pins prove the text is there, not that the rule or the handler wins in a browser.
/// </summary>
public sealed partial class QuasarFix6CTests
{
    [GeneratedRegex(@"\.quasar-switch input:checked \+ \.quasar-switch-track\s*\{(?<rules>[^}]*)\}", RegexOptions.None, 1000)]
    private static partial Regex CheckedSwitchRules { get; }

    [GeneratedRegex(@"\.quasar-switch input:focus-visible \+ \.quasar-switch-track\s*\{(?<rules>[^}]*)\}", RegexOptions.None, 1000)]
    private static partial Regex FocusedSwitchRules { get; }

    private sealed record Row(string Name);

    private static Row[] Rows(int count) =>
        [.. Enumerable.Range(0, count).Select(index => new Row("R" + index.ToString(CultureInfo.InvariantCulture)))];

    private static RenderFragment Columns() => builder =>
    {
        builder.OpenComponent<QuasarTableColumn<Row>>(0);
        builder.AddAttribute(1, "Property", (Expression<Func<Row, object?>>)(row => row.Name));
        builder.CloseComponent();
    };

    private static Task<string> ScriptAsync() =>
        QuasarSourceText.ReadCodeAsync("Quasar", "wwwroot", "quasar-ui.js");

    private static Task<string> StylesheetCodeAsync() =>
        QuasarSourceText.ReadCodeAsync("Quasar", "wwwroot", "quasar-ui.css");

    private static Task<string> StylesheetStrippedAsync() =>
        QuasarSourceText.ReadStrippedAsync("Quasar", "wwwroot", "quasar-ui.css");

    // ---- Stylesheet ----

    // A forced-colours rule placed before a later rule with the same selector loses; the switch's system colours therefore
    // follow the tone rules that set the same track background and focus outline.
    [Fact]
    public async Task TheForcedColoursSwitchRulesComeAfterTheToneRules()
    {
        var css = await StylesheetStrippedAsync();
        var checkedRules = CheckedSwitchRules.Matches(css);
        Assert.True(checkedRules.Count >= 3, "The checked switch rule, the tone rule and the forced-colours rule are expected.");
        Assert.Contains("--quasar-switch-color", checkedRules[^2].Groups["rules"].Value, StringComparison.Ordinal);
        Assert.Contains("background: Highlight", checkedRules[^1].Groups["rules"].Value, StringComparison.Ordinal);

        var focusRules = FocusedSwitchRules.Matches(css);
        Assert.True(focusRules.Count >= 3, "The focus rule, the tone rule and the forced-colours rule are expected.");
        Assert.Contains("outline: var(--quasar-focus-width", focusRules[^2].Groups["rules"].Value, StringComparison.Ordinal);
        Assert.Contains("outline-color: Highlight", focusRules[^1].Groups["rules"].Value, StringComparison.Ordinal);
    }

    // The stacked layout pads and borders every body row; the windowing spacer rows stand in for rows, so the table resets
    // both on them with a selector that outranks the stacked layout's "tbody tr".
    [Fact]
    public async Task TheStackedLayoutLeavesTheWindowingSpacersWithoutRowPaddingOrADivider()
    {
        var css = await StylesheetCodeAsync();
        Assert.Contains(".quasar-table tr.quasar-window-spacer { padding: 0; border: 0; }", css, StringComparison.Ordinal);
    }

    // The markup the spacer reset is for: a virtualized table in the stacked narrow layout draws its spacer rows inside the
    // stacked table itself. Without the reset, each spacer would take the row padding and divider of the stacked layout.
    [Fact]
    public async Task AStackedWindowedTableDrawsItsSpacersInsideTheStackedTable()
    {
        await using var context = new QuasarBunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarDataGrid<Row>>(p => p
            .Add(x => x.Items, Rows(200))
            .Add(x => x.Virtualize, true)
            .Add(x => x.NarrowLayout, QuasarTableNarrowLayout.Stack)
            .Add(x => x.Height, "400px")
            .Add(x => x.HeaderContent, Columns()));

        await cut.WaitForAssertionAsync(() => Assert.NotEmpty(cut.FindAll("tbody tr.quasar-window-spacer")));
        var table = cut.Find("table.quasar-table");
        Assert.Contains("quasar-table-stack-sm", table.ClassList, StringComparer.Ordinal);
        Assert.Equal(
            2,
            cut.FindAll("table.quasar-table-stack-sm tbody tr.quasar-window-spacer").Count);
    }

    // ---- Browser script ----

    // An empty mask formats nothing; the handler returns before it would put the caret at the front on every keystroke.
    [Fact]
    public async Task AnEmptyMaskLeavesTheCaretAlone()
    {
        var script = await ScriptAsync();
        Assert.Contains("if (!mask) return;", script, StringComparison.Ordinal);
    }

    // A keyboard or script click on a disclosure summary toggles even while text in the summary is selected.
    [Fact]
    public async Task AKeyboardClickOnADisclosureSummaryTogglesWithSelectedText()
    {
        var script = await ScriptAsync();
        Assert.Contains(
            "if (event.detail > 0 && !pressed && summarySelected(summary)) return;",
            script,
            StringComparison.Ordinal);
    }

    // Escape with focus on the page body closes the tooltip a click opened.
    [Fact]
    public async Task EscapeOnThePageBodyClosesAClickOpenedTooltip()
    {
        var script = await ScriptAsync();
        Assert.Contains(
            "const onPage = target === document.body || target === document.documentElement;",
            script,
            StringComparison.Ordinal);
        Assert.Contains("if (!onPage && (!target || !tip.contains(target))) continue;", script, StringComparison.Ordinal);
    }

    // The table wrapper hands focus to the cell that was active, so the table is one tab stop from outside and keeps the
    // reader's place; focus that came from inside the table is not sent back.
    [Fact]
    public async Task TheCellNavigationWrapperHandsFocusBackToTheActiveCell()
    {
        var script = await ScriptAsync();
        Assert.Contains(
            "if (!(host instanceof Element) || !host.matches('[data-quasar-cellnav]')) return;",
            script,
            StringComparison.Ordinal);
        Assert.Contains("if (active && active.isConnected && visible(active)) active.focus();", script, StringComparison.Ordinal);
    }

    // A key press that is neither left nor right arrow does not read a computed style.
    [Fact]
    public async Task TheSubmenuKeyHandlerTestsTheKeyBeforeReadingTheDirection()
    {
        var script = await ScriptAsync();
        var keyTest = script.IndexOf("if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return;", StringComparison.Ordinal);
        var direction = script.IndexOf("const rtl = getComputedStyle(target).direction === 'rtl';", StringComparison.Ordinal);
        Assert.True(keyTest >= 0, "The arrow key test is expected.");
        Assert.True(direction > keyTest, "The direction read must follow the arrow key test.");
    }

    // The three observers skip a subtree they cannot find a drawer, a tooltip or a dialog description in.
    [Fact]
    public async Task TheObserversSkipSubtreesThatCannotHoldWhatTheyLookFor()
    {
        var script = await ScriptAsync();
        Assert.Contains(
            "(node.firstElementChild !== null && node.querySelector(drawerParts) !== null)",
            script,
            StringComparison.Ordinal);
        Assert.Contains("if (node.firstElementChild !== null) for (const tip of node.querySelectorAll(anyTip))", script, StringComparison.Ordinal);
        Assert.Contains("if (mayChange) syncDescription(dialog, state);", script, StringComparison.Ordinal);
        Assert.Contains("inDescription(mutation.target)", script, StringComparison.Ordinal);
    }

    // Holding an arrow key at the last drawn row keeps one reach loop per table, and a loop stops when its table is gone.
    [Fact]
    public async Task OneReachLoopRunsPerTableAndStopsWhenTheTableLeavesThePage()
    {
        var script = await ScriptAsync();
        Assert.Contains("const pendingReach = new WeakMap();", script, StringComparison.Ordinal);
        Assert.Contains("while (host.isConnected && performance.now() < deadline) {", script, StringComparison.Ordinal);
        Assert.Contains("if (pendingReach.get(host) !== token) return;", script, StringComparison.Ordinal);
    }

    // The panel storage key is taken from quasar-configs.js when that script is loaded, so the two copies cannot drift.
    [Fact]
    public async Task TheSavedViewKeyUsesTheHostsPanelStorageKey()
    {
        var script = await ScriptAsync();
        Assert.Contains("typeof window.panelStorageKey === 'function'", script, StringComparison.Ordinal);
    }

    // A menu that is not a popover, or one that has left the page, fails the popover call without an uncaught error.
    [Fact]
    public async Task ThePopoverCallsAreGuarded()
    {
        var script = await ScriptAsync();
        Assert.Contains("try { menu.hidePopover(); } catch {", script, StringComparison.Ordinal);
        Assert.Contains("try { panel.hidePopover(); } catch {", script, StringComparison.Ordinal);
        Assert.Contains("try { panel.showPopover(); } catch {", script, StringComparison.Ordinal);
        Assert.Contains("try { if (popoverOpen(menu)) menu.hidePopover(); menu.showPopover(); } catch {", script, StringComparison.Ordinal);
    }

    // The table reports only the sizes that changed, and every drawn item again after it dropped its sizes. The list box,
    // which passes no flag, keeps the full report.
    [Fact]
    public async Task TheWindowMeasureReportsOnlyChangedSizes()
    {
        var script = await ScriptAsync();
        Assert.Contains(
            "if (changedOnly && reported !== undefined && Math.abs(reported - size) < 0.5) return;",
            script,
            StringComparison.Ordinal);
        Assert.Contains("if (tracksSizes && !changedOnly) watcher.sizes.clear();", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWindowedTableAsksForEveryDrawnSizeAfterItDroppedThem()
    {
        await using var context = new QuasarBunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarDataGrid<Row>>(p => p
            .Add(x => x.Items, Rows(200))
            .Add(x => x.Virtualize, true)
            .Add(x => x.Height, "400px")
            .Add(x => x.HeaderContent, Columns()));

        await cut.WaitForAssertionAsync(() =>
            Assert.Contains(context.JSInterop.Invocations, call => call.Identifier == "quasarUi.windows.measure"));

        // The first draw has the default estimate, so no size was dropped and only changed sizes are asked for.
        var first = context.JSInterop.Invocations.Last(call => call.Identifier == "quasarUi.windows.measure");
        Assert.True(first.Arguments[2] is true);

        // A new row height resets the window, which forgets every measured size: the next measure must report them all.
        cut.Render(p => p.Add(x => x.RowHeight, 70));
        await cut.WaitForAssertionAsync(() =>
            Assert.True(context.JSInterop.Invocations
                .Where(call => call.Identifier == "quasarUi.windows.measure")
                .Skip(1)
                .Any()));
        var afterReset = context.JSInterop.Invocations.Last(call => call.Identifier == "quasarUi.windows.measure");
        Assert.True(afterReset.Arguments[2] is false);

        // The reset lasts for one report.
        cut.Render(p => p.Add(x => x.Height, "420px"));
        await cut.WaitForAssertionAsync(() =>
            Assert.True(context.JSInterop.Invocations
                .Where(call => call.Identifier == "quasarUi.windows.measure")
                .Skip(2)
                .Any()));
        var afterReport = context.JSInterop.Invocations.Last(call => call.Identifier == "quasarUi.windows.measure");
        Assert.True(afterReport.Arguments[2] is true);
    }

    // ---- Native dialog and toast host ----

    // A dialog whose close was requested before the service is disposed completes with the recorded choice, as it does when
    // the last host unmounts.
    [Fact]
    public async Task DisposingTheDialogServiceKeepsARecordedChoice()
    {
        var service = new QuasarDialogService();
        service.HostMounted();
        var reference = await service.ShowAsync<DialogBody>();
        var entry = Assert.Single(service.Entries);

        entry.Instance.Close(QuasarDialogResult.Ok("chosen"));
        service.Dispose();

        var result = await reference.Result.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(result.Canceled);
        Assert.Equal("chosen", result.Data);
    }

    // A blank close label would leave the icon-only button without a name, so it falls back to the default label.
    [Fact]
    public async Task ABlankCloseLabelFallsBackToTheDefaultAccessibleName()
    {
        await using var context = CreateHostContext();
        using var cut = context.Render<QuasarDialogHost>();
        var dialogs = context.Services.GetRequiredService<IQuasarDialogService>();

        await cut.InvokeAsync(() => dialogs.ShowAsync<DialogBody>("Title", options: new QuasarDialogOptions
        {
            CloseButton = true,
            CloseLabel = " ",
        }));

        await cut.WaitForAssertionAsync(() => Assert.Single(cut.FindAll("button.quasar-dialog-corner-close")));
        Assert.Equal("Close dialog", cut.Find("button.quasar-dialog-corner-close").GetAttribute("aria-label"));
    }

    // The severity class is the lower-case severity name, for every severity, as the accent classes in the stylesheet expect.
    [Theory]
    [InlineData(QuasarSeverity.Normal, "quasar-toast-normal")]
    [InlineData(QuasarSeverity.Info, "quasar-toast-info")]
    [InlineData(QuasarSeverity.Success, "quasar-toast-success")]
    [InlineData(QuasarSeverity.Warning, "quasar-toast-warning")]
    [InlineData(QuasarSeverity.Error, "quasar-toast-error")]
    public async Task AToastCarriesItsSeverityClass(QuasarSeverity severity, string expectedClass)
    {
        await using var context = CreateHostContext();
        using var cut = context.Render<QuasarToastHost>();
        var toasts = context.Services.GetRequiredService<IQuasarToastService>();

        toasts.Add("Message", severity, options => options.Duration = TimeSpan.FromMinutes(1));

        await cut.WaitForAssertionAsync(() => Assert.Single(cut.FindAll(".quasar-toast")));
        Assert.Contains(expectedClass, cut.Find(".quasar-toast").ClassList, StringComparer.Ordinal);
    }

    // The dialog's style string is what the options and the width produce, before and after another render of the host.
    [Fact]
    public async Task TheDialogStyleStringKeepsItsValueAcrossRenders()
    {
        await using var context = CreateHostContext();
        using var cut = context.Render<QuasarDialogHost>();
        var dialogs = context.Services.GetRequiredService<IQuasarDialogService>();

        await cut.InvokeAsync(() => dialogs.ShowAsync<DialogBody>("Style", options: new QuasarDialogOptions
        {
            MaxWidth = QuasarDialogWidth.Large,
            Style = "--quasar-dialog-radius:12px;",
        }));

        await cut.WaitForAssertionAsync(() => Assert.Single(cut.FindAll("dialog")));
        Assert.Equal(
            "--quasar-dialog-max-width:1280px;--quasar-dialog-radius:12px;",
            cut.Find("dialog").GetAttribute("style"));

        cut.Render();
        Assert.Equal(
            "--quasar-dialog-max-width:1280px;--quasar-dialog-radius:12px;",
            cut.Find("dialog").GetAttribute("style"));
    }

    // A recorded message box answers No even when the box has no No button; the permissive answer is documented.
    [Fact]
    public async Task ARecordedMessageBoxAnswersNoWithoutANoButton()
    {
        var dialogs = new QuasarRecordingDialogService { MessageBoxAnswer = false };

        Assert.False(await dialogs.ShowMessageBoxAsync("Title", "Message", "OK"));
        Assert.Null(dialogs.Shown[0].NoText);
    }

    // ---- Toast focus and eviction ----

    // Dismissing a toast that holds focus asks the script to give focus back to the element that raised it.
    [Fact]
    public async Task DismissingAFocusedToastGivesFocusBackToTheElementThatRaisedIt()
    {
        await using var context = CreateHostContext();
        var toasts = context.Services.GetRequiredService<IQuasarToastService>();
        toasts.Add("Saved", QuasarSeverity.Success, options => options.Duration = TimeSpan.Zero);
        var toast = Assert.Single(toasts.Snapshot);

        using var cut = context.Render<QuasarToastItem>(parameters => parameters.Add(p => p.Toast, toast));
        await cut.InvokeAsync(() => cut.Find(".quasar-toast").FocusInAsync(new FocusEventArgs()));
        await cut.Find("button.quasar-toast-close").ClickAsync();

        await cut.WaitForAssertionAsync(() =>
            Assert.Contains(context.JSInterop.Invocations, call => call.Identifier == "quasarUi.toastRestoreFocus"));
        Assert.Empty(toasts.Snapshot);
    }

    // Using the action of a toast that holds focus restores focus the same way, before the action runs.
    [Fact]
    public async Task UsingAFocusedToastActionGivesFocusBackToTheElementThatRaisedIt()
    {
        await using var context = CreateHostContext();
        var toasts = context.Services.GetRequiredService<IQuasarToastService>();
        var ran = false;
        toasts.Add("Undone?", QuasarSeverity.Normal, options =>
        {
            options.Duration = TimeSpan.Zero;
            options.ActionText = "Undo";
            options.OnAction = () =>
            {
                ran = true;
                return Task.CompletedTask;
            };
        });
        var toast = Assert.Single(toasts.Snapshot);

        using var cut = context.Render<QuasarToastItem>(parameters => parameters.Add(p => p.Toast, toast));
        await cut.InvokeAsync(() => cut.Find(".quasar-toast").FocusInAsync(new FocusEventArgs()));
        await cut.Find("button.quasar-toast-action").ClickAsync();

        await cut.WaitForAssertionAsync(() => Assert.True(ran));
        Assert.Contains(context.JSInterop.Invocations, call => call.Identifier == "quasarUi.toastRestoreFocus");
        Assert.Empty(toasts.Snapshot);
    }

    // The script remembers the opener when the toast is drawn and falls back to the page body when it is gone.
    [Fact]
    public async Task TheToastScriptRemembersTheOpenerAndFallsBackToTheBody()
    {
        var script = await ScriptAsync();
        Assert.Contains("window.quasarUi.toastRestoreFocus = (toast) => {", script, StringComparison.Ordinal);
        Assert.Contains(
            "if (opener instanceof Element && opener.isConnected && typeof opener.focus === 'function')",
            script,
            StringComparison.Ordinal);
        Assert.Contains("document.activeElement.blur();", script, StringComparison.Ordinal);
        Assert.Contains("node.matches('.quasar-toast')", script, StringComparison.Ordinal);
    }

    // The full stack evicts an interaction-required toast only when every toast requires interaction.
    [Fact]
    public void TheOldestToastThatDoesNotRequireInteractionIsEvictedFirst()
    {
        using var service = new QuasarToastService(TimeProvider.System, new QuasarToastHostOptions { MaxVisibleToasts = 2 });
        service.Add("keep me", QuasarSeverity.Error, options =>
        {
            options.RequireInteraction = true;
            options.Duration = TimeSpan.Zero;
        });
        service.Add("routine one", QuasarSeverity.Normal, options => options.Duration = TimeSpan.Zero);
        service.Add("routine two", QuasarSeverity.Normal, options => options.Duration = TimeSpan.Zero);

        Assert.Equal(["keep me", "routine two"], service.Snapshot.Select(toast => toast.Message), StringComparer.Ordinal);
    }

    [Fact]
    public void AnInteractionRequiredToastIsEvictedOnlyWhenEveryToastRequiresIt()
    {
        using var service = new QuasarToastService(TimeProvider.System, new QuasarToastHostOptions { MaxVisibleToasts = 2 });
        foreach (var message in new[] { "one", "two", "three" })
        {
            service.Add(message, QuasarSeverity.Warning, options =>
            {
                options.RequireInteraction = true;
                options.Duration = TimeSpan.Zero;
            });
        }

        Assert.Equal(["two", "three"], service.Snapshot.Select(toast => toast.Message), StringComparer.Ordinal);
    }

    private static QuasarBunitContext CreateHostContext()
    {
        var context = new QuasarBunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLogging();
        return context;
    }

    public sealed class DialogBody : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "p");
            builder.AddContent(1, "Body");
            builder.CloseElement();
        }
    }
}
