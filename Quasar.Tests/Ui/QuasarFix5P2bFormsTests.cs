using System.Linq.Expressions;
using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Quasar.Ui;
using Quasar.Ui.Components;
using Xunit;

namespace Quasar.Tests.Ui;

/// <summary>
/// The form controls: handlers made once for a render, a list copy kept while its options are unchanged, duplicate option
/// values, null text parameters and the unclaimed-message log line.
/// </summary>
public sealed class QuasarFix5P2bFormsTests
{
    private sealed class Person
    {
        public string Name { get; set; } = string.Empty;

        public string Other { get; set; } = string.Empty;
    }

    private static BunitContext Loose()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context;
    }

    private static string[] HandlerIds(IRenderedComponent<IComponent> cut, string selector, string attribute) =>
        cut.FindAll(selector).Select(element => element.GetAttribute(attribute) ?? string.Empty).ToArray();

    private static readonly int[] RatingRaised = [2, 0];

    private static readonly int[] BoundOnce = [1];

    private static readonly QuasarOption<int>[] Three =
        [new(1, "One"), new(2, "Two"), new(3, "Three")];

    // ---- handlers made once ----

    [Fact]
    public void ARadioGroupKeepsItsHandlersAcrossRenders()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarRadioGroup<int>>(p => p.Add(x => x.Items, Three));
        var before = HandlerIds(cut, "input[type=radio]", "blazor:onchange");
        Assert.Equal(3, before.Length);
        Assert.All(before, id => Assert.NotEmpty(id));

        cut.Render(p => p.Add(x => x.Items, Three));

        Assert.Equal(before, HandlerIds(cut, "input[type=radio]", "blazor:onchange"));
    }

    [Fact]
    public async Task ARadioGroupHandlerStillNamesTheValueItWasDrawnFor()
    {
        var raised = new List<int>();
        await using var context = Loose();
        using var cut = context.Render<QuasarRadioGroup<int>>(p => p
            .Add(x => x.Items, Three)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<int>(this, raised.Add)));

        // The list is reordered: the handler of position 0 now belongs to another value.
        cut.Render(p => p.Add(x => x.Items, new QuasarOption<int>[] { new(3, "Three"), new(2, "Two"), new(1, "One") }));
        await cut.FindAll("input[type=radio]")[0].ChangeAsync(new ChangeEventArgs { Value = true });

        Assert.Equal(3, Assert.Single(raised));
    }

    [Fact]
    public async Task AToggleGroupKeepsItsHandlersAndStillPicksTheRightValue()
    {
        var raised = new List<int>();
        await using var context = Loose();
        using var cut = context.Render<QuasarToggleGroup<int>>(p => p
            .Add(x => x.Items, Three)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<int>(this, raised.Add)));
        var before = HandlerIds(cut, "button[role=radio]", "blazor:onclick");
        Assert.Equal(3, before.Length);
        Assert.All(before, id => Assert.NotEmpty(id));

        cut.Render(p => p.Add(x => x.Items, Three));
        Assert.Equal(before, HandlerIds(cut, "button[role=radio]", "blazor:onclick"));

        cut.Render(p => p.Add(x => x.Items, new QuasarOption<int>[] { new(3, "Three"), new(2, "Two"), new(1, "One") }));
        await cut.FindAll("button[role=radio]")[0].ClickAsync(new MouseEventArgs());

        Assert.Equal(3, Assert.Single(raised));
    }

    [Fact]
    public async Task ARatingKeepsItsHandlersAndTheClearButtonStillClears()
    {
        var raised = new List<int>();
        await using var context = Loose();
        using var cut = context.Render<QuasarRating>(p => p
            .Add(x => x.Value, 3)
            .Add(x => x.AllowClear, true)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<int>(this, raised.Add)));
        var stars = HandlerIds(cut, "input[type=radio]", "blazor:onchange");
        var clear = cut.Find("button.quasar-rating-clear").GetAttribute("blazor:onclick");
        Assert.Equal(5, stars.Length);
        Assert.All(stars, id => Assert.NotEmpty(id));
        Assert.False(string.IsNullOrEmpty(clear));

        cut.Render(p => p.Add(x => x.Value, 3));
        Assert.Equal(stars, HandlerIds(cut, "input[type=radio]", "blazor:onchange"));
        Assert.Equal(clear, cut.Find("button.quasar-rating-clear").GetAttribute("blazor:onclick"));

        await cut.FindAll("input[type=radio]")[1].ChangeAsync(new ChangeEventArgs { Value = true });
        Assert.Equal(2, Assert.Single(raised));
        await cut.Find("button.quasar-rating-clear").ClickAsync(new MouseEventArgs());
        Assert.Equal(RatingRaised, raised);
    }

    // The input handler of an Immediate field is one delegate for the life of the field. The rendered handler id alone cannot
    // show it: the renderer keeps the id when an equal delegate is made again, so the delegate itself is compared.
    private static Delegate? InputHandlerDelegate(object field)
    {
        var property = field.GetType().GetProperty("InputHandler", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.True(property is not null, $"{field.GetType().Name} has no InputHandler.");
        var callback = property!.GetValue(field)!;
        var held = typeof(EventCallback<ChangeEventArgs>).GetField("Delegate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.True(held is not null, "EventCallback holds no Delegate member.");
        return (Delegate?)held!.GetValue(callback);
    }

    private static void AssertOneInputDelegate(object field)
    {
        var first = InputHandlerDelegate(field);
        Assert.NotNull(first);
        Assert.Same(first, InputHandlerDelegate(field));
    }

    [Fact]
    public void AnImmediateTextFieldKeepsItsInputHandlerAcrossRenders()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarTextField>(p => p.Add(x => x.Immediate, true));
        var before = cut.Find("input").GetAttribute("blazor:oninput");
        Assert.False(string.IsNullOrEmpty(before));

        cut.Render(p => p.Add(x => x.Immediate, true));

        Assert.Equal(before, cut.Find("input").GetAttribute("blazor:oninput"));
        AssertOneInputDelegate(cut.Instance);
    }

    [Fact]
    public void AnImmediateNumberFieldAndSliderKeepTheirInputHandlerAcrossRenders()
    {
        using var context = Loose();
        using var number = context.Render<QuasarNumberField<int>>(p => p.Add(x => x.Immediate, true));
        using var slider = context.Render<QuasarSlider>(p => p.Add(x => x.Immediate, true));
        var numberBefore = number.Find("input").GetAttribute("blazor:oninput");
        var sliderBefore = slider.Find("input").GetAttribute("blazor:oninput");
        Assert.False(string.IsNullOrEmpty(numberBefore));
        Assert.False(string.IsNullOrEmpty(sliderBefore));

        number.Render(p => p.Add(x => x.Immediate, true));
        slider.Render(p => p.Add(x => x.Immediate, true));

        Assert.Equal(numberBefore, number.Find("input").GetAttribute("blazor:oninput"));
        Assert.Equal(sliderBefore, slider.Find("input").GetAttribute("blazor:oninput"));
        AssertOneInputDelegate(number.Instance);
        AssertOneInputDelegate(slider.Instance);
    }

    // ---- multi-select ----

    private static object? Field(object instance, string name) =>
        instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance);

    [Fact]
    public void AMultiSelectKeepsItsListWhenAQueryHoldsTheSameOptions()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarMultiSelect<int>>(p => p
            .Add(x => x.Items, Three.Where(option => option.Value > 0)));
        var first = Field(cut.Instance, "_options");

        cut.Render(p => p.Add(x => x.Items, Three.Where(option => option.Value > 0)));
        Assert.Same(first, Field(cut.Instance, "_options"));

        cut.Render(p => p.Add(x => x.Items, Three.Where(option => option.Value > 1)));
        Assert.NotSame(first, Field(cut.Instance, "_options"));
        Assert.Equal(2, ((IReadOnlyList<QuasarOption<int>>)Field(cut.Instance, "_options")!).Count);
    }

    [Fact]
    public async Task AMultiSelectWithTwoOptionsOfOneValueBindsTheValueOnce()
    {
        using var capture = new QuasarTraceCapture();
        IReadOnlyList<int>? bound = null;
        await using var context = Loose();
        using var cut = context.Render<QuasarMultiSelect<int>>(p => p
            .Add(x => x.Items, new QuasarOption<int>[] { new(1, "One"), new(1, "Also one"), new(2, "Two") })
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<IReadOnlyList<int>>(this, value => bound = value)));

        await cut.FindAll("input[type=checkbox]")[0].ChangeAsync(new ChangeEventArgs { Value = true });

        Assert.Equal(BoundOnce, bound);
        Assert.Contains(capture.Messages, message => message.Contains("two options have the same Value", StringComparison.Ordinal));
    }

    // ---- null text parameters ----

    [Fact]
    public void AnIconButtonWithoutALabelTakesItsAccessibleNameFromItsText()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarIconButton>(p => p
            .Add(x => x.Label, (string)null!)
            .Add(x => x.Text, "Start")
            .Add(x => x.ShowLabel, true));

        // The name that is not part of the visible text is left out, so the name the button shows is its text.
        var button = Assert.Single(cut.FindAll("button"));
        Assert.Null(button.GetAttribute("aria-label"));
        Assert.Equal("Start", button.TextContent.Trim());
    }

    [Fact]
    public void ATrustedIconWithoutAnIconStillDraws()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarIcon>(p => p
            .Add(x => x.Icon, (string)null!)
            .Add(x => x.TrustedMarkup, true));

        Assert.DoesNotContain("<svg", cut.Markup, StringComparison.Ordinal);
    }

    // ---- unclaimed message of a property with an enabled and a disabled field ----

    [Fact]
    public async Task AMessageNoFieldShowsIsLoggedWhenAPropertyHasAnEnabledAndADisabledField()
    {
        using var capture = new QuasarTraceCapture();
        var model = new Person();
        var editContext = new EditContext(model);
        var store = new ValidationMessageStore(editContext);
        editContext.OnValidationRequested += (_, _) =>
        {
            store.Clear();
            store.Add(editContext.Field(nameof(Person.Name)), "Name is bad.");
            store.Add(editContext.Field(nameof(Person.Other)), "Nobody shows this one.");
            editContext.NotifyValidationStateChanged();
        };

        await using var context = Loose();
        using var cut = context.Render<QuasarForm>(p => p
            .Add(x => x.EditContext, editContext)
            .Add(x => x.OnSubmit, EventCallback.Factory.Create(context, () => { }))
            .Add(x => x.ChildContent, (RenderFragment)(builder =>
            {
                AddNameField(builder, 0, model, disabled: false);
                AddNameField(builder, 10, model, disabled: true);
            })));

        await cut.Find("form").SubmitAsync();

        Assert.Contains(capture.Messages, message => message.Contains("no field of the form shows", StringComparison.Ordinal));
        Assert.Contains(capture.Messages, message => message.Contains("Nobody shows this one.", StringComparison.Ordinal));
    }

    private static void AddNameField(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder, int seq, Person model, bool disabled)
    {
        builder.OpenComponent<QuasarTextField>(seq);
        builder.AddComponentParameter(seq + 1, nameof(QuasarTextField.Label), disabled ? "Name (off)" : "Name");
        builder.AddComponentParameter(seq + 2, nameof(QuasarTextField.Disabled), disabled);
        builder.AddComponentParameter(seq + 3, nameof(QuasarTextField.Value), model.Name);
        builder.AddComponentParameter(seq + 4, nameof(QuasarTextField.ValueExpression), (Expression<Func<string?>>)(() => model.Name));
        builder.CloseComponent();
    }
}
