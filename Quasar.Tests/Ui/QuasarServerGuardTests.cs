using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Quasar.Ui.Components;
using Xunit;

namespace Quasar.Tests.Ui;

/// <summary>
/// The server enforces what the markup only shows: a disabled or read-only field, a disabled option, a disabled button
/// and a length limit. On Blazor Server any rendered handler can be called with a forged event, so these tests call the
/// handler directly through the renderer, the way a forged event arrives, instead of through bUnit's helpers, which
/// refuse to fire on a disabled element.
/// </summary>
public sealed class QuasarServerGuardTests
{
    private static readonly QuasarOption<string>[] Options =
    [
        new("a", "Alpha"),
        new("b", "Bravo") { Disabled = true },
        new("c", "Charlie"),
    ];

    // Calls the element's own handler for the event with the given arguments, as a forged event from the browser would.
    // Only the element's own attributes are read: a container's descendants draw their own handlers.
    internal static Task ForgeAsync<TComponent>(BunitContext context, IRenderedComponent<TComponent> cut, IElement element, string eventName, EventArgs args)
        where TComponent : IComponent
    {
        foreach (var attribute in element.Attributes)
        {
            if (!attribute.Name.StartsWith("blazor:", StringComparison.Ordinal)
                || !string.Equals(attribute.Name["blazor:".Length..], eventName, StringComparison.Ordinal))
                continue;

            var id = ulong.Parse(attribute.Value, NumberStyles.None, CultureInfo.InvariantCulture);
            return cut.InvokeAsync(() => context.Renderer.DispatchEventAsync(id, new EventFieldInfo(), args));
        }

        throw new InvalidOperationException($"The element has no {eventName} handler.");
    }

    [Fact]
    public async Task ADisabledTextFieldTakesNoValueFromAForgedChange()
    {
        var raised = 0;
        await using var context = new BunitContext();
        using var cut = context.Render<QuasarTextField>(parameters => parameters
            .Add(p => p.Value, "start")
            .Add(p => p.Disabled, true)
            .Add(p => p.ValueChanged, EventCallback.Factory.Create<string>(this, _ => raised++)));

        await ForgeAsync(context, cut, cut.Find("input"), "onchange", new ChangeEventArgs { Value = "forged" });

        Assert.Equal(0, raised);
    }

    [Fact]
    public async Task AReadOnlyTextFieldTakesNoValueFromAChange()
    {
        var raised = 0;
        await using var context = new BunitContext();
        using var cut = context.Render<QuasarTextField>(parameters => parameters
            .Add(p => p.Value, "start")
            .Add(p => p.ReadOnly, true)
            .Add(p => p.ValueChanged, EventCallback.Factory.Create<string>(this, _ => raised++)));

        await ForgeAsync(context, cut, cut.Find("input"), "onchange", new ChangeEventArgs { Value = "forged" });

        Assert.Equal(0, raised);
    }

    [Fact]
    public async Task AnEnabledTextFieldStillTakesTheValue()
    {
        string? value = null;
        await using var context = new BunitContext();
        using var cut = context.Render<QuasarTextField>(parameters => parameters
            .Add(p => p.Value, "start")
            .Add(p => p.ValueChanged, EventCallback.Factory.Create<string>(this, text => value = text)));

        await ForgeAsync(context, cut, cut.Find("input"), "onchange", new ChangeEventArgs { Value = "typed" });

        Assert.Equal("typed", value);
    }

    [Fact]
    public async Task MaxLengthHoldsForAValueLongerThanTheBrowserWouldAllow()
    {
        string? value = null;
        await using var context = new BunitContext();
        using var cut = context.Render<QuasarTextField>(parameters => parameters
            .Add(p => p.MaxLength, 5)
            .Add(p => p.ValueChanged, EventCallback.Factory.Create<string>(this, text => value = text)));

        await ForgeAsync(context, cut, cut.Find("input"), "onchange", new ChangeEventArgs { Value = "abcdefgh" });

        Assert.Equal("abcde", value);
    }

    [Fact]
    public async Task ASelectRefusesADisabledOption()
    {
        var raised = 0;
        await using var context = new BunitContext();
        using var cut = context.Render<QuasarSelect<string>>(parameters => parameters
            .Add(p => p.Items, Options)
            .Add(p => p.Value, "a")
            .Add(p => p.ValueChanged, EventCallback.Factory.Create<string>(this, _ => raised++)));

        await ForgeAsync(context, cut, cut.Find("select"), "onchange", new ChangeEventArgs { Value = "1" });
        Assert.Equal(0, raised);

        await ForgeAsync(context, cut, cut.Find("select"), "onchange", new ChangeEventArgs { Value = "2" });
        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task ARadioGroupRefusesADisabledOption()
    {
        var raised = 0;
        await using var context = new BunitContext();
        using var cut = context.Render<QuasarRadioGroup<string>>(parameters => parameters
            .Add(p => p.Items, Options)
            .Add(p => p.Value, "a")
            .Add(p => p.ValueChanged, EventCallback.Factory.Create<string>(this, _ => raised++)));

        await ForgeAsync(context, cut, cut.FindAll("input[type=radio]")[1], "onchange", new ChangeEventArgs { Value = "on" });
        Assert.Equal(0, raised);

        // The positive control: a forged change on an enabled option is taken, so the zero above is the disabled option.
        await ForgeAsync(context, cut, cut.FindAll("input[type=radio]")[2], "onchange", new ChangeEventArgs { Value = "on" });
        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task AMultiSelectRefusesADisabledOption()
    {
        var raised = 0;
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        using var cut = context.Render<QuasarMultiSelect<string>>(parameters => parameters
            .Add(p => p.Items, Options)
            .Add(p => p.Value, (IReadOnlyList<string>)["a"])
            .Add(p => p.ValueChanged, EventCallback.Factory.Create<IReadOnlyList<string>>(this, _ => raised++)));

        await ForgeAsync(context, cut, cut.FindAll(".quasar-multiselect-options input[type=checkbox]")[1], "onchange", new ChangeEventArgs { Value = true });
        Assert.Equal(0, raised);

        // The positive control: a forged tick on an enabled option is taken, so the zero above is the disabled option.
        await ForgeAsync(context, cut, cut.FindAll(".quasar-multiselect-options input[type=checkbox]")[2], "onchange", new ChangeEventArgs { Value = true });
        Assert.Equal(1, raised);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ADisabledOrBusyButtonHasNoClickHandler(bool disabled, bool loading)
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarButton>(parameters => parameters
            .Add(p => p.Disabled, disabled)
            .Add(p => p.Loading, loading)
            .Add(p => p.OnClick, EventCallback.Factory.Create(this, () => { })));

        Assert.DoesNotContain("blazor:onclick=", cut.Find("button").OuterHtml, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEnabledButtonKeepsItsClickHandler()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarButton>(parameters => parameters
            .Add(p => p.OnClick, EventCallback.Factory.Create(this, () => { })));

        Assert.Contains("blazor:onclick", cut.Find("button").OuterHtml, StringComparison.Ordinal);
    }

    [Fact]
    public void ADisabledListItemHasNoClickHandler()
    {
        using var context = new BunitContext();
        using var cut = context.Render<QuasarListItem>(parameters => parameters
            .Add(p => p.Disabled, true)
            .Add(p => p.OnClick, EventCallback.Factory.Create(this, () => { })));

        Assert.DoesNotContain("blazor:onclick", cut.Find("button").OuterHtml, StringComparison.Ordinal);
    }

    private sealed record Row(string Name);

    private static readonly Row[] Rows = [.. Enumerable.Range(1, 60).Select(index => new Row("Row" + index.ToString(CultureInfo.InvariantCulture)))];

    [Fact]
    public void ACompareTableLogsAndIgnoresTheParametersItDoesNotUse()
    {
        using var capture = new QuasarTraceCapture();
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var exception = Record.Exception(() =>
        {
            using var rendered = context.Render<QuasarCompareTable<Row>>(parameters => parameters
                .Add(p => p.Items, Rows)
                .Add(p => p.RowClass, _ => "x"));
        });

        Assert.Null(exception);
        Assert.Contains(capture.Messages, line => line.Contains("QuasarCompareTable does not use", StringComparison.Ordinal)
            && line.Contains("RowClass", StringComparison.Ordinal));
    }
}
