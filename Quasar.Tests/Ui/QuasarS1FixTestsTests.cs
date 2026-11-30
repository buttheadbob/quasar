using Xunit;

namespace Quasar.Tests.Ui;

/// <summary>Tests of the test helpers themselves: the reader the text pins use.</summary>
public sealed class QuasarS1FixTestsTests
{
    [Fact]
    public void ANameThatOnlyATrailingCommentHoldsIsGone()
    {
        var code = QuasarSourceText.Code("closeDrawer(); // closeOverlays() was here\nopenDrawer();");

        Assert.DoesNotContain("closeOverlays", code, StringComparison.Ordinal);
        Assert.Contains("closeDrawer(); openDrawer();", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ABlockCommentMarkerInsideAStringDoesNotHideTheCodeAfterIt()
    {
        var code = QuasarSourceText.Code("const open = \"/*\"; const name = 'closeOverlays()'; const close = \"*/\";");

        Assert.Contains("const name = 'closeOverlays()';", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ALineCommentMarkerInsideAStringOrAnAddressStaysCode()
    {
        var code = QuasarSourceText.Code("const a = 'http://example.test/x'; // gone\nbackground: url(http://example.test/y);");

        Assert.Contains("'http://example.test/x'", code, StringComparison.Ordinal);
        Assert.Contains("url(http://example.test/y)", code, StringComparison.Ordinal);
        Assert.DoesNotContain("gone", code, StringComparison.Ordinal);
    }

    [Fact]
    public void AQuoteInsideAPatternOrACommentDoesNotStartAString()
    {
        var code = QuasarSourceText.Code("const quote = /['\"]/; // it's a quote\nconst kept = 1; /* don't */ const also = 2;");

        Assert.Contains("const quote = /['\"]/;", code, StringComparison.Ordinal);
        Assert.Contains("const kept = 1; const also = 2;", code, StringComparison.Ordinal);
        Assert.DoesNotContain("it's", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ATemplateLiteralHoleIsCodeAndItsTextIsKept()
    {
        var code = QuasarSourceText.Code("const t = `a // b ${x /* gone */ + `n`} c`; // gone too\nconst after = 1;");

        Assert.Contains("`a // b ${x + `n`} c`", code, StringComparison.Ordinal);
        Assert.Contains("const after = 1;", code, StringComparison.Ordinal);
        Assert.DoesNotContain("gone", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ADivisionIsNotTakenForAPatternAndAStrayQuoteEndsAtTheLineBreak()
    {
        var code = QuasarSourceText.Code("const half = total / 2; const third = total / 3; // c\nconst broken = 'unclosed\nconst kept = 1;");

        Assert.Contains("const half = total / 2; const third = total / 3;", code, StringComparison.Ordinal);
        Assert.Contains("const kept = 1;", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheStrippedTextKeepsItsLinesAndDropsXmlComments()
    {
        var text = QuasarSourceText.Stripped("<A>1</A><!-- gone -->\r\n// whole line\r\n.rule { color: red; } /* tail */\r\n");

        Assert.Equal("<A>1</A>\n\n.rule { color: red; } \n", text);
    }

    // A known limit named here so a pin never counts on it: a slash inside url( ... ) is taken for the start of a pattern,
    // so a // comment after it on the same line is kept as code. The kit's own stylesheet writes its addresses in quotes
    // (url("data:...")), which the reader copies as a string, so no current pin meets this form.
    [Fact]
    public void ACommentAfterAUrlInParenthesesIsKeptAsCode()
    {
        var code = QuasarSourceText.Code("background: url(/x); // kept\nconst after = 1;");

        Assert.Contains("// kept", code, StringComparison.Ordinal);
        Assert.Contains("const after = 1;", code, StringComparison.Ordinal);
    }

    // The same limit after a colon: // follows code whose previous character is a colon, which the reader takes for a URL,
    // so the comment is kept as code. No scanned file writes a case label followed by a comment on the same line.
    [Fact]
    public void ACommentAfterACaseLabelIsKeptAsCode()
    {
        var code = QuasarSourceText.Code("case 'x':// kept\nconst after = 1;");

        Assert.Contains("// kept", code, StringComparison.Ordinal);
        Assert.Contains("const after = 1;", code, StringComparison.Ordinal);
    }
}
