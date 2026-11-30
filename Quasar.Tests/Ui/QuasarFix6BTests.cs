using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Quasar.Ui;
using Quasar.Ui.Components;
using Xunit;

namespace Quasar.Tests.Ui;

/// <summary>
/// The native kit controls and tables after the stage-2 review: a pager that keeps focus on the page it moved to, labels
/// that fall back when a page passes a blank one, a carousel that draws its own snapshot of the slides, breadcrumbs that
/// leave out a null item, the window script failures the log now names, the table cache boxes, the page-size choices, the
/// checkbox state on a tree item, and the compare table's unsupported parameters.
/// </summary>
public sealed class QuasarFix6BTests
{
    private sealed record Row(string Name, int Port);

    private sealed class StyleText(string text)
    {
        public override string ToString() => text;
    }

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly string[] ItemsA = ["a"];
    private static readonly string[] ItemsAB = ["a", "b"];
    private static readonly string[] ItemsABC = ["a", "b", "c"];
    private static readonly string[] AlphaBravoCharlie = ["Alpha", "Bravo", "Charlie"];
    private static readonly string[] ChildA = ["a1"];
    private static readonly int[] PageSizes = [10, 25, 0, 10];

    private static object? Member(object instance, string name)
    {
        var property = instance.GetType().GetProperty(name, Any);
        if (property is not null)
            return property.GetValue(instance);

        var field = instance.GetType().GetField(name, Any);
        Assert.True(field is not null, $"{instance.GetType().Name} has no member {name}.");
        return field!.GetValue(instance);
    }

    // ---- kit-3-1: focus follows the chosen page, not the place of the pressed button ----

    [Fact]
    public async Task ChoosingANumberedPageInAGappedPagerFocusesThatPage()
    {
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarPagination>(p => p
            .Add(x => x.PageCount, 20)
            .Add(x => x.Page, 6));

        await cut.Find("button[aria-label='Page 7']").ClickAsync();

        var focus = context.JSInterop.Invocations["quasarUi.focus"];
        Assert.Single(focus);
        Assert.EndsWith("-page-7", (string)focus[0].Arguments[0]!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SteppingToTheNextPageLeavesFocusOnTheArrowButton()
    {
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarPagination>(p => p
            .Add(x => x.PageCount, 20)
            .Add(x => x.Page, 6));

        await cut.Find("button[aria-label='Next page']").ClickAsync();

        Assert.Empty(context.JSInterop.Invocations["quasarUi.focus"]);
    }

    // ---- kit-3-2: a blank label falls back to the control's own text ----

    [Fact]
    public void BlankPagerLabelsFallBackToTheDefaults()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarPagination>(p => p
            .Add(x => x.PageCount, 3)
            .Add(x => x.FirstLabel, " ")
            .Add(x => x.LastLabel, string.Empty)
            .Add(x => x.PreviousLabel, null!)
            .Add(x => x.NextLabel, "")
            .Add(x => x.ShowEdges, true));

        Assert.Equal("First page", cut.FindAll("button")[0].GetAttribute("aria-label"));
        Assert.Equal("Previous page", cut.FindAll("button")[1].GetAttribute("aria-label"));
        Assert.Equal("Next page", cut.FindAll("button")[^2].GetAttribute("aria-label"));
        Assert.Equal("Last page", cut.FindAll("button")[^1].GetAttribute("aria-label"));
    }

    [Fact]
    public void BlankCarouselDrawerAndListboxLabelsFallBackToTheDefaults()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        using var carousel = context.Render<QuasarCarousel<string>>(p => p
            .Add(x => x.Items, ItemsAB)
            .Add(x => x.Label, "Slides")
            .Add(x => x.PauseLabel, "")
            .Add(x => x.PlayLabel, " ")
            .Add(x => x.PreviousLabel, "")
            .Add(x => x.NextLabel, "")
            .Add(x => x.AutoPlayMilliseconds, 4000));
        var carouselLabels = carousel.FindAll("button").Select(b => b.GetAttribute("aria-label")!).ToArray();
        Assert.Contains("Pause slideshow", carouselLabels, StringComparer.Ordinal);
        Assert.Contains("Previous slide", carouselLabels, StringComparer.Ordinal);
        Assert.Contains("Next slide", carouselLabels, StringComparer.Ordinal);

        using var toggle = context.Render<QuasarDrawerToggle>(p => p
            .Add(x => x.For, "drawer")
            .Add(x => x.Label, " "));
        Assert.Equal("Toggle navigation", toggle.Find("button").GetAttribute("aria-label"));

        using var drawer = context.Render<QuasarDrawer>(p => p
            .Add(x => x.Id, "drawer")
            .Add(x => x.CloseLabel, string.Empty));
        Assert.Equal("Close navigation", drawer.Find(".quasar-drawer-scrim").GetAttribute("aria-label"));

        using var list = context.Render<QuasarListbox<string>>(p => p
            .Add(x => x.Items, ItemsA)
            .Add(x => x.Label, "Items")
            .Add(x => x.Filterable, true)
            .Add(x => x.FilterLabel, " "));
        Assert.Equal("Filter", list.Find("input.quasar-listbox-filter").GetAttribute("aria-label"));
    }

    [Fact]
    public void BlankBreadcrumbLabelsFallBackToTheDefaults()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarBreadcrumbs>(p => p
            .Add(x => x.Label, " ")
            .Add(x => x.MoreLabel, "")
            .Add(x => x.MaxItems, 2)
            .Add(x => x.Trail, new[]
            {
                new QuasarBreadcrumbItem("One", "/1"),
                new QuasarBreadcrumbItem("Two", "/2"),
                new QuasarBreadcrumbItem("Three", "/3"),
            }));

        Assert.Equal("Breadcrumb", cut.Find("nav").GetAttribute("aria-label"));
        Assert.Equal("Show hidden levels", cut.Find("summary").GetAttribute("aria-label"));
    }

    // ---- kit-3-3: what a render keeps is built once, not on every render ----

    [Fact]
    public void ThePagerKeepsItsBuiltPageNumbersAcrossRenders()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarPagination>(p => p
            .Add(x => x.PageCount, 20)
            .Add(x => x.Page, 6));

        var first = Member(cut.Instance, "_entries");
        cut.Render(p => p
            .Add(x => x.PageCount, 20)
            .Add(x => x.Page, 6));

        Assert.Same(first, Member(cut.Instance, "_entries"));
    }

    [Fact]
    public void AListItemsClassTextIsBuiltOnceForTheSameClass()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarListItem>(p => p
            .Add(x => x.Class, "compact")
            .Add(x => x.ChildContent, builder => builder.AddContent(0, "Row")));

        var first = Member(cut.Instance, "_cssClass");
        cut.Render(p => p
            .Add(x => x.Class, "compact")
            .Add(x => x.ChildContent, builder => builder.AddContent(0, "Row")));

        Assert.Same(first, Member(cut.Instance, "_cssClass"));
        Assert.Equal("quasar-list-item compact", first);
    }

    // ---- kit-3-4: the carousel reads its own snapshot of the slides ----

    [Fact]
    public void ACarouselWhoseListGrewWithoutAParameterSetStillDraws()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var items = new List<string> { "a", "b", "c" };
        using var cut = context.Render<QuasarCarousel<string>>(p => p
            .Add(x => x.Items, items)
            .Add(x => x.Label, "Slides"));

        items.Add("d");
        cut.Find("button[aria-label='Next slide']").Click();

        Assert.Equal(3, cut.FindAll(".quasar-carousel-slide").Count);
        Assert.Equal(3, cut.FindAll(".quasar-carousel-dot").Count);
    }

    // ---- kit-3-5: a null trail item is left out and the rest is drawn ----

    [Fact]
    public void ANullBreadcrumbItemIsLeftOutAndLoggedOnce()
    {
        using var capture = new QuasarTraceCapture();
        using var context = new BunitContext();
        QuasarBreadcrumbItem?[] trail = [new("One", "/1"), null, new("Two", "/2")];
        using var cut = context.Render<QuasarBreadcrumbs>(p => p
            .Add(x => x.Trail, (IReadOnlyList<QuasarBreadcrumbItem>)trail!));

        var crumbs = cut.FindAll("ol > li");
        Assert.Equal(2, crumbs.Count);
        Assert.Equal("One", crumbs[0].TextContent.Trim());
        Assert.Equal("Two", crumbs[1].TextContent.Trim());
        Assert.Single(capture.Messages, message => message.Contains("holds a null item", StringComparison.Ordinal));
    }

    // ---- kit-3-6: a blank Href never draws a link, disabled or not ----

    [Fact]
    public void ABlankHrefOnADisabledItemDrawsNoLink()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarListItem>(p => p
            .Add(x => x.Href, " ")
            .Add(x => x.Disabled, true)
            .Add(x => x.ChildContent, builder => builder.AddContent(0, "Row")));

        Assert.Empty(cut.FindAll("a"));
        Assert.Equal("Row", cut.Find("span.quasar-list-item").TextContent.Trim());
    }

    [Fact]
    public void ABlankHrefOnADisabledItemWithAClickDrawsADisabledButton()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarListItem>(p => p
            .Add(x => x.Href, "")
            .Add(x => x.Disabled, true)
            .Add(x => x.OnClick, EventCallback.Factory.Create(this, () => { }))
            .Add(x => x.ChildContent, builder => builder.AddContent(0, "Row")));

        Assert.Empty(cut.FindAll("a"));
        Assert.True(cut.Find("button.quasar-list-item").HasAttribute("disabled"));
    }

    // ---- kit-3-7: a disconnected circuit is not a missing page script ----

    [Fact]
    public async Task ADisconnectedCircuitDoesNotCountAsAMissingScript()
    {
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Strict;
        using var call = context.JSInterop.Setup<bool>("quasarUi.menuObserve", _ => true)
            .SetException(new JSDisconnectedException("gone"));
        await using var observer = new QuasarOpenObserver(context.Services.GetRequiredService<IJSRuntime>(), "popover-1", _ => Task.CompletedTask);

        await observer.ObserveAsync();

        Assert.False(observer.HasFailed);
        Assert.Null(observer.Failure);
        Assert.False(observer.IsObserving);
    }

    [Fact]
    public async Task AMissingScriptStillCountsAsANotStartedObserver()
    {
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Strict;
        using var call = context.JSInterop.Setup<bool>("quasarUi.menuObserve", _ => true)
            .SetException(new JSException("quasarUi.menuObserve is not defined"));
        await using var observer = new QuasarOpenObserver(context.Services.GetRequiredService<IJSRuntime>(), "popover-2", _ => Task.CompletedTask);

        await observer.ObserveAsync();

        Assert.True(observer.HasFailed);
        Assert.IsType<JSException>(observer.Failure);
    }

    // ---- kit-3-9: the log says why a windowed list stopped at its first window ----

    [Fact]
    public async Task AWindowedListWhoseScriptIsMissingIsLogged()
    {
        using var capture = new QuasarTraceCapture();
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Strict;
        using var attach = context.JSInterop.SetupVoid("quasarUi.windows.attach", _ => true)
            .SetException(new JSException("quasarUi.windows is not defined"));
        using var cut = context.Render<QuasarListbox<string>>(p => p
            .Add(x => x.Items, ItemsABC)
            .Add(x => x.Label, "Items")
            .Add(x => x.Virtualize, true));

        await cut.WaitForAssertionAsync(() => Assert.Contains(
            capture.Messages, message => message.Contains("could not start windowing this list", StringComparison.Ordinal)));
        Assert.Single(capture.Messages, message => message.Contains("could not start windowing this list", StringComparison.Ordinal));
    }

    // ---- kit-3-10: a filter or a new list forgets the sizes measured for the old rows ----

    [Fact]
    public async Task AFilteredWindowedListForgetsTheMeasuredRowSizes()
    {
        await using var context = QuasarFieldClock.CountingContext(out var time);
        using var cut = context.Render<QuasarListbox<string>>(p => p
            .Add(x => x.Items, AlphaBravoCharlie)
            .Add(x => x.Label, "Items")
            .Add(x => x.Virtualize, true)
            .Add(x => x.ItemHeight, 40)
            .Add(x => x.Filterable, true));

        cut.Instance.Window.SetSize(0, 120);
        Assert.Equal(120, cut.Instance.Window.OffsetOf(1));

        var timers = time.Timers;
        var typing = cut.Find("input.quasar-listbox-filter").InputAsync("a");
        for (var turn = 0; turn < 20 && time.Timers == timers; turn++)
            await QuasarFieldClock.SettleAsync(cut);

        Assert.True(time.Timers != timers, "The listbox did not make its filter pause on the clock.");
        time.Advance(TimeSpan.FromMilliseconds(200));
        await typing.WaitAsync(QuasarTestWait.Gate, TimeProvider.System);
        await QuasarFieldClock.DrainAsync(cut);

        Assert.Equal(40, cut.Instance.Window.OffsetOf(1));
    }

    // ---- kit-3-11: a style that is not text is drawn, as a menu trigger draws it ----

    [Fact]
    public void APopoverTriggerDrawsAStyleThatIsNotText()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarPopover>(p => p
            .Add(x => x.Label, "Details")
            .Add(x => x.TriggerContent, builder => builder.AddContent(0, "Open"))
            .Add(x => x.ChildContent, builder => builder.AddContent(0, "Panel"))
            .AddUnmatched("style", new StyleText("color:red")));

        Assert.Contains("color:red", cut.Markup, StringComparison.Ordinal);
    }

    // ---- kit-3-13: the first warning resolves the logger and writes it ----

    [Fact]
    public void WarningsReachTheHostLoggerOnceResolved()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var capture = new QuasarLogCapture();
        context.Services.GetRequiredService<ILoggerFactory>().AddProvider(capture);
        var warnings = new QuasarWarnings(context.Services, typeof(QuasarFix6BTests));

        warnings.Warning("Quasar first line");
        warnings.Warning("Quasar second line");

        Assert.Contains(capture.Entries, entry => entry.Message.Contains("first line", StringComparison.Ordinal));
        Assert.Contains(capture.Entries, entry => entry.Message.Contains("second line", StringComparison.Ordinal));
    }

    // ---- kit-4-2 and kit-4-3: the checkbox name and the ticked state ----

    [Fact]
    public void ATreeWithCheckboxesAndATemplateWarnsAboutTheCheckboxName()
    {
        using var capture = new QuasarTraceCapture();
        using var context = new BunitContext();
        using var cut = context.Render<QuasarTreeView<string>>(p => p
            .Add(x => x.Items, ItemsA)
            .Add(x => x.Children, _ => null)
            .Add(x => x.Key, item => item)
            .Add(x => x.Label, "Tree")
            .Add(x => x.ShowCheckboxes, true)
            .Add(x => x.ItemTemplate, item => builder => builder.AddContent(0, "Node " + item)));

        Assert.Single(capture.Messages, message => message.Contains("names each checkbox", StringComparison.Ordinal));
    }

    [Fact]
    public void ATreeWithoutCheckboxesWarnsAboutNoCheckboxName()
    {
        using var capture = new QuasarTraceCapture();
        using var context = new BunitContext();
        using var cut = context.Render<QuasarTreeView<string>>(p => p
            .Add(x => x.Items, ItemsA)
            .Add(x => x.Children, _ => null)
            .Add(x => x.Key, item => item)
            .Add(x => x.Label, "Tree")
            .Add(x => x.ItemTemplate, item => builder => builder.AddContent(0, "Node " + item)));

        Assert.DoesNotContain(capture.Messages, message => message.Contains("names each checkbox", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ATickedTreeItemSaysSoOnTheRowThatHoldsFocus()
    {
        var keys = new List<string>();
        await using var context = new BunitContext();
        using var cut = context.Render<QuasarTreeView<string>>(p => p
            .Add(x => x.Items, ItemsAB)
            .Add(x => x.Children, _ => null)
            .Add(x => x.Key, item => item)
            .Add(x => x.Label, "Tree")
            .Add(x => x.ShowCheckboxes, true)
            .Add(x => x.CheckedKeys, keys)
            .Add(x => x.CheckedKeysChanged, EventCallback.Factory.Create<IReadOnlyCollection<string>>(this, next => keys = [.. next])));

        Assert.Equal(["false", "false"], cut.FindAll("li.quasar-tree-item").Select(row => row.GetAttribute("aria-checked")!).ToArray());

        await cut.FindAll("input.quasar-tree-check")[1].ChangeAsync(true);

        Assert.Equal(["false", "true"], cut.FindAll("li.quasar-tree-item").Select(row => row.GetAttribute("aria-checked")!).ToArray());
    }

    // ---- kit-4-4 and kit-4-16: the row cache still keeps the previous instance ----

    [Fact]
    public void StableRowsKeepsThePreviousInstanceOfAnUnchangedRow()
    {
        var cache = new QuasarStableRows<Row>(row => row.Name);
        var first = cache.Reuse([new Row("Alpha", 1)]);

        var second = cache.Reuse([new Row("Alpha", 1)]);

        Assert.Same(first[0], second[0]);
    }

    // ---- kit-4-5: every unsupported parameter is named in the one warning ----

    [Fact]
    public void ACompareTableNamesTheUnsupportedParametersItIsGiven()
    {
        using var capture = new QuasarTraceCapture();
        using var context = new BunitContext();
        using var cut = context.Render<QuasarCompareTable<Row>>(p => p
            .Add(x => x.Items, new[] { new Row("Alpha", 1) })
            .Add(x => x.DetailTemplate, row => builder => builder.AddContent(0, row.Name))
            .Add(x => x.Resizable, true)
            .Add(x => x.HeaderContent, builder =>
            {
                builder.OpenComponent<QuasarTableColumn<Row>>(0);
                builder.AddAttribute(1, "Title", "Name");
                builder.AddAttribute(2, "CellText", (Func<Row, string?>)(row => row.Name));
                builder.CloseComponent();
            }));

        Assert.Contains(capture.Messages, message => message.Contains("DetailTemplate", StringComparison.Ordinal)
            && message.Contains("Resizable", StringComparison.Ordinal));
    }

    // ---- kit-4-7: a render no longer walks the open rows before drawing them ----

    [Fact]
    public void AFirstRenderAsksForTheChildrenOfEachDrawnRowOnce()
    {
        var calls = 0;
        using var context = new BunitContext();
        using var cut = context.Render<QuasarTreeView<string>>(p => p
            .Add(x => x.Items, ItemsAB)
            .Add(x => x.Children, item =>
            {
                calls++;
                return item == "a" ? ChildA : null;
            })
            .Add(x => x.Key, item => item)
            .Add(x => x.Label, "Tree")
            .Add(x => x.InitiallyExpanded, ItemsA));

        // The two roots and the child of the open root.
        Assert.Equal(3, calls);
        Assert.Equal(3, cut.FindAll("li.quasar-tree-item").Count);
    }

    // ---- kit-4-8: the disabled reason of a plain step is in its name, once ----

    [Fact]
    public void APlainStepCarriesItsReasonOnce()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarStepper>(p => p
            .Add(x => x.Items, new[]
            {
                new QuasarStepItem("One"),
                new QuasarStepItem("Two") { Disabled = true, DisabledReason = "Not yet available" },
            }));

        var body = cut.FindAll("div.quasar-step-body")[1];
        Assert.Null(body.GetAttribute("title"));
        Assert.Contains("Not yet available", body.TextContent, StringComparison.Ordinal);
    }

    // ---- kit-4-10: a blank reason falls back to the tab's tooltip ----

    [Fact]
    public void ABlankDisabledReasonKeepsTheTabsTooltip()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarTabs>(p => p.Add(x => x.Tabs, new[]
        {
            new QuasarTabItem("one", "One", builder => builder.AddContent(0, "First")),
            new QuasarTabItem("two", "Two", builder => builder.AddContent(0, "Second"))
            {
                Disabled = true,
                DisabledReason = " ",
                Tooltip = "Not ready",
            },
        }));

        var tooltip = cut.FindAll("[role='tooltip']").Select(tip => tip.TextContent.Trim()).ToArray();
        Assert.Contains("Not ready", tooltip, StringComparer.Ordinal);
    }

    // ---- kit-4-11: one repeated tab Id is one log line ----

    [Fact]
    public void OneRepeatedTabIdIsLoggedOnce()
    {
        using var capture = new QuasarTraceCapture();
        using var context = new BunitContext();
        using var cut = context.Render<QuasarTabs>(p => p
            .Add(x => x.KeepAlive, true)
            .Add(x => x.Tabs, new[]
            {
                new QuasarTabItem("same", "One", builder => builder.AddContent(0, "First")),
                new QuasarTabItem("same", "Two", builder => builder.AddContent(0, "Second")),
            }));

        Assert.Single(capture.Messages, message => message.Contains("same Id", StringComparison.Ordinal));
    }

    // ---- kit-4-17: the window item tells the compiler it can be null ----

    [Fact]
    public void TryWindowItemSaysItsItemIsNullWhenItFails()
    {
        var method = typeof(QuasarDataGrid<Row>).GetMethod("TryWindowItem", Any);
        Assert.NotNull(method);

        var item = method!.GetParameters()[1];
        Assert.Contains(item.GetCustomAttributes(), attribute => attribute.GetType().Name == "MaybeNullWhenAttribute");
    }

    // ---- kit-5-2: a heading with no control of its own is a tab stop ----

    [Fact]
    public void AReorderableHeadingWithNoControlOfItsOwnIsATabStop()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarDataGrid<Row>>(p => p
            .Add(x => x.Items, new[] { new Row("Alpha", 1) })
            .Add(x => x.HeaderContent, OwnedColumn(cellOnly: true)));

        Assert.Equal("0", cut.Find("th").GetAttribute("tabindex"));
    }

    [Fact]
    public void AReorderableHeadingWithASortButtonIsNotATabStop()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarDataGrid<Row>>(p => p
            .Add(x => x.Items, new[] { new Row("Alpha", 1) })
            .Add(x => x.HeaderContent, OwnedColumn(cellOnly: false)));

        Assert.Equal("-1", cut.Find("th").GetAttribute("tabindex"));
        Assert.Single(cut.FindAll("th .quasar-table-sort"));
    }

    // ---- kit-5-3: the row click handler and the stop mark are boxed once ----

    [Fact]
    public void TheRowClickAttributesAreBoxedOnceForARowKey()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarTable<Row>>(p => p
            .Add(x => x.Items, new[] { new Row("Alpha", 1) })
            .Add(x => x.RowKey, row => row.Name)
            .Add(x => x.OnRowClick, EventCallback.Factory.Create<Row>(this, _ => { }))
            .Add(x => x.HeaderContent, OwnedColumn(cellOnly: false))
            .Add(x => x.RowTemplate, row => builder => builder.AddContent(0, row.Name)));

        var row = new Row("Alpha", 1);
        var first = cut.Instance.RowAttributesFor(row, row.Name);
        Assert.NotNull(first);
        var firstAttributes = first!;
        var clickKey = firstAttributes.Keys.Single(key => key.EndsWith("onquasarrowclick", StringComparison.Ordinal)
            && !key.StartsWith("__internal", StringComparison.Ordinal));
        var stopKey = firstAttributes.Keys.Single(key => key.StartsWith("__internal_stopPropagation", StringComparison.Ordinal));
        var firstClick = firstAttributes[clickKey];
        var firstStop = firstAttributes[stopKey];

        var second = cut.Instance.RowAttributesFor(row, row.Name);
        Assert.NotNull(second);

        Assert.Same(firstClick, second![clickKey]);
        Assert.Same(QuasarTableStatics.BoxedTrue, firstStop);
    }

    // ---- kit-5-4: a selection is checked once, not on every later render ----

    [Fact]
    public void ASelectionIsNotCheckedAgainOnEveryLaterRender()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var rows = new[] { new Row("Alpha", 1), new Row("Bravo", 2) };
        var selection = new List<Row> { rows[0] };
        using var cut = context.Render<QuasarTable<Row>>(p => p
            .Add(x => x.Items, rows)
            .Add(x => x.SelectionMode, QuasarTableSelectionMode.Multiple)
            .Add(x => x.SelectedItems, selection)
            .Add(x => x.HeaderContent, OwnedColumn(cellOnly: false))
            .Add(x => x.RowTemplate, row => builder => builder.AddContent(0, row.Name)));

        // A pass with a rule, so the next render of the page can keep its result instead of passing again.
        cut.Find("th .quasar-table-sort").Click();

        // The page passes its selection anew: it is checked against the rows once, in the pass that reads it.
        var passed = new List<Row> { rows[0] };
        cut.Render(p => p
            .Add(x => x.Items, rows)
            .Add(x => x.SelectionMode, QuasarTableSelectionMode.Multiple)
            .Add(x => x.SelectedItems, passed)
            .Add(x => x.HeaderContent, OwnedColumn(cellOnly: false))
            .Add(x => x.RowTemplate, row => builder => builder.AddContent(0, row.Name)));

        Assert.False((bool)Member(cut.Instance, "_selectionApplied")!);
    }

    // ---- kit-5-5: the parsed filter rule answers as the text form did ----

    [Theory]
    [InlineData("26", "=26", true)]
    [InlineData("26", "=27", false)]
    [InlineData("alpha", "!ph", false)]
    [InlineData("alpha", "!zz", true)]
    [InlineData("10", ">9", true)]
    [InlineData("10", ">=10", true)]
    [InlineData("10", "<5", false)]
    [InlineData("10", "<=5", false)]
    [InlineData("Alpha", "lp", true)]
    [InlineData("Alpha", "=", true)]
    [InlineData("Alpha", ">=", true)]
    [InlineData("Alpha", "  ", true)]
    [InlineData("3.5", ">3.4", true)]
    [InlineData("b", ">a", true)]
    public void AFilterRuleAnswersAsItsTextDid(string cell, string filter, bool matches)
    {
        Assert.Equal(matches, QuasarTableFilter.Matches(cell, filter));
        Assert.Equal(matches, QuasarTableFilter.Matches(cell, QuasarTableFilter.Rule.Parse(filter)));
    }

    // ---- kit-5-6: a selection the mode cannot show is dropped and reported ----

    [Fact]
    public async Task ChangingToSingleSelectionKeepsOneRowAndReportsIt()
    {
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var rows = new[] { new Row("Alpha", 1), new Row("Bravo", 2) };
        IReadOnlyCollection<Row> selection = [rows[0], rows[1]];
        IReadOnlyCollection<Row>? raised = null;
        using var cut = context.Render<QuasarTable<Row>>(p => p
            .Add(x => x.Items, rows)
            .Add(x => x.SelectionMode, QuasarTableSelectionMode.Multiple)
            .Add(x => x.SelectedItems, selection)
            .Add(x => x.SelectedItemsChanged, EventCallback.Factory.Create<IReadOnlyCollection<Row>>(this, next => raised = next))
            .Add(x => x.HeaderContent, OwnedColumn(cellOnly: false))
            .Add(x => x.RowTemplate, row => builder => builder.AddContent(0, row.Name)));

        cut.Render(p => p
            .Add(x => x.Items, rows)
            .Add(x => x.SelectionMode, QuasarTableSelectionMode.Single)
            .Add(x => x.SelectedItems, selection)
            .Add(x => x.SelectedItemsChanged, EventCallback.Factory.Create<IReadOnlyCollection<Row>>(this, next => raised = next))
            .Add(x => x.HeaderContent, OwnedColumn(cellOnly: false))
            .Add(x => x.RowTemplate, row => builder => builder.AddContent(0, row.Name)));
        await QuasarFieldClock.DrainAsync(cut);

        Assert.NotNull(raised);
        Assert.Equal("Alpha", Assert.Single(raised!).Name);
    }

    // ---- kit-5-8: the pager offers the size in use and refuses a size of 0 ----

    [Fact]
    public async Task ThePagerOffersTheSizeInUseAndRefusesZero()
    {
        await using var context = new BunitContext();
        int? picked = null;
        using var cut = context.Render<QuasarTablePager>(p => p
            .Add(x => x.TotalItems, 100)
            .Add(x => x.PageSize, 7)
            .Add(x => x.PageSizeOptions, PageSizes)
            .Add(x => x.PageSizeChanged, EventCallback.Factory.Create<int>(this, size => picked = size)));

        var values = cut.FindAll("select.quasar-table-pagesize-select option").Select(option => option.GetAttribute("value")!).ToArray();
        Assert.Equal(["7", "10", "25"], values);
        Assert.Equal("7", cut.Find("select.quasar-table-pagesize-select").GetAttribute("value"));

        await cut.Find("select.quasar-table-pagesize-select").ChangeAsync("0");
        Assert.Null(picked);

        await cut.Find("select.quasar-table-pagesize-select").ChangeAsync("25");
        Assert.Equal(25, picked);
    }

    [Fact]
    public void ThePagerSeesAnOptionChangedInPlace()
    {
        using var context = new BunitContext();
        var options = new List<int> { 10, 25 };
        using var cut = context.Render<QuasarTablePager>(p => p
            .Add(x => x.TotalItems, 100)
            .Add(x => x.PageSize, 10)
            .Add(x => x.PageSizeOptions, options)
            .Add(x => x.PageSizeChanged, EventCallback.Factory.Create<int>(this, _ => { })));

        options[1] = 50;
        cut.Render(p => p
            .Add(x => x.TotalItems, 100)
            .Add(x => x.PageSize, 10)
            .Add(x => x.PageSizeOptions, options)
            .Add(x => x.PageSizeChanged, EventCallback.Factory.Create<int>(this, _ => { })));

        var values = cut.FindAll("select.quasar-table-pagesize-select option").Select(option => option.GetAttribute("value")!).ToArray();
        Assert.Equal(["10", "50"], values);
    }

    // ---- kit-5-9: two states answer the same way whichever is asked ----

    [Fact]
    public void TableStateEqualityIsSymmetricForDictionariesWithDifferentComparers()
    {
        var ordinal = new QuasarTableState(1, 10, null, false, new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = "a" }, null);
        var ignoreCase = new QuasarTableState(1, 10, null, false, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["name"] = "a" }, null);

        Assert.Equal(ordinal.Equals(ignoreCase), ignoreCase.Equals(ordinal));
        Assert.False(ordinal.Equals(ignoreCase));

        var same = new QuasarTableState(1, 10, null, false, new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = "a" }, null);
        Assert.True(ordinal.Equals(same));
        Assert.Equal(ordinal.GetHashCode(), same.GetHashCode());
    }

    // ---- kit-4-12: a disposed grid does not start work after its render ----

    [Fact]
    public void ADisposedGridRemovesItsWatcherWithoutStartingAnother()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var cut = context.Render<QuasarDataGrid<Row>>(p => p
            .Add(x => x.Items, new[] { new Row("Alpha", 1) })
            .Add(x => x.Virtualize, true)
            .Add(x => x.Height, "200px")
            .Add(x => x.HeaderContent, OwnedColumn(cellOnly: false)));

        var attached = context.JSInterop.Invocations["quasarUi.windows.attach"].Count;
        cut.Dispose();

        Assert.Equal(attached, context.JSInterop.Invocations["quasarUi.windows.attach"].Count);
        Assert.True(attached > 0);
    }

    // A column that owns its cell, so the table draws the headings and can move columns.
    private static RenderFragment OwnedColumn(bool cellOnly) => builder =>
    {
        builder.OpenComponent<QuasarTableColumn<Row>>(0);
        builder.AddAttribute(1, "Title", "Name");
        builder.AddAttribute(2, "CellText", (Func<Row, string?>)(row => row.Name));
        if (!cellOnly)
            builder.AddAttribute(3, "SortBy", (Func<Row, object?>)(row => row.Name));
        builder.CloseComponent();
    };
}
