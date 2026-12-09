using SPADE;
using Xunit;

namespace SPADE.Tests;

// Definitions coll.g4 accepts that StringParser.parse used to mishandle. Each is now either checked
// or rejected when the definition is read, so no definition promises a check that doesn't run.
public class ConstraintGapTests
{
    private static StringParser Parse(string grammar, string instance)
    {
        StringParser parser = new StringParser(grammar);
        parser.parse(instance);
        return parser;
    }

    // not, and, or and the other logical operators threw NullReferenceException from parse();
    // SPADE can't check them, so the StringParser constructor rejects them.
    [Theory]
    [InlineData("{N | not N is int}")]
    [InlineData("{N | N is set or N is list}")]
    [InlineData("{N | N is set and N is list}")]
    [InlineData("{N | N is set xor N is list}")]
    public void LogicalConstraintsAreRejectedWhenRead(string grammar)
    {
        FormatException e = Assert.Throws<FormatException>(() => new StringParser(grammar));
        Assert.Contains("combines constraints with", e.Message);
    }

    // A set or list literal on the right of subset threw InvalidOperationException (Stack empty);
    // literals aren't implemented, so the constructor rejects them.
    [Theory]
    [InlineData("{N | N subset {a,b}}")]
    [InlineData("{N | N subset (a,b)}")]
    public void LiteralObjectsAreRejectedWhenRead(string grammar)
    {
        FormatException e = Assert.Throws<FormatException>(() => new StringParser(grammar));
        Assert.Contains("literal", e.Message);
    }

    [Fact]
    public void InChecksMembership()
    {
        Assert.Equal("1", Parse("{(A,x) | A is set, x in A}", "({1},1)")["x"].ToString());
        SpadeParseException e = Assert.Throws<SpadeParseException>(() => Parse("{(A,x) | A is set, x in A}", "({1},2)"));
        Assert.Equal("x", e.Part);
        Assert.Equal("2", e.Element);
        Assert.Equal("Constraint x in A failed: 2 is not a member", e.Message);
    }
}
