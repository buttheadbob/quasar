using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quasar.Ui;
using Quasar.Ui.Components;
using Quasar.Ui.Testing;
using Xunit;

namespace Quasar.Tests.Ui;

/// <summary>
/// The navigation and popup controls: the text of the refused-address warning of a list item, a trigger style that is not
/// a string, the blank count and page texts, the labels the carousel keeps, the reorder announcement and the stepper warning.
/// </summary>
public sealed class QuasarFix5P3NavigationTests
{
    private sealed class StyleText(string text)
    {
        public override string ToString() => text;
    }

    private static (BunitContext Context, QuasarLogCapture Log) Logged()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var capture = new QuasarLogCapture();
        context.Services.GetRequiredService<ILoggerFactory>().AddProvider(capture);
        return (context, capture);
    }

    private static async Task FlushAsync<T>(IRenderedComponent<T> cut) where T : IComponent
    {
        for (var pass = 0; pass < 3; pass++)
            await QuasarFieldClock.SettleAsync(cut);
    }

    private static RenderFragment Show(string item) => builder => builder.AddContent(0, item);

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static object? Member(object instance, string name)
    {
        var property = instance.GetType().GetProperty(name, Any);
        if (property is not null)
            return property.GetValue(instance);
        var field = instance.GetType().GetField(name, Any);
        Assert.True(field is not null, $"{instance.GetType().Name} has no member {name}.");
        return field!.GetValue(instance);
    }

    // A value worked out for the render is built once and kept: reading it again gives the same object.
    private static void ReadAgainGivesTheSameObject(object instance, string name)
    {
        var first = Member(instance, name);
        Assert.NotNull(first);
        Assert.Same(first, Member(instance, name));
    }

    // ---- the list item ----

    [Fact]
    public void TheListItemWarningSaysWhatTheItemIsDrawnAs()
    {
        var (context, log) = Logged();
        using var _ = context;

        using var plain = context.Render<QuasarListItem>(p => p.Add(x => x.Href, "javascript:x"));
        using var button = context.Render<QuasarListItem>(p => p
            .Add(x => x.Href, "javascript:x")
            .Add(x => x.OnClick, EventCallback.Factory.Create(this, () => { })));

        var lines = log.Entries.Where(line => line.Category == "QuasarListItem").ToArray();
        Assert.Equal(2, lines.Length);
        Assert.All(lines, line =>
        {
            Assert.Contains("drawn without a link", line.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("so it is drawn as a link that cannot be followed", line.Message, StringComparison.Ordinal);
        });
        Assert.Empty(plain.FindAll("a"));
        Assert.Empty(button.FindAll("a"));
        Assert.Single(button.FindAll("button"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankListItemAddressWritesNoWarning(string href)
    {
        var (context, log) = Logged();
        using var _ = context;

        using var cut = context.Render<QuasarListItem>(p => p.Add(x => x.Href, href));

        Assert.DoesNotContain(log.Entries, line => line.Level == LogLevel.Warning);
    }

    // ---- the menu and the popover ----

    [Fact]
    public void AStyleThatIsNotAStringStaysOnTheMenuTrigger()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarMenu>(p => p
            .Add(x => x.Label, "Actions")
            .AddUnmatched("style", new StyleText("color:red")));

        var style = cut.Find("button[popovertarget]").GetAttribute("style");
        Assert.NotNull(style);
        Assert.StartsWith("anchor-name:--quasar-menu-", style, StringComparison.Ordinal);
        Assert.EndsWith(";color:red", style, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMenuIdsStayTheSameAndThePanelStyleFollowsItsInputs()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarMenu>(p => p
            .Add(x => x.Label, "Actions")
            .Add(x => x.Placement, QuasarPlacement.Bottom));
        var id = cut.Find("div[popover]").Id;
        var below = cut.Find("div[popover]").GetAttribute("style");

        cut.Render(p => p
            .Add(x => x.Label, "Actions")
            .Add(x => x.Placement, QuasarPlacement.Top)
            .Add(x => x.MaxHeight, "20rem"));

        var panel = cut.Find("div[popover]");
        Assert.Equal(id, panel.Id);
        Assert.Equal(id, cut.Find("button[popovertarget]").GetAttribute("aria-controls"));
        Assert.NotEqual(below, panel.GetAttribute("style"), StringComparer.Ordinal);
        Assert.Contains("--quasar-menu-own-max-height:20rem", panel.GetAttribute("style"), StringComparison.Ordinal);
        Assert.StartsWith("quasar-menu-", id, StringComparison.Ordinal);

        ReadAgainGivesTheSameObject(cut.Instance, "PopoverId");
        ReadAgainGivesTheSameObject(cut.Instance, "AnchorName");
        ReadAgainGivesTheSameObject(cut.Instance, "LabelId");
        var heldStyle = Member(cut.Instance, "_panelStyle");
        cut.Render(p => p
            .Add(x => x.Label, "Actions")
            .Add(x => x.Placement, QuasarPlacement.Top)
            .Add(x => x.MaxHeight, "20rem"));
        Assert.Same(heldStyle, Member(cut.Instance, "_panelStyle"));
    }

    [Fact]
    public void TheMenuTriggerClassFollowsTheTone()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarMenu>(p => p
            .Add(x => x.Label, "Actions")
            .Add(x => x.Text, "Actions")
            .Add(x => x.TriggerClass, "first"));
        Assert.Contains("first", cut.Find("button[popovertarget]").ClassList, StringComparer.Ordinal);

        cut.Render(p => p
            .Add(x => x.Label, "Actions")
            .Add(x => x.Text, "Actions")
            .Add(x => x.TriggerClass, "second"));

        Assert.Contains("second", cut.Find("button[popovertarget]").ClassList, StringComparer.Ordinal);
        Assert.DoesNotContain("first", cut.Find("button[popovertarget]").ClassList, StringComparer.Ordinal);

        var heldClass = Member(cut.Instance, "_triggerCss");
        cut.Render(p => p
            .Add(x => x.Label, "Actions")
            .Add(x => x.Text, "Actions")
            .Add(x => x.TriggerClass, "second"));
        Assert.Same(heldClass, Member(cut.Instance, "_triggerCss"));
    }

    [Fact]
    public void ThePopoverPanelStyleFollowsThePlacement()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarPopover>(p => p
            .Add(x => x.Label, "Details")
            .Add(x => x.Placement, QuasarPlacement.Bottom));
        var below = cut.Find("div[popover]").GetAttribute("style");

        cut.Render(p => p
            .Add(x => x.Label, "Details")
            .Add(x => x.Placement, QuasarPlacement.Top));

        Assert.NotEqual(below, cut.Find("div[popover]").GetAttribute("style"), StringComparer.Ordinal);
        Assert.StartsWith("position-anchor:--quasar-popover-", cut.Find("div[popover]").GetAttribute("style"), StringComparison.Ordinal);

        ReadAgainGivesTheSameObject(cut.Instance, "PanelStyle");
        ReadAgainGivesTheSameObject(cut.Instance, "PopoverId");
        ReadAgainGivesTheSameObject(cut.Instance, "AnchorName");
    }

    [Fact]
    public void ASubmenuKeepsItsAnchorAndFollowsTheStyleOfItsTrigger()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarSubmenu>(p => p
            .Add(x => x.Label, "More")
            .AddUnmatched("style", "color:red"));

        var trigger = cut.Find("button[data-quasar-submenu]");
        Assert.StartsWith("anchor-name:--quasar-submenu-", trigger.GetAttribute("style"), StringComparison.Ordinal);
        Assert.EndsWith(";color:red", trigger.GetAttribute("style"), StringComparison.Ordinal);
        Assert.StartsWith("position-anchor:--quasar-submenu-", cut.Find("div[popover]").GetAttribute("style"), StringComparison.Ordinal);

        cut.Render(p => p
            .Add(x => x.Label, "More")
            .AddUnmatched("style", "color:blue"));

        Assert.EndsWith(";color:blue", cut.Find("button[data-quasar-submenu]").GetAttribute("style"), StringComparison.Ordinal);

        ReadAgainGivesTheSameObject(cut.Instance, "TriggerStyle");
        ReadAgainGivesTheSameObject(cut.Instance, "PanelStyle");
        ReadAgainGivesTheSameObject(cut.Instance, "PopoverId");
        ReadAgainGivesTheSameObject(cut.Instance, "AnchorName");
    }

    // ---- the carousel ----

    [Fact]
    public void TheCarouselLabelsFollowTheTemplatesAndTheNumberOfSlides()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarCarousel<string>>(p => p
            .Add(x => x.Label, "Photos")
            .Add(x => x.Items, ["a", "b"])
            .Add(x => x.ItemTemplate, item => Show(item)));

        Assert.Equal<string?>(["1 of 2", "2 of 2"], cut.FindAll(".quasar-carousel-slide").Select(slide => slide.GetAttribute("aria-label")), StringComparer.Ordinal);
        Assert.Equal<string?>(["Go to slide 1", "Go to slide 2"], cut.FindAll(".quasar-carousel-dot").Select(dot => dot.GetAttribute("aria-label")), StringComparer.Ordinal);

        cut.Render(p => p
            .Add(x => x.Label, "Photos")
            .Add(x => x.SlideLabel, "Slide {0}/{1}")
            .Add(x => x.GoToSlideLabel, "Show {0}")
            .Add(x => x.Items, ["a", "b", "c"])
            .Add(x => x.ItemTemplate, item => Show(item)));

        Assert.Equal<string?>(["Slide 1/3", "Slide 2/3", "Slide 3/3"], cut.FindAll(".quasar-carousel-slide").Select(slide => slide.GetAttribute("aria-label")), StringComparer.Ordinal);
        Assert.Equal<string?>(["Show 1", "Show 2", "Show 3"], cut.FindAll(".quasar-carousel-dot").Select(dot => dot.GetAttribute("aria-label")), StringComparer.Ordinal);

        // The labels are built again only when a template, the number of slides or the culture changes.
        var slideLabels = Member(cut.Instance, "_slideLabels");
        var dotLabels = Member(cut.Instance, "_dotLabels");
        cut.Render(p => p
            .Add(x => x.Label, "Photos")
            .Add(x => x.SlideLabel, "Slide {0}/{1}")
            .Add(x => x.GoToSlideLabel, "Show {0}")
            .Add(x => x.Items, ["a", "b", "c"])
            .Add(x => x.ItemTemplate, item => Show(item)));
        Assert.Same(slideLabels, Member(cut.Instance, "_slideLabels"));
        Assert.Same(dotLabels, Member(cut.Instance, "_dotLabels"));
    }

    [Fact]
    public void ACarouselGivenALazySequenceReadsItAgainOnEveryParameterSet()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var count = 2;
        IEnumerable<string> Lazy() => Enumerable.Range(0, count).Select(number => number.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var cut = context.Render<QuasarCarousel<string>>(p => p
            .Add(x => x.Label, "Numbers")
            .Add(x => x.Items, Lazy())
            .Add(x => x.ItemTemplate, item => Show(item)));
        Assert.Equal(2, cut.FindAll(".quasar-carousel-slide").Count);

        count = 4;
        cut.Render(p => p
            .Add(x => x.Label, "Numbers")
            .Add(x => x.Items, Lazy())
            .Add(x => x.ItemTemplate, item => Show(item)));

        Assert.Equal(4, cut.FindAll(".quasar-carousel-slide").Count);
        Assert.Equal("4 of 4", cut.FindAll(".quasar-carousel-slide")[3].GetAttribute("aria-label"));

        // The list the control copies the sequence into is reused, not made again for each parameter set.
        var entries = Member(cut.Instance, "Entries");
        cut.Render(p => p
            .Add(x => x.Label, "Numbers")
            .Add(x => x.Items, Lazy())
            .Add(x => x.ItemTemplate, item => Show(item)));
        Assert.Same(entries, Member(cut.Instance, "Entries"));
        Assert.Equal(4, cut.FindAll(".quasar-carousel-slide").Count);
    }

    // ---- the listbox and the pager ----

    [Fact]
    public async Task ABlankFilterCountTextUsesTheDefaultAnnouncement()
    {
        await using var context = QuasarFieldClock.Context(out var time);
        using var cut = context.Render<QuasarListbox<string>>(p => p
            .Add(x => x.Label, "Fruit")
            .Add(x => x.Items, ["Apple", "Banana", "Cherry"])
            .Add(x => x.Filterable, true)
            .Add(x => x.FilterCountText, "   "));

        var typing = cut.Find("input[type=search]").InputAsync("an");
        await FlushAsync(cut);
        time.Advance(TimeSpan.FromMilliseconds(150));
        await FlushAsync(cut);

        Assert.Equal("Items shown: 1", cut.Find("div[role=status]").TextContent.Trim());
        await typing.WaitAsync(QuasarTestWait.Gate, TimeProvider.System);
    }

    [Fact]
    public void ABlankPageLabelFormatUsesThePlainPageText()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarPagination>(p => p
            .Add(x => x.PageCount, 3)
            .Add(x => x.Page, 1)
            .Add(x => x.PageLabelFormat, "  "));

        Assert.NotNull(cut.Find("button[aria-label='Page 2']"));
    }

    // ---- the tree view ----

    [Fact]
    public void TheTreeViewRowsKeepTheirLevelPositionAndIndent()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        string[] roots = ["a", "b"];
        using var cut = context.Render<QuasarTreeView<string>>(p => p
            .Add(x => x.Label, "Tree")
            .Add(x => x.Items, roots)
            .Add(x => x.Key, node => node)
            .Add(x => x.Children, node => node == "a" ? ["a1", "a", "a2"] : [])
            .Add(x => x.Text, node => node));

        cut.Find("span.quasar-tree-toggle").Click();

        var rows = cut.FindAll("li[role=treeitem]");
        Assert.Equal<string?>(["a", "a1", "a2", "b"], rows.Select(row => row.QuerySelector(".quasar-tree-label")!.TextContent.Trim()), StringComparer.Ordinal);
        Assert.Equal<string?>(["1", "2", "2", "1"], rows.Select(row => row.GetAttribute("aria-level")), StringComparer.Ordinal);
        Assert.Equal<string?>(["1", "1", "2", "2"], rows.Select(row => row.GetAttribute("aria-posinset")), StringComparer.Ordinal);
        Assert.Equal<string?>(["2", "2", "2", "2"], rows.Select(row => row.GetAttribute("aria-setsize")), StringComparer.Ordinal);
        Assert.Equal<string?>(
            ["padding-inline-start:0px", "padding-inline-start:16px", "padding-inline-start:16px", "padding-inline-start:0px"],
            rows.Select(row => row.QuerySelector(".quasar-tree-row")!.GetAttribute("style")),
            StringComparer.Ordinal);

        // A row keeps its handlers while it is drawn: a render with the same data gives the same handler ids.
        string[] HandlerIds() => cut.FindAll("li[role=treeitem]")
            .Select(row => row.GetAttribute("blazor:onclick") ?? string.Empty)
            .Concat(cut.FindAll("span.quasar-tree-toggle").Where(toggle => toggle.HasAttribute("blazor:onclick")).Select(toggle => toggle.GetAttribute("blazor:onclick") ?? string.Empty))
            .ToArray();
        var before = HandlerIds();
        Assert.All(before, id => Assert.NotEmpty(id));

        cut.Render(p => p
            .Add(x => x.Label, "Tree")
            .Add(x => x.Items, roots)
            .Add(x => x.Key, node => node)
            .Add(x => x.Children, node => node == "a" ? ["a1", "a", "a2"] : [])
            .Add(x => x.Text, node => node));

        Assert.Equal(before, HandlerIds());
    }

    // ---- the reorder list ----

    [Fact]
    public async Task AMoveThatTheListDoesNotShowIsNotAnnounced()
    {
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarReorderList<string>>(p => p
            .Add(x => x.Label, "Order")
            .Add(x => x.Items, new List<string> { "A", "B", "C" })
            .Add(x => x.ItemTemplate, item => Show(item))
            .Add(x => x.OnReorder, EventCallback.Factory.Create<QuasarReorderEventArgs>(this, _ => { })));

        await cut.Find("button[aria-label='Move B down']").ClickAsync();

        Assert.Equal(string.Empty, cut.Find("[role=status]").TextContent.Trim());
    }

    [Fact]
    public async Task AMoveThatTheListShowsIsAnnounced()
    {
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var items = new List<string> { "A", "B", "C" };
        using var cut = context.Render<QuasarReorderList<string>>(p => p
            .Add(x => x.Label, "Order")
            .Add(x => x.Items, items)
            .Add(x => x.ItemTemplate, item => Show(item))
            .Add(x => x.OnReorder, EventCallback.Factory.Create<QuasarReorderEventArgs>(this, args => args.Apply(items))));

        await cut.Find("button[aria-label='Move B down']").ClickAsync();

        Assert.Contains("B moved to position 3 of 3", cut.Find("[role=status]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void EachMoveButtonOfARowHasTheSameTextAsTitleAndAsName()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarReorderList<string>>(p => p
            .Add(x => x.Label, "Order")
            .Add(x => x.Items, new List<string> { "A", "B" })
            .Add(x => x.ItemTemplate, item => Show(item)));

        var buttons = cut.FindAll("button.quasar-icon-button");
        Assert.Equal<string?>(["Move A up", "Move A down", "Move B up", "Move B down"], buttons.Select(button => button.GetAttribute("title")), StringComparer.Ordinal);
        Assert.Equal(buttons.Select(button => button.GetAttribute("title")), buttons.Select(button => button.GetAttribute("aria-label")), StringComparer.Ordinal);
    }

    // ---- the stepper ----

    [Fact]
    public void AStepperWithButtonsAndNoHandlerWritesOneWarning()
    {
        var (context, log) = Logged();
        using var _ = context;

        using var cut = context.Render<QuasarStepper>(p => p
            .Add(x => x.Items, new[] { new QuasarStepItem("One"), new QuasarStepItem("Two") })
            .Add(x => x.ShowButtons, true));
        cut.Render(p => p
            .Add(x => x.Items, new[] { new QuasarStepItem("One"), new QuasarStepItem("Two") })
            .Add(x => x.ShowButtons, true));

        Assert.Equal(1, log.Entries.Count(line => line.Category == "QuasarStepper" && line.Level == LogLevel.Warning
            && line.Message.Contains("ActiveIndexChanged", StringComparison.Ordinal)));
    }

    [Fact]
    public void AStepperWithAHandlerOrWithoutButtonsWritesNoWarning()
    {
        var (context, log) = Logged();
        using var _ = context;

        using var withHandler = context.Render<QuasarStepper>(p => p
            .Add(x => x.Items, new[] { new QuasarStepItem("One") })
            .Add(x => x.ShowButtons, true)
            .Add(x => x.ActiveIndexChanged, EventCallback.Factory.Create<int>(this, _ => { })));
        using var withoutButtons = context.Render<QuasarStepper>(p => p.Add(x => x.Items, new[] { new QuasarStepItem("One") }));

        Assert.DoesNotContain(log.Entries, line => line.Category == "QuasarStepper" && line.Level == LogLevel.Warning);
    }
}
