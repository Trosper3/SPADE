using SPADE;
using Xunit;

namespace SPADE.Tests;

// parse() returns its own result, so one StringParser can be shared by several threads.
public class ParsedInstanceTests
{
    private const string Graph = "{(N,E) | N is set, E subset N unorderedcross N}";

    [Fact]
    public void ResultHoldsTheParts()
    {
        ParsedInstance result = new StringParser(Graph).parse("({1,2},{{1,2}})");

        Assert.Equal(new UtilCollection("{1,2}"), result["N"]);
        Assert.Equal(new UtilCollection("{{1,2}}"), result["E"]);
        Assert.Equal(new[] { "E", "N" }, result.Parts.Keys.OrderBy(k => k));
        Assert.True(result.Contains("E"));
        Assert.True(result.TryGetPart("N", out UtilCollection? n));
        Assert.Equal(2, n!.Count());
    }

    [Fact]
    public void MissingPartThrowsKeyNotFound()
    {
        ParsedInstance result = new StringParser(Graph).parse("({1,2},{})");

        KeyNotFoundException e = Assert.Throws<KeyNotFoundException>(() => result["K"]);
        Assert.Contains("K", e.Message);
        Assert.False(result.Contains("K"));
        Assert.False(result.TryGetPart("K", out _));
    }

    [Fact]
    public void PartsAreReadOnly()
    {
        ParsedInstance result = new StringParser(Graph).parse("({1,2},{})");
        Assert.False(result.Parts is IDictionary<string, UtilCollection> d && !d.IsReadOnly);
    }

    [Fact]
    public void LaterParsesDontChangeAResult()
    {
        StringParser parser = new(Graph);
        ParsedInstance first = parser.parse("({1,2},{{1,2}})");
        ParsedInstance second = parser.parse("({a,b,c},{{a,c}})");

        Assert.Equal(new UtilCollection("{1,2}"), first["N"]);
        Assert.Equal(new UtilCollection("{a,b,c}"), second["N"]);
    }

    // Callers written before parse() returned a result still read the last parse from the parser.
    [Fact]
    public void ParserIndexerAndMapKeepTheLastParse()
    {
        StringParser parser = new(Graph);
        parser.parse("({1,2},{{1,2}})");
        parser.parse("({a,b,c},{{a,c}})");

        Assert.Equal(new UtilCollection("{a,b,c}"), parser["N"]);
#pragma warning disable CS0618
        Assert.Equal(new UtilCollection("{{a,c}}"), parser.map["E"]);
#pragma warning restore CS0618
    }

    [Fact]
    public void FailedParseThrowsAndReturnsNothing()
    {
        StringParser parser = new(Graph);
        parser.parse("({1,2},{{1,2}})");
        Assert.Throws<SpadeParseException>(() => parser.parse("({1,2},{{1,9}})"));
        Assert.Equal(new UtilCollection("{1,2}"), parser.parse("({1,2},{})")["N"]);
    }

    [Fact]
    public void OneParserSharedByManyThreads()
    {
        StringParser parser = new("{((N,E),K) | N is set, E subset N unorderedcross N, K is int}");
        Parallel.For(0, 2000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            string nodes = string.Join(",", Enumerable.Range(i, 5));
            ParsedInstance result = parser.parse($"(({{{nodes}}},{{{{{i},{i + 1}}},{{{i + 3},{i + 4}}}}}),{i})");

            Assert.Equal(i.ToString(), result["K"].ToString());
            Assert.Equal(new UtilCollection($"{{{nodes}}}"), result["N"]);
            Assert.Equal(new UtilCollection($"{{{{{i},{i + 1}}},{{{i + 3},{i + 4}}}}}"), result["E"]);
        });
    }

    [Fact]
    public void DefinitionIsTheSameObjectOnEveryThread()
    {
        StringParser parser = new(Graph);
        DefinitionDescription[] seen = new DefinitionDescription[64];
        Parallel.For(0, seen.Length, i => seen[i] = parser.Definition);
        Assert.All(seen, d => Assert.Same(seen[0], d));
    }
}
