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

    // Tensors belong to the result too, so they are per parse (#30).

    [Fact]
    public void ResultHoldsTheTensors()
    {
        ParsedInstance result = new StringParser("{(C,d) | C is matrix int size m n, d is list int size m}").parse("(((1,2),(3,4)),(5,6))");

        Assert.Equal(new[] { 2, 2 }, result.GetTensor("C").Shape);
        Assert.Equal(6, result.GetTensor("d").GetInt(1));
        Assert.Equal(new[] { "C", "d" }, result.Tensors.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.True(result.TryGetTensor("d", out Tensor? d));
        Assert.Equal(2, d!.Count);
    }

    [Fact]
    public void PartWithoutAnElementTypeIsNotATensor()
    {
        ParsedInstance result = new StringParser("{(N,L) | N is set, L is list}").parse("({1},(1,2))");

        Assert.Throws<KeyNotFoundException>(() => result.GetTensor("L"));
        Assert.False(result.TryGetTensor("N", out _));
        Assert.Empty(result.Tensors);
    }

    [Theory]
    [InlineData("{(C,E) | C is matrix int, E subset {C | C is list int}}")]
    [InlineData("{(C,E) | E subset {C | C is list int}, C is matrix int}")]
    public void ANestedNameDoesNotReplaceTheTopLevelTensorInTheResult(string definition)
    {
        ParsedInstance result = new StringParser(definition).parse("(((1,2),(3,4)),{(5,6,7)})");

        Assert.Equal(new[] { 2, 2 }, result.GetTensor("C").Shape);
        Assert.Equal("((1,2),(3,4))", result["C"].ToString());
        Assert.False(new StringParser("{E | E subset {C | C is list int}}").parse("{(5,6,7)}").TryGetTensor("C", out _));
    }

    [Fact]
    public void LaterParsesDontChangeAResultsTensors()
    {
        StringParser parser = new("{v | v is list int}");
        ParsedInstance first = parser.parse("(1,2)");
        parser.parse("(3,4,5)");

        Assert.Equal(new[] { 2 }, first.GetTensor("v").Shape);
        Assert.Equal(new[] { 3 }, parser.GetTensor("v").Shape);
    }

    [Fact]
    public void TensorsFromOneParserSharedByManyThreads()
    {
        StringParser parser = new("{(n,v) | n is int, v is list int size n}");
        Parallel.For(1, 2001, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            int n = i % 7 + 1;
            string values = string.Join(",", Enumerable.Range(i, n));
            ParsedInstance result = parser.parse($"({n},({values}))");

            Tensor v = result.GetTensor("v");
            Assert.Equal(new[] { n }, v.Shape);
            Assert.Equal(i, v.GetInt(0));
            Assert.Equal(i + n - 1, v.GetInt(n - 1));
        });
    }
}
