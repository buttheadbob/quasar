using Xunit;

namespace Quasar.Tests.Ui;

// Removal guards for the page script and the stylesheet. The files are read without their comments and with white space
// collapsed, so a pin proves a rule has not been removed; it cannot show what the rule does, since the script and the
// stylesheet only run in a browser. The text reader the pins use is tested here too.
public sealed class QuasarFix5P5Tests
{
    private static Task<string> ScriptAsync() => QuasarSourceText.ReadCodeAsync("Quasar", "wwwroot", "quasar-ui.js");

    private static Task<string> StyleAsync() => QuasarSourceText.ReadCodeAsync("Quasar", "wwwroot", "quasar-ui.css");

    // ---- script ----

    [Fact]
    public async Task TheScriptTextPinsTheRowThatOwnsEscapeBeforeThePageHandlesTheKey()
    {
        var script = await ScriptAsync();

        Assert.Contains("const editingRowOfKey = new WeakMap(); document.addEventListener('keydown', (event) => { if (event.key !== 'Escape' || !(event.target instanceof Element)) return; const row = event.target.closest('[data-quasar-editing=\"true\"]'); if (row) editingRowOfKey.set(event, row); }, true);", script, StringComparison.Ordinal);
        Assert.Contains("return editingRowOfKey.get(event) ?? (event.target instanceof Element ? event.target.closest('[data-quasar-editing=\"true\"]') : null);", script, StringComparison.Ordinal);
        // The dialog also counts a key whose target left the dialog when the page rendered, if the row is still inside it.
        Assert.Contains("if (!(event.target instanceof Element && dialog.contains(event.target)) && !(editingRow && dialog.contains(editingRow))) return;", script, StringComparison.Ordinal);
        Assert.DoesNotContain("inEditingRow(", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheScriptTextPinsTheDroppingOfAContextMenuWaitingForTheRelease()
    {
        var script = await ScriptAsync();

        Assert.Contains("let cancelPendingMenu = null;", script, StringComparison.Ordinal);
        Assert.Contains("cancelPendingMenu = stopWaiting;", script, StringComparison.Ordinal);
        Assert.Contains("cancelPendingMenu?.(); if (pointerIsDown) {", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheScriptTextPinsTheCopyFallbackPreferringTheTopModalDialog()
    {
        var script = await ScriptAsync();
        var start = script.IndexOf("const copyHost = () => {", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var block = script[start..script.IndexOf("return document.body; };", start, StringComparison.Ordinal)];

        var stack = block.IndexOf("openModals[index].element", StringComparison.Ordinal);
        var byDocument = block.IndexOf("querySelectorAll('dialog:modal')", StringComparison.Ordinal);
        Assert.True(stack >= 0, "The copy host does not read the modal stack.");
        Assert.True(byDocument > stack, "The document order is only the fallback after the stack.");
    }

    [Fact]
    public async Task TheScriptTextPinsTheWindowingAnchorStartingFromTheItemOfTheLastScroll()
    {
        var script = await ScriptAsync();

        Assert.Contains("let item = watcher.anchorItem;", script, StringComparison.Ordinal);
        Assert.Contains("for (let before = neighbour(item, -1); before; before = neighbour(item, -1)) {", script, StringComparison.Ordinal);
        // The full list of drawn items is the fallback, so it is read after the walk from the last item.
        Assert.True(
            script.IndexOf("let item = watcher.anchorItem;", StringComparison.Ordinal) < script.IndexOf("for (const candidate of element.querySelectorAll('[data-quasar-win-index]')) {", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheScriptTextPinsTheDisclosureSummaryClickCancelledOnlyOutsideItsControls()
    {
        var script = await ScriptAsync();
        var razor = await File.ReadAllTextAsync(QuasarSourceText.RepositoryPath("Quasar.Ui.Abstractions", "Components", "Navigation", "QuasarDisclosure.razor"));

        Assert.Contains("const summary = target.closest('summary.quasar-disclosure-summary');", script, StringComparison.Ordinal);
        Assert.Contains("if (!summary) return; const kind = summaryControlKind(target, summary);", script, StringComparison.Ordinal);
        Assert.Contains("summary.dispatchEvent(new CustomEvent('quasardisclosuretoggle', { bubbles: true }));", script, StringComparison.Ordinal);
        Assert.Contains("onquasardisclosuretoggle=", razor, StringComparison.Ordinal);
        Assert.DoesNotContain("@onclick", razor, StringComparison.Ordinal);
        Assert.DoesNotContain("preventDefault", razor, StringComparison.Ordinal);
    }

    // ---- stylesheet ----

    [Fact]
    public async Task TheStylesheetTextPinsTheErrorFrameOnTheAlertBoxOnly()
    {
        var css = await StyleAsync();

        Assert.Contains(".quasar-form-errors { padding: 10px 12px; border: 1px solid var(--quasar-palette-lines-default); border-left: 3px solid var(--quasar-palette-lines-default);", css, StringComparison.Ordinal);
        Assert.Contains(".quasar-form-errors[role=\"alert\"] { border-color: var(--quasar-palette-error); color: var(--quasar-palette-error); }", css, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheStylesheetTextPinsTheSwitchTrackAndThumbByReadingDirection()
    {
        var css = await StyleAsync();

        Assert.Contains(".quasar-switch { position: relative; padding-inline-start: 44px;", css, StringComparison.Ordinal);
        Assert.Contains("position: absolute; inset-inline-start: 0; top: 50%; width: 36px;", css, StringComparison.Ordinal);
        Assert.Contains("top: 2px; inset-inline-start: 2px; width: 16px;", css, StringComparison.Ordinal);
        Assert.Contains(".quasar-switch input:checked + .quasar-switch-track:dir(rtl)::after { transform: translateX(-16px); }", css, StringComparison.Ordinal);
        Assert.DoesNotContain("padding-left: 44px", css, StringComparison.Ordinal);
    }

    // ---- the text reader ----

    [Fact]
    public void ABlockCommentKeepsItsLineBreaksInTheStrippedText()
    {
        var stripped = QuasarSourceText.Stripped("a { }\n/* one\n two\n three */\nb { }\n");

        Assert.Equal(5, stripped.Split('\n').Length - 1);
        Assert.Equal("b { }", stripped.Split('\n')[4]);
    }

    [Fact]
    public void ASlashAfterAKeywordStartsAPatternSoItsQuoteDoesNotOpenAString()
    {
        var code = QuasarSourceText.Code("const a = 1;\nreturn /'x/.test(s); // note\nconst b = 2;\n");

        Assert.DoesNotContain("note", code, StringComparison.Ordinal);
        Assert.Contains("return /'x/.test(s); const b = 2;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ADivisionAfterAnIdentifierIsNotAPattern()
    {
        var code = QuasarSourceText.Code("const half = total / 2; // note\nconst x = 'a';\n");

        Assert.DoesNotContain("note", code, StringComparison.Ordinal);
        Assert.Contains("const half = total / 2; const x = 'a';", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ADoubleSlashInsideAStylesheetUrlIsNotAComment()
    {
        var stripped = QuasarSourceText.Stripped("x { background: url(//cdn/x.png); color: red; }\ny { }\n");

        Assert.Equal("x { background: url(//cdn/x.png); color: red; }\ny { }\n", stripped);
    }

    [Fact]
    public void ACommentAfterAUrlStillGoes()
    {
        var stripped = QuasarSourceText.Stripped("x { background: url(a.png); } // note\ny { }\n");

        Assert.DoesNotContain("note", stripped, StringComparison.Ordinal);
    }

    // ---- the cancellation-token guard ----

    [Theory]
    [InlineData("await Js.InvokeVoidAsync(\"quasarUi.x\");")]
    [InlineData("await Js.InvokeVoidAsync(\"quasarUi.x\", 1);")]
    [InlineData("await _js.InvokeAsync<IReadOnlyList<string>>(\"quasarUi.x\", id);")]
    [InlineData("await JS.InvokeAsync<Dictionary<string, List<int>>>(name, 1);")]
    [InlineData("await Js.InvokeVoidAsync(name);")]
    public void ABrowserCallWithoutATokenIsFound(string call)
    {
        Assert.True(QuasarS1FixLeftTests.UncancelledBrowserCall.IsMatch(call), call);
    }

    [Theory]
    [InlineData("await Js.InvokeVoidAsync(\"quasarUi.x\", CancellationToken.None);")]
    [InlineData("await _js.InvokeAsync<IReadOnlyList<string>>(\"quasarUi.x\", CancellationToken.None, id);")]
    [InlineData("await JS.InvokeAsync<Dictionary<string, List<int>>>(name, CancellationToken.None, 1);")]
    [InlineData("await OnClick.InvokeAsync();")]
    [InlineData("await ValueChanged.InvokeAsync(value);")]
    public void ABrowserCallWithATokenAndAnEventCallbackAreNotFound(string call)
    {
        Assert.False(QuasarS1FixLeftTests.UncancelledBrowserCall.IsMatch(call), call);
    }
}
