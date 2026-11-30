using Bunit;
using Microsoft.AspNetCore.Components;
using Quasar.Ui.Components;
using Xunit;

namespace Quasar.Tests.Ui;

// A click on a disclosure summary is handled by the page script, which cancels the browser's toggle and raises
// quasardisclosuretoggle; the component only follows that event. These tests cover the component side; the script's own
// click rules are pinned as text here and run in a browser, where tests/Quasar.Wasm.PluginChecks/browser.test.mjs opens a
// disclosure by clicking its summary.
public sealed class QuasarFix5D1Tests
{
    private static Task<string> ScriptAsync() => QuasarSourceText.ReadCodeAsync("Quasar", "wwwroot", "quasar-ui.js");

    [Fact]
    public async Task AClickEventOnTheSummaryDoesNotToggleTheComponent()
    {
        var changes = new List<bool>();
        await using var context = new QuasarBunitContext();
        using var cut = context.Render<QuasarDisclosure>(p => p
            .Add(x => x.Summary, "More")
            .Add(x => x.OpenChanged, EventCallback.Factory.Create<bool>(this, changes.Add)));

        await Assert.ThrowsAsync<MissingEventHandlerException>(() => cut.Find("summary").ClickAsync());

        Assert.Empty(changes);
        Assert.False(cut.Find("details").HasAttribute("open"));
    }

    [Fact]
    public void EachToggleRequestFromTheScriptChangesTheStateOnceAndRaisesOpenChanged()
    {
        var changes = new List<bool>();
        using var context = new QuasarBunitContext();
        using var cut = context.Render<QuasarDisclosure>(p => p
            .Add(x => x.Summary, "More")
            .Add(x => x.OpenChanged, EventCallback.Factory.Create<bool>(this, changes.Add)));

        cut.Find("summary").TriggerEvent("onquasardisclosuretoggle", EventArgs.Empty);
        Assert.Equal([true], changes);
        Assert.True(cut.Find("details").HasAttribute("open"));
        Assert.Equal("true", cut.Find("details").GetAttribute("data-quasar-open"));

        cut.Find("summary").TriggerEvent("onquasardisclosuretoggle", EventArgs.Empty);
        Assert.Equal([true, false], changes);
        Assert.False(cut.Find("details").HasAttribute("open"));
    }

    [Fact]
    public void AToggleRequestOnAnAccordionMemberClosesTheOtherAndBothReportTheirChange()
    {
        var first = new List<bool>();
        var second = new List<bool>();
        using var context = new QuasarBunitContext();
        using var cut = context.Render<QuasarAccordion>(p => p.AddChildContent(builder =>
        {
            builder.OpenComponent<QuasarDisclosure>(0);
            builder.AddComponentParameter(1, nameof(QuasarDisclosure.Summary), "One");
            builder.AddComponentParameter(2, nameof(QuasarDisclosure.OpenChanged), EventCallback.Factory.Create<bool>(this, first.Add));
            builder.CloseComponent();
            builder.OpenComponent<QuasarDisclosure>(3);
            builder.AddComponentParameter(4, nameof(QuasarDisclosure.Summary), "Two");
            builder.AddComponentParameter(5, nameof(QuasarDisclosure.OpenChanged), EventCallback.Factory.Create<bool>(this, second.Add));
            builder.CloseComponent();
        }));

        cut.FindAll("summary")[0].TriggerEvent("onquasardisclosuretoggle", EventArgs.Empty);
        cut.FindAll("summary")[1].TriggerEvent("onquasardisclosuretoggle", EventArgs.Empty);

        Assert.Equal([true, false], first);
        Assert.Equal([true], second);
        var details = cut.FindAll("details");
        Assert.False(details[0].HasAttribute("open"));
        Assert.True(details[1].HasAttribute("open"));
    }

    [Fact]
    public async Task TheScriptTextPinsTheClickRulesThatLeaveSummaryControlsAndDragSelectionsAlone()
    {
        var script = await ScriptAsync();

        // The whole selector lists and the whole checks, so a part that also occurs elsewhere in the file cannot stand in
        // for them.
        Assert.Contains("const nativeControls = 'a[href], button, input, select, textarea, label, audio[controls], video[controls], [contenteditable]:not([contenteditable=\"false\"])';", script, StringComparison.Ordinal);
        Assert.Contains("const customControls = '[role=\"button\"], [role=\"link\"], [role=\"checkbox\"], [role=\"switch\"], [role=\"menuitem\"], [role=\"tab\"]';", script, StringComparison.Ordinal);
        Assert.Contains("if (node.matches(nativeControls)) return 'native';", script, StringComparison.Ordinal);
        Assert.Contains("if (node.matches(customControls) || (node.hasAttribute('tabindex') && node.tabIndex >= 0)) kind = 'custom';", script, StringComparison.Ordinal);

        // A custom control's click is cancelled so the browser does not toggle, but raises no request; a native control's is not.
        Assert.Contains("if (kind === 'native') return; event.preventDefault(); if (kind === 'custom') return;", script, StringComparison.Ordinal);

        // The browser's toggle is cancelled first, then a selection made by dragging ends the click without a request. Only
        // the summary's own click listener is searched, not the first matching line anywhere in the file.
        var raise = script.IndexOf("summary.dispatchEvent(new CustomEvent('quasardisclosuretoggle'", StringComparison.Ordinal);
        Assert.True(raise >= 0, "The summary click listener does not raise the toggle request.");
        var click = script.LastIndexOf("document.addEventListener('click', (event) => {", raise, StringComparison.Ordinal);
        Assert.True(click >= 0, "The toggle request is not raised from a click listener.");
        var block = script[click..raise];
        var cancel = block.IndexOf("event.preventDefault();", StringComparison.Ordinal);
        var selection = block.IndexOf("!pressed && summarySelected(summary)", StringComparison.Ordinal);
        Assert.True(cancel >= 0, "The summary click listener does not cancel the browser's toggle.");
        Assert.True(selection >= 0, "The summary click listener does not check a drag selection.");
        Assert.True(selection > cancel, "The selection check runs only after the browser's toggle is cancelled.");
    }
}
