using System.Globalization;
using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Quasar.Ui.Components;
using Xunit;

namespace Quasar.Tests.Ui;

/// <summary>
/// Per-render allocations: the tree's and the table's row handlers are made once for a row key, and the select, radio group and
/// toggle group copy a sequence only when it holds other options. Each test counts handler identity across a steady re-render.
/// </summary>
public sealed class QuasarFix5A1Tests
{
    private static BunitContext Loose()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context;
    }

    private static string[] HandlerIds(IRenderedComponent<IComponent> cut, string selector, string attribute) =>
        cut.FindAll(selector).Select(element => element.GetAttribute(attribute) ?? string.Empty).ToArray();

    // ---- the tree ----

    private sealed record Node(string Id, string Label, List<Node> Kids);

    private static List<Node> Tree(string suffix = "") =>
    [
        new("a", "Alpha" + suffix, [new("a1", "Alpha one" + suffix, []), new("a2", "Alpha two" + suffix, [])]),
        new("b", "Bravo" + suffix, []),
    ];

    private static IRenderedComponent<QuasarTreeView<Node>> RenderTree(
        BunitContext context,
        IReadOnlyList<Node> nodes,
        Action<Node>? onActivated = null) =>
        context.Render<QuasarTreeView<Node>>(p => Parameters(p, nodes, onActivated));

    private static void Parameters(ComponentParameterCollectionBuilder<QuasarTreeView<Node>> p, IReadOnlyList<Node> nodes, Action<Node>? onActivated)
    {
        p.Add(x => x.Label, "Hosts")
            .Add(x => x.Items, nodes)
            .Add(x => x.Children, n => n.Kids)
            .Add(x => x.Text, n => n.Label)
            .Add(x => x.Key, n => n.Id)
            .Add(x => x.ShowCheckboxes, true)
            .Add(x => x.InitiallyExpanded, ["a"])
            .Add(x => x.OnItemActivated, EventCallback.Factory.Create<Node>(new object(), item => onActivated?.Invoke(item)));
    }

    [Fact]
    public void ATreeKeepsItsRowHandlersAcrossASteadyRender()
    {
        using var context = Loose();
        var nodes = Tree();
        using var cut = RenderTree(context, nodes);
        var clicks = HandlerIds(cut, "li.quasar-tree-item", "blazor:onclick");
        var toggles = HandlerIds(cut, ".quasar-tree-toggle", "blazor:onclick").Where(id => id.Length > 0).ToArray();
        var checks = HandlerIds(cut, "input.quasar-tree-check", "blazor:onchange");
        Assert.Equal(4, clicks.Length);
        Assert.All(clicks, id => Assert.NotEmpty(id));
        Assert.Single(toggles);
        Assert.Equal(4, checks.Length);

        cut.Render(p => Parameters(p, nodes, null));

        Assert.Equal(clicks, HandlerIds(cut, "li.quasar-tree-item", "blazor:onclick"));
        Assert.Equal(toggles, HandlerIds(cut, ".quasar-tree-toggle", "blazor:onclick").Where(id => id.Length > 0).ToArray());
        Assert.Equal(checks, HandlerIds(cut, "input.quasar-tree-check", "blazor:onchange"));
    }

    [Fact]
    public async Task ATreeHandlerActsOnTheItemTheTreeShowsNowForItsKey()
    {
        var activated = new List<Node>();
        await using var context = Loose();
        using var cut = RenderTree(context, Tree(), activated.Add);

        // The same keys come back as new objects: the handlers kept from the first render must hand the new objects on.
        var fresh = Tree(" (new)");
        cut.Render(p => Parameters(p, fresh, activated.Add));
        await cut.Find("li.quasar-tree-item").ClickAsync(new MouseEventArgs());

        var item = Assert.Single(activated);
        Assert.Same(fresh[0], item);
    }

    [Fact]
    public void ATreeForgetsTheHandlersOfRowsItNoLongerDraws()
    {
        using var context = Loose();
        var nodes = Tree();
        using var cut = RenderTree(context, nodes);
        var handlers = TestMembers.Field(typeof(QuasarTreeView<Node>), "_rowHandlers", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.Equal(4, ((System.Collections.IDictionary)handlers.GetValue(cut.Instance)!).Count);

        cut.Render(p => Parameters(p, [nodes[1]], null));

        Assert.Equal(1, ((System.Collections.IDictionary)handlers.GetValue(cut.Instance)!).Count);
    }

    // ---- the select, radio group and toggle group ----

    private static IEnumerable<QuasarOption<int>> Query(int[] values) => values.Select(value => new QuasarOption<int>(value, "N" + value.ToString(CultureInfo.InvariantCulture)));

    private static string[] OptionTexts(IRenderedComponent<IComponent> cut, string selector) =>
        cut.FindAll(selector).Select(element => element.TextContent.Trim()).ToArray();

    [Fact]
    public void ASelectKeepsItsGroupsWhileItsOptionsAreUnchangedAndFollowsAListChangedInPlace()
    {
        using var context = Loose();
        var list = new List<QuasarOption<int>> { new(1, "One") { Group = "G" }, new(2, "Two") };
        using var cut = context.Render<QuasarSelect<int>>(p => p.Add(x => x.Items, list));
        var groups = TestMembers.Field(typeof(QuasarSelect<int>), "_groups", BindingFlags.Instance | BindingFlags.NonPublic);
        var before = groups.GetValue(cut.Instance);

        cut.Render(p => p.Add(x => x.Items, list));
        Assert.Same(before, groups.GetValue(cut.Instance));

        list.Add(new QuasarOption<int>(3, "Three") { Group = "G" });
        cut.Render(p => p.Add(x => x.Items, list));
        Assert.NotSame(before, groups.GetValue(cut.Instance));
        Assert.Equal(["One", "Three", "Two"], OptionTexts(cut, "option"));

        list[0] = new QuasarOption<int>(1, "Uno") { Group = "G" };
        cut.Render(p => p.Add(x => x.Items, list));
        Assert.Contains("Uno", OptionTexts(cut, "option"), StringComparer.Ordinal);
    }

    [Fact]
    public void ASelectCopiesASequenceOnlyWhenItHoldsOtherOptions()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarSelect<int>>(p => p.Add(x => x.Items, Query([1, 2])));
        var built = TestMembers.Field(typeof(QuasarSelect<int>), "_built", BindingFlags.Instance | BindingFlags.NonPublic);
        var groups = TestMembers.Field(typeof(QuasarSelect<int>), "_groups", BindingFlags.Instance | BindingFlags.NonPublic);
        var copy = built.GetValue(cut.Instance);
        var before = groups.GetValue(cut.Instance);

        // A new query object with the same options: nothing is made again.
        cut.Render(p => p.Add(x => x.Items, Query([1, 2])));
        Assert.Same(before, groups.GetValue(cut.Instance));
        Assert.Same(copy, built.GetValue(cut.Instance));

        cut.Render(p => p.Add(x => x.Items, Query([1, 2, 3])));
        Assert.NotSame(before, groups.GetValue(cut.Instance));
        Assert.NotSame(copy, built.GetValue(cut.Instance));
        Assert.Equal(["N1", "N2", "N3"], OptionTexts(cut, "option"));
    }

    [Fact]
    public void ARadioGroupKeepsItsCopyOfASequenceWhileItIsUnchanged()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarRadioGroup<int>>(p => p.Add(x => x.Items, Query([1, 2])));
        var options = TestMembers.Field(typeof(QuasarRadioGroup<int>), "_options", BindingFlags.Instance | BindingFlags.NonPublic);
        var before = options.GetValue(cut.Instance);

        cut.Render(p => p.Add(x => x.Items, Query([1, 2])));
        Assert.Same(before, options.GetValue(cut.Instance));

        cut.Render(p => p.Add(x => x.Items, Query([1, 2, 3])));
        Assert.NotSame(before, options.GetValue(cut.Instance));
        Assert.Equal(3, cut.FindAll("input[type=radio]").Count);
    }

    [Fact]
    public void AToggleGroupKeepsItsCopyOfASequenceWhileItIsUnchanged()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarToggleGroup<int>>(p => p.Add(x => x.Items, Query([1, 2])));
        var options = TestMembers.Field(typeof(QuasarToggleGroup<int>), "_options", BindingFlags.Instance | BindingFlags.NonPublic);
        var before = options.GetValue(cut.Instance);

        cut.Render(p => p.Add(x => x.Items, Query([1, 2])));
        Assert.Same(before, options.GetValue(cut.Instance));

        cut.Render(p => p.Add(x => x.Items, Query([2, 1])));
        Assert.NotSame(before, options.GetValue(cut.Instance));
        Assert.Equal(["N2", "N1"], OptionTexts(cut, "button[role=radio]"));
    }

    [Fact]
    public void AControlEnumeratesASequenceOncePerParameterSet()
    {
        var enumerations = 0;

        IEnumerable<QuasarOption<int>> Counted(int count)
        {
            enumerations++;
            for (var index = 0; index < count; index++)
                yield return new QuasarOption<int>(index, "N" + index.ToString(CultureInfo.InvariantCulture));
        }

        using var context = Loose();
        using var radio = context.Render<QuasarRadioGroup<int>>(p => p.Add(x => x.Items, Counted(3)));
        radio.Render(p => p.Add(x => x.Items, Counted(3)));
        radio.Render(p => p.Add(x => x.Items, Counted(4)));
        Assert.Equal(3, enumerations);
        Assert.Equal(4, radio.FindAll("input[type=radio]").Count);

        enumerations = 0;
        using var toggle = context.Render<QuasarToggleGroup<int>>(p => p.Add(x => x.Items, Counted(3)));
        toggle.Render(p => p.Add(x => x.Items, Counted(2)));
        Assert.Equal(2, enumerations);
        Assert.Equal(2, toggle.FindAll("button[role=radio]").Count);

        enumerations = 0;
        using var select = context.Render<QuasarSelect<int>>(p => p.Add(x => x.Items, Counted(3)));
        select.Render(p => p.Add(x => x.Items, Counted(2)));
        Assert.Equal(2, enumerations);
        Assert.Equal(2, select.FindAll("option").Count);
    }

    [Fact]
    public void AMultiSelectKeepsItsListWhileASequenceIsUnchanged()
    {
        using var context = Loose();
        using var cut = context.Render<QuasarMultiSelect<int>>(p => p.Add(x => x.Items, Query([1, 2])));
        var options = TestMembers.Field(typeof(QuasarMultiSelect<int>), "_options", BindingFlags.Instance | BindingFlags.NonPublic);
        var before = options.GetValue(cut.Instance);

        cut.Render(p => p.Add(x => x.Items, Query([1, 2])));
        Assert.Same(before, options.GetValue(cut.Instance));

        cut.Render(p => p.Add(x => x.Items, Query([1, 2, 3])));
        Assert.NotSame(before, options.GetValue(cut.Instance));
    }

    // ---- the table's selection box and move buttons ----

    private sealed record Row(string Name, int Load);

    private static void NameColumn(RenderTreeBuilder builder)
    {
        builder.OpenComponent<QuasarTableColumn<Row>>(0);
        builder.AddAttribute(1, "Title", "Name");
        builder.AddAttribute(2, "CellText", (Func<Row, string?>)(row => row.Name));
        builder.CloseComponent();
    }

    private static Row[] Rows(int load = 0) => [new("Alpha", load), new("Bravo", load), new("Charlie", load)];

    private static void GridParameters(
        ComponentParameterCollectionBuilder<QuasarDataGrid<Row>> p,
        IReadOnlyList<Row> rows,
        Action<IReadOnlyCollection<Row>>? onSelected,
        Action<QuasarReorderEventArgs>? onMove) =>
        p.Add(x => x.Items, rows)
            .Add(x => x.RowKey, row => row.Name)
            .Add(x => x.SelectionMode, QuasarTableSelectionMode.Multiple)
            .Add(x => x.RowReorder, true)
            .Add(x => x.OnRowReorder, EventCallback.Factory.Create<QuasarReorderEventArgs>(new object(), move => onMove?.Invoke(move)))
            .Add(x => x.SelectedItemsChanged, EventCallback.Factory.Create<IReadOnlyCollection<Row>>(new object(), items => onSelected?.Invoke(items)))
            .Add(x => x.HeaderContent, NameColumn);

    [Fact]
    public async Task ATableKeepsTheHandlersOfItsSelectionBoxesAndMoveButtonsAcrossASteadyRender()
    {
        await using var context = Loose();
        var rows = Rows();
        using var cut = context.Render<QuasarDataGrid<Row>>(p => GridParameters(p, rows, null, null));
        await cut.WaitForAssertionAsync(() => Assert.Equal(3, cut.FindAll("tbody tr").Count));
        var selects = HandlerIds(cut, "tbody td.quasar-table-select input", "blazor:onchange");
        var moves = HandlerIds(cut, "tbody button.quasar-table-move", "blazor:onclick");
        Assert.Equal(3, selects.Length);
        Assert.Equal(6, moves.Length);
        Assert.All(selects.Concat(moves), id => Assert.NotEmpty(id));

        cut.Render(p => GridParameters(p, rows, null, null));

        Assert.Equal(selects, HandlerIds(cut, "tbody td.quasar-table-select input", "blazor:onchange"));
        Assert.Equal(moves, HandlerIds(cut, "tbody button.quasar-table-move", "blazor:onclick"));
    }

    [Fact]
    public async Task ATableSelectionHandlerSelectsTheRowTheTableShowsNow()
    {
        var selected = new List<IReadOnlyCollection<Row>>();
        await using var context = Loose();
        using var cut = context.Render<QuasarDataGrid<Row>>(p => GridParameters(p, Rows(), selected.Add, null));
        await cut.WaitForAssertionAsync(() => Assert.Equal(3, cut.FindAll("tbody tr").Count));

        var fresh = Rows(7);
        cut.Render(p => GridParameters(p, fresh, selected.Add, null));
        await cut.FindAll("tbody td.quasar-table-select input")[1].ChangeAsync(new ChangeEventArgs { Value = true });

        var row = Assert.Single(Assert.Single(selected));
        Assert.Same(fresh[1], row);
    }

    [Fact]
    public async Task ATableMoveHandlerMovesTheRowFromThePlaceItHoldsNow()
    {
        var moves = new List<QuasarReorderEventArgs>();
        await using var context = Loose();
        var rows = Rows();
        using var cut = context.Render<QuasarDataGrid<Row>>(p => GridParameters(p, rows, null, moves.Add));
        await cut.WaitForAssertionAsync(() => Assert.Equal(3, cut.FindAll("tbody tr").Count));

        // Alpha moves from the top to the bottom; the handler drawn for it at the top must now move it up from the bottom.
        Row[] reordered = [rows[1], rows[2], rows[0]];
        cut.Render(p => GridParameters(p, reordered, null, moves.Add));
        await cut.WaitForAssertionAsync(() => Assert.Equal("Alpha", cut.FindAll("tbody tr")[2].TextContent.Trim()));
        await cut.FindAll("tbody tr")[2].QuerySelectorAll("button.quasar-table-move")[0].ClickAsync();

        var move = Assert.Single(moves);
        Assert.Equal(2, move.From);
        Assert.Equal(1, move.To);
    }

    [Fact]
    public async Task ATableForgetsTheControlsOfRowsItNoLongerDraws()
    {
        await using var context = Loose();
        var rows = Rows();
        using var cut = context.Render<QuasarDataGrid<Row>>(p => GridParameters(p, rows, null, null));
        await cut.WaitForAssertionAsync(() => Assert.Equal(3, cut.FindAll("tbody tr").Count));
        var controls = TestMembers.Field(typeof(QuasarTable<Row>), "_rowControls", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.Equal(3, ((System.Collections.IDictionary)controls.GetValue(cut.Instance)!).Count);

        cut.Render(p => GridParameters(p, [rows[0]], null, null));
        cut.Render(p => GridParameters(p, [rows[0]], null, null));

        Assert.Equal(1, ((System.Collections.IDictionary)controls.GetValue(cut.Instance)!).Count);
    }
}
