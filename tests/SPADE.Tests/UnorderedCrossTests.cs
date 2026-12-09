using SPADE;
using Xunit;

namespace SPADE.Tests;

// Undirected edges must be sets of nodes, such as {a,b} (#12).
public class UnorderedCrossTests
{
    private const string Graph = "{(N,E) | N is set, E subset N unorderedcross N}";
    private const string GraphWithK = "{((N,E),K) | N is set, E subset N unorderedcross N, K is int}";

    private static StringParser Parse(string grammar, string instance)
    {
        StringParser parser = new StringParser(grammar);
        parser.parse(instance);
        return parser;
    }

    [Theory]
    [InlineData("({a,b,c},{{a,b},{b,c}})")]
    [InlineData("({1,2,3},{{2,1},{3,1}})")]
    [InlineData("({a,b},{})")]
    public void AcceptsSetEdges(string instance)
    {
        StringParser parser = Parse(Graph, instance);
        Assert.Equal(new UtilCollection(instance)[1], parser["E"]);
    }

    [Fact]
    public void AcceptsGraphWithK()
    {
        StringParser parser = Parse(GraphWithK, "(({1,2,3},{{1,2},{2,3}}),2)");
        Assert.Equal("2", parser["K"].ToString());
    }

    // A list edge is an ordered pair, which belongs to cross, not unorderedcross.
    [Theory]
    [InlineData("({a,b,c},{(a,b)})")]
    [InlineData("({a,b,c},{{a,b},(b,c)})")]
    public void RejectsListEdges(string instance)
    {
        Assert.Throws<SpadeParseException>(() => Parse(Graph, instance));
    }

    [Fact]
    public void CrossAcceptsListEdges()
    {
        StringParser parser = Parse("{(N,E) | N is set, E subset N cross N}", "({a,b,c},{(a,b),(b,a)})");
        Assert.Equal(2, parser["E"].Count());
    }

    [Theory]
    [InlineData("({a,b,c},{{a,d}})")]
    [InlineData("({a,b,c},{{x,y}})")]
    public void RejectsEdgesWithUnknownNodes(string instance)
    {
        Assert.Throws<SpadeParseException>(() => Parse(Graph, instance));
    }

    [Fact]
    public void RejectsPlainValueEdgeAsConstraintFailure()
    {
        // A plain value is not an edge. It should fail the constraint, not
        // crash while trying to enumerate the value.
        Exception e = Assert.Throws<SpadeParseException>(() => Parse(Graph, "({a,b},{a})"));
        Assert.IsNotType<InvalidOperationException>(e);
    }

    // An edge is a pair: {a,b,c} is a hyperedge and {} joins nothing, so neither is an edge.
    [Theory]
    [InlineData("({a,b,c},{{a,b,c}})")]
    [InlineData("({a,b,c},{{}})")]
    [InlineData("({a,b,c},{{a,b},{a,b,c}})")]
    public void RejectsEdgesThatAreNotPairs(string instance)
    {
        Assert.ThrowsAny<Exception>(() => Parse(Graph, instance));
    }

    // {a,a} reads as {a}, a self-loop, so a one-node edge is still a pair.
    [Theory]
    [InlineData("({a,b,c},{{a,a}})")]
    [InlineData("({a,b,c},{{a}})")]
    [InlineData("({a,b,c},{{a,a},{b,c}})")]
    public void AcceptsSelfLoops(string instance)
    {
        StringParser parser = Parse(Graph, instance);
        Assert.Equal(new UtilCollection(instance)[1], parser["E"]);
    }

    // With different sets on each side, each element of the pair must come from its own side.
    [Fact]
    public void PairTakesOneElementFromEachSide()
    {
        const string bipartite = "{(L,R,E) | L is set, R is set, E subset L unorderedcross R}";
        Assert.Equal(2, Parse(bipartite, "({a,b},{x,y},{{a,x},{y,b}})")["E"].Count());
        Assert.ThrowsAny<Exception>(() => Parse(bipartite, "({a,b},{x,y},{{a,b}})"));
        Assert.ThrowsAny<Exception>(() => Parse(bipartite, "({a,b},{x,y},{{a}})"));
    }
}
