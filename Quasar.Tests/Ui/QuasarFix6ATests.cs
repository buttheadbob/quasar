using System.Collections;
using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Quasar.Ui;
using Quasar.Ui.Components;
using Xunit;

namespace Quasar.Tests.Ui;

/// <summary>
/// The stage-2 deep-review fixes of the native controls (kit-1 and kit-2): names that an extra attribute could replace, an
/// empty or null text that used to throw or draw an empty name, per-render work kept between renders, and values read from a
/// list the page changed under the control.
/// </summary>
public sealed class QuasarFix6ATests
{
    private static BunitContext Loose()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context;
    }

    private static readonly QuasarOption<int>[] Three =
        [new(1, "One"), new(2, "Two"), new(3, "Three")];

    private static QuasarValidator<int> Held(TaskCompletionSource<QuasarValidationResult> gate) =>
        async (_, token) => await gate.Task.WaitAsync(QuasarTestWait.Gate, TimeProvider.System, token);

    private static int Occurrences(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
            count++;

        return count;
    }

    // ---- kit-1-1: an option whose Text is null ----

    [Fact]
    public void AnOptionWithoutTextIsDrawnWithAnEmptyTextInsteadOfThrowing()
    {
        using var capture = new QuasarTraceCapture();
        using var context = Loose();
        using var cut = context.Render<QuasarCombobox<int>>(p => p
            .Add(x => x.Value, 1)
            .Add(x => x.Items, new[] { new QuasarOption<int>(1, "One"), new QuasarOption<int>(2, null!) }));

        Assert.Equal("One", cut.Find("input").GetAttribute("value"));
        Assert.Contains(capture.Messages, message => message.Contains("an option has no Text", StringComparison.Ordinal));
    }

    // ---- kit-1-2: an href passed as an extra attribute in another letter case ----

    [Fact]
    public void AnExtraHrefIsRemovedInAnyLetterCase()
    {
        using var context = Loose();
        var extras = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["HREF"] = "javascript:alert(1)",
            ["data-test"] = "kept",
        };

        var rest = QuasarAttributes.WithoutHref(extras);

        Assert.NotNull(rest);
        Assert.DoesNotContain(rest!.Keys, key => string.Equals(key, "href", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("kept", rest["data-test"]);

        // Without an address the caller's own dictionary is used as it is, so a steady render copies nothing.
        var plain = new Dictionary<string, object>(StringComparer.Ordinal) { ["data-test"] = "kept" };
        Assert.Same(plain, QuasarAttributes.WithoutHref(plain));
    }

    [Fact]
    public async Task TheNavigableLinkOfAButtonDrawsItsAddressWithoutTheExtrasAddress()
    {
        // The rendered markup cannot show this: a differently-cased extra reaches a component as its own parameter, and the
        // browser effect is an attribute order on a later render. The markup and the helper it uses are pinned instead.
        var razor = await QuasarSourceText.ReadCodeAsync(
            "Quasar.Ui.Abstractions", "Components", "Controls", "QuasarButton.razor");

        Assert.Contains("@attributes=\"LinkAttributes\"", razor, StringComparison.Ordinal);
        Assert.Contains("LinkAttributes => QuasarAttributes.WithoutHref(", razor, StringComparison.Ordinal);
    }

    // ---- kit-1-3: the control's own attributes win in any letter case ----

    [Fact]
    public async Task TheKitsOwnAttributesWinWhateverLetterCaseThePageUsed()
    {
        await using var context = Loose();

        using var avatar = context.Render<QuasarAvatar>(p => p
            .Add(x => x.Name, "Ann")
            .AddUnmatched("ROLE", "presentation")
            .AddUnmatched("ARIA-LABEL", "Someone else"));
        var face = avatar.Find("span.quasar-avatar");
        Assert.Equal("img", face.GetAttribute("role"));
        Assert.Equal("Ann", face.GetAttribute("aria-label"));

        using var spinner = context.Render<QuasarSpinner>(p => p
            .Add(x => x.Label, "Loading")
            .AddUnmatched("ARIA-LABEL", "page"));
        Assert.Equal("Loading", spinner.Find("span.quasar-spinner").GetAttribute("aria-label"));

        using var progress = context.Render<QuasarProgress>(p => p
            .Add(x => x.Label, "Load")
            .Add(x => x.ValueText, "half")
            .AddUnmatched("ARIA-VALUETEXT", "theirs"));
        Assert.Equal("half", progress.Find("progress").GetAttribute("aria-valuetext"));

        using var calendar = context.Render<QuasarCalendar>(p => p.AddUnmatched("ROLE", "region"));
        Assert.Equal("group", calendar.Find("div.quasar-calendar").GetAttribute("role"));

        using var checkbox = context.Render<QuasarCheckbox>(p => p
            .AddUnmatched("TYPE", "text")
            .AddUnmatched("CHECKED", "checked"));
        var box = checkbox.Find("input");
        Assert.Equal("checkbox", box.GetAttribute("type"));
        Assert.False(box.HasAttribute("checked"));

        using var autocomplete = context.Render<QuasarAutocomplete>(p => p
            .AddUnmatched("ROLE", "textbox")
            .AddUnmatched("TYPE", "search"));
        var input = autocomplete.Find("input");
        Assert.Equal("combobox", input.GetAttribute("role"));
        Assert.Equal("text", input.GetAttribute("type"));

        using var skeleton = context.Render<QuasarSkeleton>(p => p.AddUnmatched("ARIA-HIDDEN", "false"));
        Assert.Equal("true", skeleton.Find("span.quasar-skeleton").GetAttribute("aria-hidden"));

        // The own names are removed by the helper in any letter case, and the caller's dictionary is used as it is when none
        // of them is there.
        var extras = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["ROLE"] = "presentation",
            ["ARIA-LABEL"] = "Someone else",
            ["data-test"] = "kept",
        };
        var rest = QuasarAttributes.WithoutNames(extras, ["class", "role", "aria-label"]);
        Assert.NotNull(rest);
        Assert.Equal("kept", Assert.Single(rest!).Value);
        Assert.Same(extras, QuasarAttributes.WithoutNames(extras, ["tabindex"]));

        // The controls draw their extras through that helper (the rendered DOM keeps the control's value in a test, so the
        // markup that applies it is pinned).
        var avatarRazor = await QuasarSourceText.ReadCodeAsync("Quasar.Ui.Abstractions", "Components", "Controls", "QuasarAvatar.razor");
        Assert.Contains("@attributes=\"OwnAttributes\"", avatarRazor, StringComparison.Ordinal);
        Assert.Contains("WithoutNames(AdditionalAttributes, OwnedNames)", avatarRazor, StringComparison.Ordinal);
        var calendarRazor = await QuasarSourceText.ReadCodeAsync("Quasar.Ui.Abstractions", "Components", "Forms", "QuasarCalendar.razor");
        Assert.Contains("@attributes=\"OwnAttributes\"", calendarRazor, StringComparison.Ordinal);
    }

    // ---- kit-1-4: an empty name parameter ----

    [Fact]
    public void AnEmptyNameParameterIsNotDrawnAsAnEmptyAriaLabel()
    {
        using var context = Loose();

        using var chip = context.Render<QuasarChip>(p => p
            .Add(x => x.CloseLabel, string.Empty)
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => { }))
            .Add(x => x.ChildContent, (RenderFragment)(builder => builder.AddContent(0, "Alpha"))));
        var close = chip.Find("button.quasar-chip-close");
        Assert.Null(close.GetAttribute("aria-label"));
        Assert.NotNull(close.GetAttribute("aria-labelledby"));

        using var progress = context.Render<QuasarProgress>(p => p
            .Add(x => x.Label, "Load")
            .Add(x => x.ValueText, string.Empty));
        Assert.Null(progress.Find("progress").GetAttribute("aria-valuetext"));

        using var calendar = context.Render<QuasarCalendar>(p => p.Add(x => x.Label, string.Empty));
        Assert.Null(calendar.Find("div.quasar-calendar").GetAttribute("aria-label"));

        using var picker = context.Render<QuasarColorPicker>(p => p.Add(x => x.PickerLabel, string.Empty));
        Assert.Null(picker.Find("input[type=color]").GetAttribute("aria-label"));

        using var group = context.Render<QuasarAvatarGroup>(p => p
            .Add(x => x.Label, "Team")
            .Add(x => x.Extra, 2)
            .Add(x => x.ExtraLabel, string.Empty));
        Assert.Equal("2 more", group.Find("span.quasar-avatar-more").GetAttribute("aria-label"));

        using var notice = context.Render<QuasarInlineNotice>(p => p
            .Add(x => x.CloseLabel, string.Empty)
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => { })));
        Assert.Null(notice.Find("button.quasar-notice-close").GetAttribute("aria-label"));
    }

    // ---- kit-1-5: ids built once ----

    [Fact]
    public void TheHintAndMessageIdsAreTheSameOnEveryRender()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarTextField>(p => p
            .Add(x => x.Id, "name")
            .Add(x => x.Label, "Name")
            .Add(x => x.Hint, "Your name")
            .Add(x => x.ErrorText, "Bad name")
            .Add(x => x.Value, string.Empty));

        var described = cut.Find("input").GetAttribute("aria-describedby");
        Assert.Equal("name-hint name-messages", described);
        Assert.Equal("name-hint", cut.Find("#name-hint").GetAttribute("id"));
        Assert.Equal("name-messages", cut.Find("#name-messages").GetAttribute("id"));

        cut.Render(p => p
            .Add(x => x.Id, "name")
            .Add(x => x.Label, "Name")
            .Add(x => x.Hint, "Your name")
            .Add(x => x.ErrorText, "Bad name")
            .Add(x => x.Value, string.Empty));

        Assert.Equal("name-hint", cut.Find("#name-hint").GetAttribute("id"));
        Assert.Equal("name-messages", cut.Find("#name-messages").GetAttribute("id"));
        Assert.Equal(described, cut.Find("input").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void TheChipIdsAreTheSameOnEveryRender()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarChip>(p => p
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => { }))
            .Add(x => x.ChildContent, (RenderFragment)(builder => builder.AddContent(0, "Alpha"))));
        var text = cut.Find("span.quasar-chip-text").GetAttribute("id");
        var close = cut.Find("button.quasar-chip-close").GetAttribute("id");
        Assert.NotNull(text);
        Assert.NotNull(close);

        cut.Render(p => p
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => { }))
            .Add(x => x.ChildContent, (RenderFragment)(builder => builder.AddContent(0, "Alpha"))));

        Assert.Equal(text, cut.Find("span.quasar-chip-text").GetAttribute("id"));
        Assert.Equal(close, cut.Find("button.quasar-chip-close").GetAttribute("id"));
    }

    // ---- kit-1-6: one handler per item, not per render ----

    [Fact]
    public void TheChipGroupKeepsItsChipHandlersAcrossRenders()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarChipGroup<int>>(p => p.Add(x => x.Items, Three));
        var before = cut.FindComponents<QuasarChip>().Select(chip => chip.Instance.OnClick).ToArray();
        Assert.Equal(3, before.Length);
        Assert.All(before, callback => Assert.True(callback.HasDelegate));

        cut.Render(p => p.Add(x => x.Items, Three));

        var after = cut.FindComponents<QuasarChip>().Select(chip => chip.Instance.OnClick).ToArray();
        for (var index = 0; index < before.Length; index++)
            Assert.Equal(before[index], after[index]);
    }

    [Fact]
    public async Task TheColourSwatchesKeepTheirHandlersAndStillPick()
    {
        var raised = new List<QuasarColor>();
        var swatches = new[] { "#ff0000", "#00ff00" };
        await using var context = Loose();
        using var cut = context.Render<QuasarColorPicker>(p => p
            .Add(x => x.Swatches, swatches)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<QuasarColor>(this, raised.Add)));
        var before = cut.FindAll("button.quasar-colorpick-swatch").Select(button => button.GetAttribute("blazor:onclick")).ToArray();
        Assert.Equal(2, before.Length);
        Assert.All(before, id => Assert.False(string.IsNullOrEmpty(id)));

        cut.Render(p => p
            .Add(x => x.Swatches, swatches)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<QuasarColor>(this, raised.Add)));

        Assert.Equal(before, cut.FindAll("button.quasar-colorpick-swatch").Select(button => button.GetAttribute("blazor:onclick")).ToArray());
        await cut.FindAll("button.quasar-colorpick-swatch")[0].ClickAsync(new MouseEventArgs());
        Assert.Equal(QuasarColor.Parse("#ff0000"), Assert.Single(raised));
    }

    // ---- kit-1-7: the spinner's offset ----

    [Fact]
    public void TheSpinnerKeepsItsOffsetForAnUnchangedValueAndFollowsANewOne()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarSpinner>(p => p
            .Add(x => x.Label, "Progress")
            .Add(x => x.Value, 25));
        var offset = cut.Find("circle.quasar-spinner-arc").GetAttribute("stroke-dashoffset");

        cut.Render(p => p.Add(x => x.Label, "Progress").Add(x => x.Value, 25));
        Assert.Equal(offset, cut.Find("circle.quasar-spinner-arc").GetAttribute("stroke-dashoffset"));

        cut.Render(p => p.Add(x => x.Label, "Progress").Add(x => x.Value, 75));
        var changed = cut.Find("circle.quasar-spinner-arc").GetAttribute("stroke-dashoffset");
        Assert.NotEqual(offset, changed, StringComparer.Ordinal);
        Assert.Equal(
            (62.83 * (1 - 75 / 100.0)).ToString("0.##", CultureInfo.InvariantCulture),
            changed);
    }

    // ---- kit-1-8: a list changed in place ----

    [Fact]
    public void AChipGroupFollowsItsSelectionListChangedInPlace()
    {
        var selected = new List<int> { 1 };
        using var context = Loose();
        using var cut = context.Render<QuasarChipGroup<int>>(p => p
            .Add(x => x.Multiple, true)
            .Add(x => x.Items, Three)
            .Add(x => x.Value, (IReadOnlyList<int>)selected));
        Assert.Equal("true", cut.FindAll("button[aria-pressed]")[0].GetAttribute("aria-pressed"));

        selected[0] = 2;
        cut.Render(p => p
            .Add(x => x.Multiple, true)
            .Add(x => x.Items, Three)
            .Add(x => x.Value, (IReadOnlyList<int>)selected));

        var chips = cut.FindAll("button[aria-pressed]");
        Assert.Equal("false", chips[0].GetAttribute("aria-pressed"));
        Assert.Equal("true", chips[1].GetAttribute("aria-pressed"));
    }

    [Fact]
    public void AComboboxFollowsItsOptionListChangedInPlace()
    {
        var items = new List<QuasarOption<int>> { new(1, "One"), new(2, "Two") };
        using var context = Loose();
        using var cut = context.Render<QuasarCombobox<int>>(p => p
            .Add(x => x.Value, 1)
            .Add(x => x.Items, items));
        Assert.Equal("One", cut.Find("input").GetAttribute("value"));

        // The same list, the same length: only the text of the chosen option changed.
        items[0] = new QuasarOption<int>(1, "First");
        cut.Render(p => p.Add(x => x.Value, 1).Add(x => x.Items, items));

        Assert.Equal("First", cut.Find("input").GetAttribute("value"));
    }

    // ---- kit-1-10: null Errors ----

    [Fact]
    public void TheMessagesOfAFieldDrawNothingWhenErrorsIsNull()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarFieldMessages>(p => p
            .Add(x => x.HintId, "hint")
            .Add(x => x.MessagesId, "messages")
            .Add(x => x.Errors, (IReadOnlyList<string>)null!));

        Assert.Equal(string.Empty, cut.Markup);
    }

    // ---- kit-1-11: a press on a status row keeps the focus in the input ----

    [Fact]
    public async Task TheStatusRowsOfTheSuggestionListCancelTheMouseDownDefault()
    {
        var razor = await File.ReadAllTextAsync(QuasarSourceText.RepositoryPath(
            "Quasar.Ui.Abstractions", "Components", "Forms", "QuasarAutocomplete.razor"));

        foreach (var row in new[] { "is-searching", "is-empty", "is-failed", "is-more" })
        {
            var at = razor.IndexOf("quasar-autocomplete-status " + row, StringComparison.Ordinal);
            Assert.True(at >= 0, row);
            var line = razor[at..razor.IndexOf('>', at)];
            Assert.Contains("@onmousedown:preventDefault=\"true\"", line, StringComparison.Ordinal);
        }
    }

    // ---- kit-1-12: the alpha digits a text box may keep ----

    [Fact]
    public async Task TheColourTextIsDrawnAgainWhenTheTypedAlphaIsDropped()
    {
        await using var context = Loose();
        using var cut = context.Render<QuasarColorPicker>(p => p
            .Add(x => x.Value, QuasarColor.Parse("#ff0000"))
            .Add(x => x.AllowAlpha, false));
        var key = TestMembers.Field(typeof(QuasarColorPicker), "_textKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var before = (int)key.GetValue(cut.Instance)!;

        await cut.Find("input.quasar-colorpick-text").ChangeAsync(new ChangeEventArgs { Value = "#ff000080" });

        // The box is drawn again (a new element), so the browser cannot keep the alpha digits the field dropped.
        Assert.Equal(before + 1, (int)key.GetValue(cut.Instance)!);
        Assert.Equal("#ff0000", cut.Find("input.quasar-colorpick-text").GetAttribute("value"));
    }

    // ---- kit-1-13: registration on the first parameter set ----

    private sealed class FieldOverridingInitialization : QuasarFieldBase<bool>
    {
        // Deliberately without base.OnInitialized: the field must still join the form.
        protected override void OnInitialized()
        {
        }

        protected override bool IsEmpty(bool value) => !value;

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "derived field");
    }

    [Fact]
    public void AFieldThatOverridesOnInitializedStillJoinsTheForm()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarForm>(p => p.Add(x => x.ChildContent, (RenderFragment)(builder =>
        {
            builder.OpenComponent<FieldOverridingInitialization>(0);
            builder.AddComponentParameter(1, "Required", true);
            builder.CloseComponent();
        })));

        Assert.False(cut.Instance.IsValid);
    }

    // ---- kit-2-1: a decimal typed with the other culture's point ----

    [Fact]
    public async Task AnEnglishDecimalInACommaDecimalCultureIsNotReadAsAGroupedNumber()
    {
        var doubleValue = 0d;
        await using var context = Loose();
        using var doubles = context.Render<QuasarNumberField<double>>(p => p
            .Add(x => x.Culture, QuasarTestCultures.Get("de-DE"))
            .Add(x => x.Value, doubleValue)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<double>(this, next => doubleValue = next)));

        await doubles.Find("input").ChangeAsync(new ChangeEventArgs { Value = "0.5" });
        Assert.Equal(0d, doubleValue);

        // A grouping the culture writes is still read as the grouped number.
        await doubles.Find("input").ChangeAsync(new ChangeEventArgs { Value = "1.234,5" });
        Assert.Equal(1234.5d, doubleValue);

        var intValue = 0;
        using var ints = context.Render<QuasarNumberField<int>>(p => p
            .Add(x => x.Culture, QuasarTestCultures.Get("de-DE"))
            .Add(x => x.Value, intValue)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<int>(this, next => intValue = next)));

        await ints.Find("input").ChangeAsync(new ChangeEventArgs { Value = "12.5" });
        Assert.Equal(0, intValue);
    }

    // ---- kit-2-2: a live list changed while a render is on its way ----

    [Fact]
    public async Task ASelectDrawsTheOptionsItComparedWhenTheLiveListShrank()
    {
        var items = new List<QuasarOption<int>> { new(1, "One"), new(2, "Two"), new(3, "Three") };
        await using var context = Loose();
        using var cut = context.Render<QuasarSelect<int>>(p => p.Add(x => x.Items, items));

        items.RemoveRange(1, 2);

        // An event of the control draws it again without a parameter set.
        await cut.Find("select").ChangeAsync(new ChangeEventArgs { Value = string.Empty });

        Assert.Equal(3, cut.FindAll("option").Count);
    }

    [Fact]
    public async Task AMultiSelectDrawsTheOptionsItComparedWhenTheLiveListShrank()
    {
        var items = new List<QuasarOption<int>> { new(1, "One"), new(2, "Two"), new(3, "Three") };
        await using var context = Loose();
        using var cut = context.Render<QuasarMultiSelect<int>>(p => p.Add(x => x.Items, items));

        items.RemoveRange(1, 2);

        await cut.FindAll("input[type=checkbox]")[0].ChangeAsync(new ChangeEventArgs { Value = true });

        Assert.Equal(3, cut.FindAll("input[type=checkbox]").Count);
    }

    [Fact]
    public async Task AToggleGroupDrawsTheOptionsItComparedWhenTheLiveListShrank()
    {
        var items = new List<QuasarOption<int>> { new(1, "One"), new(2, "Two"), new(3, "Three") };
        var gate = new TaskCompletionSource<QuasarValidationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var context = QuasarFieldClock.Context(out _);
        using var cut = context.Render<QuasarToggleGroup<int>>(p => p
            .Add(x => x.Items, items)
            .Add(x => x.Validation, Held(gate)));

        var commit = cut.FindAll("button[role=radio]")[0].ClickAsync(new MouseEventArgs());
        await QuasarFieldClock.SettleAsync(cut);
        items.RemoveRange(1, 2);
        gate.SetResult(QuasarValidationResult.Valid);
        await commit;
        await QuasarFieldClock.DrainAsync(cut);

        Assert.Equal(3, cut.FindAll("button[role=radio]").Count);
    }

    // ---- kit-2-3: the page's own aria-label ----

    [Fact]
    public void ThePageNamesTheRatingAndTheToggleGroup()
    {
        using var context = Loose();

        using var rating = context.Render<QuasarRating>(p => p.AddUnmatched("aria-label", "Bewertung"));
        Assert.Equal("Bewertung", rating.Find("div.quasar-rating").GetAttribute("aria-label"));

        using var group = context.Render<QuasarToggleGroup<int>>(p => p
            .Add(x => x.Items, Three)
            .AddUnmatched("ARIA-LABEL", "Auswahl"));
        Assert.Equal("Auswahl", group.Find("div.quasar-toggle-group").GetAttribute("aria-label"));
    }

    [Fact]
    public void ARatingWithNothingElseStillNamesItself()
    {
        using var context = Loose();
        using var rating = context.Render<QuasarRating>();
        Assert.Equal("Rating", rating.Find("div.quasar-rating").GetAttribute("aria-label"));
    }

    // ---- kit-2-4: the seconds a step asks for ----

    [Fact]
    public async Task ATimeFieldWhoseStepIsNotAWholeMinuteKeepsSeconds()
    {
        TimeOnly? value = null;
        await using var context = Loose();
        using var cut = context.Render<QuasarTimeField>(p => p
            .Add(x => x.StepSeconds, 90)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<TimeOnly?>(this, next => value = next)));
        Assert.Equal("90", cut.Find("input").GetAttribute("step"));

        await cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = "10:31:30" });

        Assert.Equal(new TimeOnly(10, 31, 30), value);
        Assert.Equal("10:31:30", cut.Find("input").GetAttribute("value"));
    }

    [Fact]
    public void ATimeFieldWhoseStepIsAWholeMinuteShowsNoSeconds()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarTimeField>(p => p
            .Add(x => x.StepSeconds, 60)
            .Add(x => x.Value, new TimeOnly(10, 31, 0)));

        Assert.Equal("10:31", cut.Find("input").GetAttribute("value"));
    }

    // ---- kit-2-5: a value from the browser held to the step grid ----

    [Fact]
    public async Task ASliderSnapsAValueFromTheBrowserToTheNearestStep()
    {
        var values = new List<double>();
        await using var context = Loose();
        using var cut = context.Render<QuasarSlider>(p => p
            .Add(x => x.Min, 0)
            .Add(x => x.Max, 100)
            .Add(x => x.Step, 5)
            .Add(x => x.Value, 0d)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<double>(this, values.Add)));

        await cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = "3" });
        Assert.Equal(5d, values[^1]);

        await cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = "6" });
        Assert.Equal(5d, values[^1]);

        await cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = "13" });
        Assert.Equal(15d, values[^1]);
    }

    [Fact]
    public async Task ASliderKeepsItsEndpointsAndAStepThatDoesNotDivideTheRange()
    {
        var values = new List<double>();
        await using var context = Loose();
        using var cut = context.Render<QuasarSlider>(p => p
            .Add(x => x.Min, 0)
            .Add(x => x.Max, 10)
            .Add(x => x.Step, 4)
            .Add(x => x.Value, 2d)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<double>(this, values.Add)));

        // The stops are 0, 4 and 8; the step 4 does not divide the range.
        await cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = "9" });
        Assert.Equal(8d, values[^1]);

        await cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = "9.9" });
        Assert.Equal(8d, values[^1]);

        // The endpoints are kept exactly, although the maximum is not a stop.
        await cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = "10" });
        Assert.Equal(10d, values[^1]);

        await cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = "0" });
        Assert.Equal(0d, values[^1]);
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(-2d)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public async Task ASliderWithAnUnusableStepOnlyClampsTheValue(double step)
    {
        var values = new List<double>();
        await using var context = Loose();
        using var cut = context.Render<QuasarSlider>(p => p
            .Add(x => x.Min, 0)
            .Add(x => x.Max, 10)
            .Add(x => x.Step, step)
            .Add(x => x.Value, 1d)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<double>(this, values.Add)));

        await cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = "7.5" });
        Assert.Equal(7.5d, values[^1]);
        Assert.DoesNotContain(values, value => double.IsNaN(value));

        await cut.Find("input").ChangeAsync(new ChangeEventArgs { Value = "99" });
        Assert.Equal(10d, values[^1]);
    }

    [Fact]
    public async Task ARangeSliderSnapsAValueFromTheBrowserToTheNearestStep()
    {
        QuasarRange? value = null;
        await using var context = Loose();
        using var cut = context.Render<QuasarRangeSlider>(p => p
            .Add(x => x.Min, 0)
            .Add(x => x.Max, 100)
            .Add(x => x.Step, 5)
            .Add(x => x.Value, new QuasarRange(0, 100))
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<QuasarRange>(this, next => value = next)));

        await cut.FindAll("input[type=range]")[0].ChangeAsync(new ChangeEventArgs { Value = "3" });

        Assert.Equal(new QuasarRange(5, 100), value);
    }

    [Fact]
    public async Task ARangeSliderKeepsItsEndpointsAndAStepThatDoesNotDivideTheRange()
    {
        var ranges = new List<QuasarRange>();
        await using var context = Loose();
        using var cut = context.Render<QuasarRangeSlider>(p => p
            .Add(x => x.Min, 0)
            .Add(x => x.Max, 10)
            .Add(x => x.Step, 4)
            .Add(x => x.Value, new QuasarRange(5, 10))
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<QuasarRange>(this, ranges.Add)));

        // The stops are 0, 4 and 8; 9 is nearer 8 than the endpoint 10.
        await cut.FindAll("input[type=range]")[1].ChangeAsync(new ChangeEventArgs { Value = "9" });
        Assert.Equal(new QuasarRange(5, 8), ranges[^1]);

        // The maximum is kept exactly, although it is not a stop.
        await cut.FindAll("input[type=range]")[1].ChangeAsync(new ChangeEventArgs { Value = "10" });
        Assert.Equal(new QuasarRange(5, 10), ranges[^1]);

        // The minimum is kept exactly too.
        await cut.FindAll("input[type=range]")[0].ChangeAsync(new ChangeEventArgs { Value = "0" });
        Assert.Equal(new QuasarRange(0, 10), ranges[^1]);
    }

    // ---- kit-2-6: the same text for the same values ----

    [Fact]
    public void TheSliderTextsAreTheSameForTheSameValuesOnEveryRender()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarSlider>(p => p
            .Add(x => x.Label, "Level")
            .Add(x => x.Value, 2)
            .Add(x => x.Unit, "%")
            .Add(x => x.Ticks, 4));
        var first = cut.Markup;

        cut.Render(p => p
            .Add(x => x.Label, "Level")
            .Add(x => x.Value, 2)
            .Add(x => x.Unit, "%")
            .Add(x => x.Ticks, 4));

        Assert.Equal(first, cut.Markup);
        Assert.Contains("aria-valuetext=\"2%\"", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRangeSliderTextsAreTheSameForTheSameValuesOnEveryRender()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarRangeSlider>(p => p
            .Add(x => x.Label, "Range")
            .Add(x => x.Value, new QuasarRange(10, 20))
            .Add(x => x.Unit, "%")
            .Add(x => x.Ticks, 4));
        var first = cut.Markup;

        cut.Render(p => p
            .Add(x => x.Label, "Range")
            .Add(x => x.Value, new QuasarRange(10, 20))
            .Add(x => x.Unit, "%")
            .Add(x => x.Ticks, 4));

        Assert.Equal(first, cut.Markup);
        Assert.Contains("--quasar-range-low:10%", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("--quasar-range-high:20%", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRatingTextsAreTheSameForTheSameValueOnEveryRender()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarRating>(p => p.Add(x => x.Value, 3).Add(x => x.Max, 5));
        var first = cut.Markup;

        cut.Render(p => p.Add(x => x.Value, 3).Add(x => x.Max, 5));

        Assert.Equal(first, cut.Markup);
        Assert.Contains("3 of 5", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheToggleGroupTextsAreTheSameForTheSameValueOnEveryRender()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarToggleGroup<int>>(p => p
            .Add(x => x.Items, Three)
            .Add(x => x.Value, 2));
        var first = cut.Markup;

        cut.Render(p => p.Add(x => x.Items, Three).Add(x => x.Value, 2));

        Assert.Equal(first, cut.Markup);
        Assert.Contains("quasar-toggle-option is-selected", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTimeFieldTextsAreTheSameForTheSameValueOnEveryRender()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarTimeField>(p => p
            .Add(x => x.Min, new TimeOnly(8, 0))
            .Add(x => x.Max, new TimeOnly(18, 0))
            .Add(x => x.Value, new TimeOnly(10, 30)));
        var first = cut.Markup;

        cut.Render(p => p
            .Add(x => x.Min, new TimeOnly(8, 0))
            .Add(x => x.Max, new TimeOnly(18, 0))
            .Add(x => x.Value, new TimeOnly(10, 30)));

        Assert.Equal(first, cut.Markup);
        Assert.Contains("value=\"10:30\"", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTextFieldTextsAreTheSameForTheSameTextOnEveryRender()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarTextField>(p => p
            .Add(x => x.Multiline, true)
            .Add(x => x.AutoGrow, true)
            .Add(x => x.MaxLines, 6)
            .Add(x => x.MaxLength, 10)
            .Add(x => x.ShowCounter, true)
            .Add(x => x.Value, "abc"));
        var first = cut.Markup;

        cut.Render(p => p
            .Add(x => x.Multiline, true)
            .Add(x => x.AutoGrow, true)
            .Add(x => x.MaxLines, 6)
            .Add(x => x.MaxLength, 10)
            .Add(x => x.ShowCounter, true)
            .Add(x => x.Value, "abc"));

        Assert.Equal(first, cut.Markup);
        Assert.Contains("3 / 10", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("--quasar-input-max-lines:6", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheIconButtonTextsAreTheSameForTheSameStateOnEveryRender()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarIconButton>(p => p
            .Add(x => x.Label, "Start cluster")
            .Add(x => x.Text, "Start")
            .Add(x => x.ShowLabel, true)
            .Add(x => x.Expanded, false));
        var first = cut.Markup;

        cut.Render(p => p
            .Add(x => x.Label, "Start cluster")
            .Add(x => x.Text, "Start")
            .Add(x => x.ShowLabel, true)
            .Add(x => x.Expanded, false));

        Assert.Equal(first, cut.Markup);
        Assert.Contains("aria-expanded=\"false\"", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Start cluster\"", cut.Markup, StringComparison.Ordinal);
    }

    // ---- kit-2-7: the selection and the summary kept between parameter sets ----

    [Fact]
    public void AMultiSelectFollowsItsSelectionListChangedInPlace()
    {
        var selected = new List<int> { 1 };
        using var context = Loose();
        using var cut = context.Render<QuasarMultiSelect<int>>(p => p
            .Add(x => x.Items, Three)
            .Add(x => x.Value, (IReadOnlyList<int>)selected));
        Assert.True(cut.FindAll("input[type=checkbox]")[0].HasAttribute("checked"));

        selected[0] = 2;
        cut.Render(p => p
            .Add(x => x.Items, Three)
            .Add(x => x.Value, (IReadOnlyList<int>)selected));

        var boxes = cut.FindAll("input[type=checkbox]");
        Assert.False(boxes[0].HasAttribute("checked"));
        Assert.True(boxes[1].HasAttribute("checked"));
        Assert.Contains("Two", cut.Find(".quasar-multiselect-summary").TextContent, StringComparison.Ordinal);
    }

    // ---- kit-2-8: the attribute helpers also walk another dictionary ----

    private sealed class ForeignAttributes : IReadOnlyDictionary<string, object>
    {
        private readonly Dictionary<string, object> _inner;

        public ForeignAttributes(Dictionary<string, object> inner) => _inner = inner;

        public object this[string key] => _inner[key];

        public IEnumerable<string> Keys => _inner.Keys;

        public IEnumerable<object> Values => _inner.Values;

        public int Count => _inner.Count;

        public bool ContainsKey(string key) => _inner.ContainsKey(key);

        public bool TryGetValue(string key, out object value) => _inner.TryGetValue(key, out value!);

        public IEnumerator<KeyValuePair<string, object>> GetEnumerator() => _inner.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void AnAttributeDictionaryThatIsNotTheFrameworksWorksTheSame()
    {
        using var context = Loose();
        var attributes = new ForeignAttributes(new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["HREF"] = "javascript:alert(1)",
            ["target"] = "_blank",
            ["data-test"] = "kept",
        });

        using var cut = context.Render<QuasarButton>(p => p
            .Add(x => x.Href, "/a")
            .Add(x => x.AdditionalAttributes, attributes)
            .Add(x => x.ChildContent, (RenderFragment)(builder => builder.AddContent(0, "Go"))));

        var link = cut.Find("a");
        Assert.Equal("/a", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
        Assert.Equal("kept", link.GetAttribute("data-test"));
        Assert.DoesNotContain("javascript", cut.Markup, StringComparison.Ordinal);
    }

    // ---- kit-2-9: the textarea's autocomplete ----

    [Fact]
    public void AMultilineTextFieldDrawsItsAutocompleteAttribute()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarTextField>(p => p
            .Add(x => x.Multiline, true)
            .Add(x => x.Autocomplete, "off"));

        Assert.Equal("off", cut.Find("textarea").GetAttribute("autocomplete"));
    }

    // ---- kit-2-10: the edit context cascade ----

    private sealed class CascadedContextReader : ComponentBase
    {
        [CascadingParameter] public EditContext? Context { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder) =>
            builder.AddContent(0, Context is null ? "no context" : "context");
    }
    [Fact]
    public void TheEditContextOfAFormStillReachesItsContent()
    {
        var model = new object();
        using var context = Loose();
        using var cut = context.Render<QuasarForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, (RenderFragment)(builder =>
            {
                builder.OpenComponent<CascadedContextReader>(0);
                builder.CloseComponent();
            })));

        Assert.Contains("context", cut.Markup, StringComparison.Ordinal);
    }

    // ---- kit-2-15: the same form error twice ----

    [Fact]
    public async Task AFormErrorThatIsAlreadyShownIsNotAddedAgain()
    {
        await using var context = Loose();
        using var cut = context.Render<QuasarForm>(p => p.Add(x => x.ChildContent, (RenderFragment)(builder => { })));

        await cut.InvokeAsync(() =>
        {
            cut.Instance.AddError("Save failed.");
            cut.Instance.AddError("Save failed.");
        });

        Assert.Equal(1, Occurrences(cut.Markup, "Save failed."));

        await cut.InvokeAsync(() => cut.Instance.ClearErrors());
        Assert.Equal(0, Occurrences(cut.Markup, "Save failed."));
    }
}
