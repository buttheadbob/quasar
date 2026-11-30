using System.Globalization;
using System.Linq.Expressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Quasar.Client.Ui.Dialogs;
using Quasar.Components.Shared;
using Quasar.Ui;
using Quasar.Ui.Components;
using Xunit;

namespace Quasar.Tests.Ui;

/// <summary>
/// Tests of the stage-2 follow-up fixes that needed the page script or the native dialog host: the height a window believes,
/// the keys a tab bar and a movable column heading send to the server, and the message box's single close button. bUnit runs
/// no browser, so a script fix is pinned by the text of the file and by the markup it acts on; the column move itself is an
/// event the script raises, which a test can raise too.
/// </summary>
public sealed class QuasarFix6DTests
{
    private sealed record Row(string Name, int Load);

    private sealed record Server(string Name, int Load, decimal Price);

    private static Row[] Rows(int count) =>
        [.. Enumerable.Range(0, count).Select(index =>
            new Row("R" + index.ToString(CultureInfo.InvariantCulture), index))];

    private static Server[] Servers(int count) =>
        [.. Enumerable.Range(0, count).Select(index =>
            new Server("S" + index.ToString(CultureInfo.InvariantCulture), index, index))];

    private static RenderFragment NameAndLoad() => builder =>
    {
        builder.OpenComponent<QuasarTableColumn<Row>>(0);
        builder.AddAttribute(1, "Property", (Expression<Func<Row, object?>>)(row => row.Name));
        builder.CloseComponent();
        builder.OpenComponent<QuasarTableColumn<Row>>(2);
        builder.AddAttribute(3, "Property", (Expression<Func<Row, object?>>)(row => row.Load));
        builder.CloseComponent();
    };

    private static RenderFragment ServerColumns() => builder =>
    {
        builder.OpenComponent<QuasarTableColumn<Server>>(0);
        builder.AddAttribute(1, "Property", (Expression<Func<Server, object?>>)(server => server.Load));
        builder.CloseComponent();
        builder.OpenComponent<QuasarTableColumn<Server>>(2);
        builder.AddAttribute(3, "Property", (Expression<Func<Server, object?>>)(server => server.Price));
        builder.CloseComponent();
    };

    private static RenderFragment Text(string text) => builder => builder.AddContent(0, text);

    private static string[] Headings(IRenderedComponent<QuasarDataGrid<Row>> cut) =>
        [.. cut.FindAll("thead th").Select(heading => heading.TextContent.Trim()).Where(text => text.Length > 0)];

    private static BunitContext Context()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context;
    }

    private static QuasarBunitContext HostContext()
    {
        var context = new QuasarBunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLogging();
        return context;
    }

    private static Task<string> ScriptAsync() =>
        QuasarSourceText.ReadCodeAsync("Quasar", "wwwroot", "quasar-ui.js");

    private static QuasarWindowState Window(int count, double estimate)
    {
        var state = new QuasarWindowState();
        state.Reset(count, estimate);
        return state;
    }

    // ---- The height a window believes ----

    // A view taller than the old 8000-pixel cap draws the rows that fill it, so the lower part of a tall box is not blank.
    [Fact]
    public void AViewTallerThanTheOldCapDrawsTheRowsThatFillIt()
    {
        var state = Window(1000, 40);

        Assert.True(state.Update(0, 9000, 6));

        Assert.Equal(231, state.Last);
        Assert.True(
            state.OffsetOf(state.Last + 1) >= 9000,
            $"the drawn rows cover {state.OffsetOf(state.Last + 1).ToString(CultureInfo.InvariantCulture)} of the 9000 pixels of the view");
    }

    // A container with no height of its own reports the height of the whole list. A list short enough to fit in one draw is
    // then drawn whole, not cut at a cap with blank space under the drawn rows.
    [Fact]
    public void AViewAsTallAsTheListDrawsEveryRowItHolds()
    {
        var state = Window(400, 40);

        Assert.True(state.Update(0, 400 * 40, 6));

        Assert.Equal(399, state.Last);
        Assert.Equal(0, state.After);
    }

    // A stale or forged size is still cut to the list, and the rows drawn at once stay bounded, so believing a tall view
    // cannot draw a whole long list.
    [Fact]
    public void AStaleSizeIsCutToTheListAndTheRowsDrawnStayBounded()
    {
        var state = Window(2000, 40);

        state.Update(0, 1_000_000_000, 6);

        Assert.Equal(2000 * 40, state.Viewport);
        Assert.Equal(0, state.First);
        Assert.Equal(499, state.Last);
    }

    // ---- Keys of a movable column heading ----

    // The heading carries no key handler, so a key typed in its filter box or pressed on its sort button has no route to the
    // server; it listens for the move event the page script raises, on the axis the headings run on.
    [Fact]
    public void AMovableHeadingCarriesTheMoveEventsAndNoKeyHandler()
    {
        using var context = Context();
        using var cut = context.Render<QuasarDataGrid<Row>>(p => p
            .Add(x => x.Items, Rows(3))
            .Add(x => x.HeaderContent, NameAndLoad()));

        var heading = cut.FindAll("thead th")[0];

        Assert.DoesNotContain("blazor:onkeydown", heading.OuterHtml, StringComparison.Ordinal);
        Assert.Contains("blazor:onquasarmovecolumnleft", heading.OuterHtml, StringComparison.Ordinal);
        Assert.Contains("blazor:onquasarmovecolumnright", heading.OuterHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("onquasarmovecolumnup", heading.OuterHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("onquasarmovecolumndown", heading.OuterHtml, StringComparison.Ordinal);
    }

    // The move event the script raises for Alt and the right arrow moves the column one place later.
    [Fact]
    public async Task TheMoveEventMovesTheColumn()
    {
        await using var context = Context();
        using var cut = context.Render<QuasarDataGrid<Row>>(p => p
            .Add(x => x.Items, Rows(3))
            .Add(x => x.HeaderContent, NameAndLoad()));
        await cut.WaitForAssertionAsync(() => Assert.Equal(["Name", "Load"], Headings(cut)));

        await cut.FindAll("thead th")[0].TriggerEventAsync("onquasarmovecolumnright", EventArgs.Empty);

        Assert.Equal(["Load", "Name"], Headings(cut));
    }

    // A heading that cannot move registers nothing, so no key and no move event reaches the server from it.
    [Fact]
    public void AHeadingThatCannotMoveCarriesNoMoveEvents()
    {
        using var context = Context();
        using var cut = context.Render<QuasarDataGrid<Row>>(p => p
            .Add(x => x.Items, Rows(3))
            .Add(x => x.Reorderable, false)
            .Add(x => x.HeaderContent, NameAndLoad()));

        var heading = cut.FindAll("thead th")[0];

        Assert.DoesNotContain("onquasarmovecolumn", heading.OuterHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("blazor:onkeydown", heading.OuterHtml, StringComparison.Ordinal);
    }

    // A grid whose headings hold filter boxes still registers no key handler, so typing in a box sends no key to the server.
    [Fact]
    public void AFilteredGridRegistersNoKeyHandlerForItsHeadings()
    {
        using var context = Context();
        using var cut = context.Render<QuasarDataGrid<Row>>(p => p
            .Add(x => x.Items, Rows(3))
            .Add(x => x.ShowFilters, true)
            .Add(x => x.HeaderContent, NameAndLoad()));

        Assert.NotEmpty(cut.FindAll("thead input.quasar-table-filter"));
        Assert.DoesNotContain("blazor:onkeydown", cut.Markup, StringComparison.Ordinal);
    }

    // A field of a compare table runs down the rows, so its heading listens for the two vertical move events only.
    [Fact]
    public async Task AFieldOfACompareTableCarriesTheVerticalMoveEventsOnly()
    {
        await using var context = Context();
        using var cut = context.Render<QuasarCompareTable<Server>>(p => p
            .Add(x => x.Items, Servers(3))
            .Add(x => x.RowLabel, (Func<Server, string>)(server => server.Name))
            .Add(x => x.HeaderContent, ServerColumns()));
        await cut.WaitForAssertionAsync(() => Assert.Equal(2, cut.FindAll("tbody th[scope=row]").Count));

        var heading = cut.FindAll("tbody th[scope=row]")[0];

        Assert.Contains("blazor:onquasarmovecolumnup", heading.OuterHtml, StringComparison.Ordinal);
        Assert.Contains("blazor:onquasarmovecolumndown", heading.OuterHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("onquasarmovecolumnleft", heading.OuterHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("blazor:onkeydown", heading.OuterHtml, StringComparison.Ordinal);
    }

    // The script raises the move event and takes the browser's Alt and arrow, and a key typed in a box inside the heading
    // keeps its own meaning and is not sent on.
    [Fact]
    public async Task TheScriptRaisesTheColumnMoveEventAndKeepsBoxKeysAway()
    {
        var script = await ScriptAsync();
        var start = script.IndexOf("installColumnMoveKeys", StringComparison.Ordinal);
        Assert.True(start > 0);
        var block = script[start..Math.Min(script.Length, start + 1400)];

        Assert.Contains("new CustomEvent('quasarmovecolumn' + name", block, StringComparison.Ordinal);
        Assert.Contains("bubbles: true", block, StringComparison.Ordinal);
        Assert.Contains("if (!event.altKey || !arrows.has(event.key)", block, StringComparison.Ordinal);
        Assert.Contains("event.preventDefault()", block, StringComparison.Ordinal);
        Assert.Contains("input, select, textarea", block, StringComparison.Ordinal);
        Assert.Contains("event.stopPropagation()", block, StringComparison.Ordinal);
        Assert.DoesNotContain("onkeydown", block, StringComparison.Ordinal);
    }

    // ---- Keys of the tab bar ----

    // The tab bar keeps its own key handler (the arrows need it); the script keeps the keys the bar does not use away from
    // the component, in the capture phase, before its handler can send them to the server.
    [Fact]
    public async Task TheTabListKeepsItsKeyHandlerAndTheScriptFiltersTheOtherKeys()
    {
        await using var context = Context();
        using var cut = context.Render<QuasarTabs>(p => p.Add(x => x.Tabs, new QuasarTabItem[]
        {
            new("a", "A", Text("A")),
            new("b", "B", Text("B")),
        }));

        Assert.Contains("blazor:onkeydown", cut.Find("[role=tablist]").OuterHtml, StringComparison.Ordinal);

        var script = await ScriptAsync();
        var start = script.IndexOf("const tabOwnKeys", StringComparison.Ordinal);
        Assert.True(start > 0);
        var block = script[start..Math.Min(script.Length, start + 900)];

        Assert.Contains("'.quasar-tablist'", block, StringComparison.Ordinal);
        Assert.Contains("event.stopPropagation()", block, StringComparison.Ordinal);
        Assert.Contains("}, true);", block, StringComparison.Ordinal);
        Assert.Contains("event.key === 'Escape'", block, StringComparison.Ordinal);
        Assert.Contains("(tabOwnKeys.has(event.key) && plainKey(event))", block, StringComparison.Ordinal);
        Assert.Contains("'Home', 'End', 'Delete'", block, StringComparison.Ordinal);
    }

    // ---- The message box and its close button ----

    // A message box draws its own header close button, so the host adds no corner one, even when the caller asked for a close
    // button: one control with one name.
    [Fact]
    public async Task AMessageBoxWithACloseButtonDrawsOneCloseButton()
    {
        await using var context = HostContext();
        var cut = context.Render<QuasarDialogHost>();
        try
        {
            var dialogs = context.Services.GetRequiredService<IQuasarDialogService>();

            var pending = ShowMessageBox(cut, dialogs);

            await cut.WaitForAssertionAsync(() => Assert.Single(cut.FindAll("dialog")));

            var close = Assert.Single(cut.FindAll("dialog button.quasar-dialog-close"));
            Assert.Equal("Close dialog", close.GetAttribute("aria-label"));
            Assert.Empty(cut.FindAll("button.quasar-dialog-corner-close"));
            Assert.Single(cut.FindAll("dialog button[aria-label='Close dialog'], dialog button[aria-label='Dismiss']"));

            // The native close event completes the caller's task; bUnit has no browser event loop, so finish the entry here.
            var service = context.Services.GetRequiredService<QuasarDialogService>();
            service.FinishClose(Assert.Single(service.Entries).Id);

            await pending.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            cut.Dispose();
        }
    }

    private static Task ShowMessageBox(IRenderedComponent<QuasarDialogHost> cut, IQuasarDialogService dialogs) =>
        cut.InvokeAsync(() => dialogs.ShowMessageBoxAsync("Title", "Message", options: new QuasarDialogOptions
        {
            CloseButton = true,
            CloseLabel = "Dismiss",
        }));

    // A dialog that draws no close button of its own still gets the corner one the options ask for.
    [Fact]
    public async Task AnotherDialogStillGetsTheCornerCloseButton()
    {
        await using var context = HostContext();
        using var cut = context.Render<QuasarDialogHost>();
        var dialogs = context.Services.GetRequiredService<IQuasarDialogService>();

        await cut.InvokeAsync(() => dialogs.ShowAsync<DialogBody>("Title", options: new QuasarDialogOptions { CloseButton = true }));

        await cut.WaitForAssertionAsync(() => Assert.Single(cut.FindAll("button.quasar-dialog-corner-close")));
        Assert.Equal("Close dialog", cut.Find("button.quasar-dialog-corner-close").GetAttribute("aria-label"));
    }

    // A null close label (a caller without nullable checks) falls back to the default name, as a blank one does.
    [Fact]
    public async Task ANullCloseLabelFallsBackToTheDefaultName()
    {
        await using var context = HostContext();
        using var cut = context.Render<QuasarDialogHost>();
        var dialogs = context.Services.GetRequiredService<IQuasarDialogService>();

        await cut.InvokeAsync(() => dialogs.ShowAsync<DialogBody>("Title", options: new QuasarDialogOptions
        {
            CloseButton = true,
            CloseLabel = null!,
        }));

        await cut.WaitForAssertionAsync(() => Assert.Single(cut.FindAll("button.quasar-dialog-corner-close")));
        Assert.Equal("Close dialog", cut.Find("button.quasar-dialog-corner-close").GetAttribute("aria-label"));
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
