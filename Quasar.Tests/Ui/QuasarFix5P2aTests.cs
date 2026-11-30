using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Quasar.Ui;
using Quasar.Ui.Components;
using Xunit;

namespace Quasar.Tests.Ui;

/// <summary>Forms, controls and feedback: the combobox with a struct model, the calendar rule and cache, the date range with
/// blank messages, the autocomplete suggestions and parameters, the chip group required word and the cached class strings.</summary>
public sealed class QuasarFix5P2aTests
{
    private static readonly string[] Commands = ["/save", "/say hello", "/stop", "/status"];

    private static Task<IEnumerable<string>> Search(string text, CancellationToken token) =>
        Task.FromResult(Commands.Where(c => c.StartsWith(text, StringComparison.Ordinal)));

    private static BunitContext Loose()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context;
    }

    private static IRenderedComponent<QuasarAutocomplete> RenderAutocomplete(
        BunitContext context,
        Action<ComponentParameterCollectionBuilder<QuasarAutocomplete>>? extra = null,
        Func<string, CancellationToken, Task<IEnumerable<string>>>? search = null)
    {
        return context.Render<QuasarAutocomplete>(parameters =>
        {
            parameters
                .Add(p => p.Id, "chat")
                .Add(p => p.Label, "Command")
                .Add(p => p.DebounceMilliseconds, 0)
                .Add(p => p.SearchAsync, search ?? Search);
            extra?.Invoke(parameters);
        });
    }

    private static object? Member(object instance, string name)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var property = instance.GetType().GetProperty(name, flags);
        if (property is not null)
            return property.GetValue(instance);
        var field = instance.GetType().GetField(name, flags);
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

    private struct Holder
    {
        public string? Choice;
    }

    private sealed class Page
    {
        public Holder State;
    }

    [Fact]
    public async Task AComboboxBoundToAMemberOfAStructDrawsAndLogsTheRefusedExpression()
    {
        using var capture = new QuasarTraceCapture();
        var page = new Page { State = new Holder { Choice = null } };
        await using var context = Loose();

        using var cut = context.Render<QuasarCombobox<string>>(p => p
            .Add(x => x.Label, "Pick")
            .Add(x => x.Items, [new QuasarOption<string>("a", "Alpha")])
            .Add(x => x.Value, page.State.Choice)
            .Add(x => x.ValueExpression, () => page.State.Choice));

        Assert.NotNull(cut.Find("input[role=combobox]"));
        Assert.Contains(capture.Messages, message => message.Contains("bound expression is not a property or field of a model", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACalendarKeepsItsMonthGridWhenWeekLabelIsAnEqualButNewString()
    {
        await using var context = Loose();
        using var cut = context.Render<QuasarCalendar>(p => p
            .Add(x => x.Value, new DateOnly(2026, 3, 10))
            .Add(x => x.ShowWeekNumbers, true)
            .Add(x => x.WeekLabel, new string("Week {0}".AsSpan())));
        var gridField = TestMembers.Field(typeof(QuasarCalendar), "_grid", BindingFlags.Instance | BindingFlags.NonPublic);
        var first = gridField.GetValue(cut.Instance);
        Assert.NotNull(first);

        cut.Render(p => p
            .Add(x => x.Value, new DateOnly(2026, 3, 10))
            .Add(x => x.ShowWeekNumbers, true)
            .Add(x => x.WeekLabel, new string("Week {0}".AsSpan())));

        Assert.Same(first, gridField.GetValue(cut.Instance));
    }

    [Fact]
    public async Task ACalendarWhoseRuleThrowsStillDrawsAndTreatsTheDaysAsNotAvailable()
    {
        using var capture = new QuasarTraceCapture();
        var picked = 0;
        await using var context = Loose();

        using var cut = context.Render<QuasarCalendar>(p => p
            .Add(x => x.Value, new DateOnly(2026, 3, 10))
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<DateOnly?>(this, _ => picked++))
            .Add(x => x.DisabledDate, _ => throw new InvalidOperationException("rule failed")));

        var days = cut.FindAll(".quasar-calendar-day");
        Assert.Equal(31, days.Count);
        Assert.All(days, day => Assert.Equal("true", day.GetAttribute("aria-disabled")));
        Assert.Contains(capture.Messages, message => message.Contains("DisabledDate rule threw", StringComparison.Ordinal));

        await cut.Find("button[id$='20260312']").ClickAsync(new MouseEventArgs());
        Assert.Equal(0, picked);
    }

    [Fact]
    public async Task ADateRangeWithBlankMessagesStillRefusesAnEndBeforeTheStartAndADisabledDate()
    {
        await using var context = Loose();
        using var order = context.Render<QuasarDateRangeField>(p => p
            .Add(x => x.Label, "Stay")
            .Add(x => x.OrderMessage, " ")
            .Add(x => x.Value, new QuasarDateRange(new DateOnly(2026, 5, 10), new DateOnly(2026, 5, 1))));
        await order.InvokeAsync(() => order.Instance.ValidateAsync());
        Assert.False(order.Instance.IsValid);
        Assert.Contains("The end date must not be before the start date.", order.Markup, StringComparison.Ordinal);

        using var disabled = context.Render<QuasarDateRangeField>(p => p
            .Add(x => x.Label, "Stay")
            .Add(x => x.DisabledMessage, string.Empty)
            .Add(x => x.DisabledDate, _ => true)
            .Add(x => x.Value, new QuasarDateRange(new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 2))));
        await disabled.InvokeAsync(() => disabled.Instance.ValidateAsync());
        Assert.False(disabled.Instance.IsValid);
        Assert.Contains("Choose dates that are available.", disabled.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAutocompleteDropsItsSuggestionsWhenThePageReplacesTheTextAndDownArrowSearchesTheNewText()
    {
        var searched = new List<string>();
        await using var context = QuasarFieldClock.Context(out var time);
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = RenderAutocomplete(context, null, async (text, token) =>
        {
            searched.Add(text);
            return await Search(text, token);
        });

        await cut.Find("input").InputAsync("/s");
        await cut.WaitForAssertionAsync(() => Assert.Equal(4, cut.FindAll("li[role=option]").Count));

        // The pause in typing commits the text; the page then puts other text in the field while no search runs.
        time.Advance(TimeSpan.FromSeconds(10));
        await QuasarFieldClock.SettleAsync(cut);
        cut.Render(p => p.Add(x => x.Value, "/sa"));
        Assert.Empty(cut.FindAll("li[role=option]"));
        Assert.Equal("false", cut.Find("input").GetAttribute("aria-expanded"));

        await cut.Find("input").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });

        await cut.WaitForAssertionAsync(() => Assert.Equal(2, cut.FindAll("li[role=option]").Count));
        Assert.Equal("/sa", searched[^1]);
    }

    [Fact]
    public async Task AnAutocompleteKeepsItsSuggestionsWhilePageEchoesTheTextTheUserTyped()
    {
        await using var context = Loose();
        using var cut = RenderAutocomplete(context);

        await cut.Find("input").InputAsync("/s");
        await cut.WaitForAssertionAsync(() => Assert.Equal(4, cut.FindAll("li[role=option]").Count));

        cut.Render(p => p.Add(x => x.Value, "/s"));

        Assert.Equal(4, cut.FindAll("li[role=option]").Count);
    }

    [Fact]
    public async Task SearchingContentReplacesTheSearchingTextWhileASlowSearchRuns()
    {
        var release = new TaskCompletionSource<IEnumerable<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var context = Loose();
        using var cut = RenderAutocomplete(
            context,
            p => p.Add(x => x.SearchingDelay, 0).Add(x => x.SearchingContent, (RenderFragment)(b => b.AddMarkupContent(0, "<i>Please wait</i>"))),
            (text, token) => release.Task.WaitAsync(QuasarTestWait.Gate, token));

        var typing = cut.Find("input").InputAsync("/s");

        await cut.WaitForAssertionAsync(() => Assert.Equal("Please wait", cut.Find("li.is-searching i").TextContent));
        Assert.DoesNotContain("Searching...", cut.Find("li.is-searching").TextContent, StringComparison.Ordinal);
        release.SetResult(Commands);
        await typing.WaitAsync(QuasarTestWait.Gate, TimeProvider.System);
    }

    [Fact]
    public async Task EmptySearchingTextHidesTheSearchingRow()
    {
        var release = new TaskCompletionSource<IEnumerable<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var context = Loose();
        using var cut = RenderAutocomplete(
            context,
            p => p.Add(x => x.SearchingDelay, 0).Add(x => x.SearchingText, string.Empty),
            async (text, token) =>
            {
                started.TrySetResult();
                return await release.Task.WaitAsync(QuasarTestWait.Gate, token);
            });

        var typing = cut.Find("input").InputAsync("/s");
        await started.Task.WaitAsync(QuasarTestWait.Gate, TimeProvider.System);
        await cut.InvokeAsync(() => { });

        Assert.Empty(cut.FindAll("li.is-searching"));
        release.SetResult(Commands);
        await typing.WaitAsync(QuasarTestWait.Gate, TimeProvider.System);
    }

    [Fact]
    public async Task MoreContentReplacesTheMoreTextAndEmptyMoreTextHidesTheRow()
    {
        await using var context = Loose();
        using var custom = RenderAutocomplete(context, p => p
            .Add(x => x.MaxItems, 2)
            .Add(x => x.MoreContent, (RenderFragment)(b => b.AddMarkupContent(0, "<b>Narrow it down</b>"))));
        await custom.Find("input").InputAsync("/s");
        await custom.WaitForAssertionAsync(() => Assert.Equal("Narrow it down", custom.Find("li.is-more b").TextContent));
        Assert.DoesNotContain("More results", custom.Find("li.is-more").TextContent, StringComparison.Ordinal);

        using var hidden = RenderAutocomplete(context, p => p.Add(x => x.MaxItems, 2).Add(x => x.MoreText, string.Empty));
        await hidden.Find("input").InputAsync("/s");
        await hidden.WaitForAssertionAsync(() => Assert.Equal(2, hidden.FindAll("li[role=option]").Count));
        Assert.Empty(hidden.FindAll("li.is-more"));
    }

    [Fact]
    public async Task ItemTemplateDrawsEachOptionInsideItsOptionRow()
    {
        await using var context = Loose();
        using var cut = RenderAutocomplete(context, p => p
            .Add(x => x.ItemTemplate, item => (RenderFragment)(b => b.AddMarkupContent(0, "<em>" + item + "</em>"))));

        await cut.Find("input").InputAsync("/st");

        await cut.WaitForAssertionAsync(() =>
        {
            Assert.Equal(2, cut.FindAll("li[role=option]").Count);
            Assert.Equal("/stop", cut.Find("li[role=option] em").TextContent);
        });
    }

    [Fact]
    public async Task AFailedSearchWithEmptyFailedTextLeavesTheListClosed()
    {
        using var capture = new QuasarTraceCapture();
        await using var context = Loose();
        using var cut = RenderAutocomplete(
            context,
            p => p.Add(x => x.FailedText, string.Empty),
            (text, token) => throw new InvalidOperationException("search failed"));

        await cut.Find("input").InputAsync("/s");

        Assert.Contains(capture.Messages, message => message.Contains("its search threw", StringComparison.Ordinal));
        Assert.Equal("false", cut.Find("input").GetAttribute("aria-expanded"));
        Assert.Empty(cut.FindAll("li.is-failed"));
    }

    [Fact]
    public async Task ARequiredChipGroupNamesTheRequirementForAssistiveTechnology()
    {
        await using var context = Loose();
        using var cut = context.Render<QuasarChipGroup<string>>(p => p
            .Add(x => x.Label, "Tags")
            .Add(x => x.Required, true)
            .Add(x => x.Items, [new QuasarOption<string>("a", "Alpha")]));

        var label = cut.Find(".quasar-input-label");
        Assert.Equal("required", label.QuerySelector(".quasar-sr-only")?.TextContent);
        Assert.Equal("true", label.QuerySelector(".quasar-input-required")?.GetAttribute("aria-hidden"));
    }

    [Fact]
    public async Task TheCachedClassStringsFollowTheirInputs()
    {
        await using var context = Loose();

        using var chip = context.Render<QuasarChip>(p => p.Add(x => x.Size, QuasarSize.Small).Add(x => x.Class, "one"));
        var before = chip.Find(".quasar-chip").ClassName;
        chip.Render(p => p.Add(x => x.Size, QuasarSize.Large).Add(x => x.Class, "two"));
        Assert.NotEqual(before, chip.Find(".quasar-chip").ClassName, StringComparer.Ordinal);
        Assert.Contains("two", chip.Find(".quasar-chip").ClassList, StringComparer.Ordinal);
        Assert.DoesNotContain("one", chip.Find(".quasar-chip").ClassList, StringComparer.Ordinal);
        ReadAgainGivesTheSameObject(chip.Instance, "CssClass");

        using var badge = context.Render<QuasarBadge>(p => p.Add(x => x.Count, 150).Add(x => x.Label, "alerts"));
        Assert.Equal("99+", badge.Find(".quasar-badge").TextContent);
        ReadAgainGivesTheSameObject(badge.Instance, "DisplayText");
        ReadAgainGivesTheSameObject(badge.Instance, "BadgeClass");
        badge.Render(p => p.Add(x => x.Count, 7).Add(x => x.Label, "alerts").Add(x => x.Inline, true));
        Assert.Equal("7", badge.Find(".quasar-badge").TextContent);
        Assert.Contains("is-inline", badge.Find(".quasar-badge").ClassList, StringComparer.Ordinal);

        using var spinner = context.Render<QuasarSpinner>(p => p.Add(x => x.Label, "Loading"));
        Assert.Contains("is-indeterminate", spinner.Find(".quasar-spinner").ClassList, StringComparer.Ordinal);
        spinner.Render(p => p.Add(x => x.Label, "Loading").Add(x => x.Value, 50.0));
        Assert.DoesNotContain("is-indeterminate", spinner.Find(".quasar-spinner").ClassList, StringComparer.Ordinal);
        Assert.Equal("31.42", spinner.Find(".quasar-spinner-arc").GetAttribute("stroke-dashoffset"));
        ReadAgainGivesTheSameObject(spinner.Instance, "CssClass");
        ReadAgainGivesTheSameObject(spinner.Instance, "Offset");

        using var skeleton = context.Render<QuasarSkeleton>(p => p.Add(x => x.Width, "10rem"));
        Assert.Contains("width:10rem", skeleton.Markup, StringComparison.Ordinal);
        skeleton.Render(p => p.Add(x => x.Width, "5rem").Add(x => x.Height, "2rem"));
        Assert.Contains("width:5rem;height:2rem", skeleton.Markup, StringComparison.Ordinal);
        ReadAgainGivesTheSameObject(skeleton.Instance, "InlineStyle");
    }
}
