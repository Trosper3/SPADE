using SPADE;
using Xunit;

namespace SPADE.Tests;

// A definition never promises a check parsing doesn't run: "in" and "is <set>" are checked as
// membership, and what can't be checked is rejected when the definition is read.
public class DefinitionCheckTests
{
    private static ParsedInstance Parse(string definition, string instance)
    {
        return new StringParser(definition).parse(instance);
    }

    private static string Fails(string definition, string instance)
    {
        return Assert.Throws<SpadeParseException>(() => Parse(definition, instance)).Message;
    }

    // --- "in" and "is <set>" mean "is a member of" ---

    [Theory]
    [InlineData("{(N,K) | N is set, K in N}", "Constraint K in N failed: zzz is not a member")]
    [InlineData("{(N,K) | N is set, K is N}", "Constraint K is N failed: zzz is not a member")]
    public void MembershipIsChecked(string definition, string message)
    {
        Assert.Equal("a", Parse(definition, "({a,b},a)")["K"].ToString());
        Assert.Equal(message, Fails(definition, "({a,b},zzz)"));
    }

    [Fact]
    public void MemberOfAListOrMultiset()
    {
        Parse("{(L,K) | L is list, K in L}", "((x,y),y)");
        Assert.Equal("Constraint K in L failed: z is not a member", Fails("{(L,K) | L is list, K in L}", "((x,y),z)"));
        Parse("{(M,K) | M is multiset, K in M}", "({x,x},x)");
        Fails("{(M,K) | M is multiset, K in M}", "({x,x},y)");
    }

    [Fact]
    public void MemberOfAnUnorderedCross()
    {
        const string definition = "{(N,E) | N is set, E is N unorderedcross N}";
        Parse(definition, "({a,b},{a,b})");
        Parse(definition, "({a,b},{a})");
        Assert.Equal("Constraint E is N unorderedcross N failed: {a,c} is not a member", Fails(definition, "({a,b},{a,c})"));
        Fails(definition, "({a,b},{{a,b}})");
    }

    // A cross of three sets has triples as members, as in mathematics.
    [Fact]
    public void MemberOfACrossOfThreeSets()
    {
        const string definition = "{(N,A,E) | N is set, A is set, E is N cross A cross N}";
        Parse(definition, "({1,2},{a,b},(1,a,2))");
        Fails(definition, "({1,2},{a,b},(1,a,3))");
        Fails(definition, "({1,2},{a,b},((1,a),2))");
        // "is" means one member: a set of triples is not a triple.
        Fails(definition, "({1,2},{a,b},{(1,a,2)})");
    }

    [Fact]
    public void SubsetOfACrossOfThreeSets()
    {
        const string definition = "{(N,A,E) | N is set, A is set, E subset N cross A cross N}";
        Assert.Equal(2, Parse(definition, "({1,2},{a,b},{(1,a,2),(2,b,2)})")["E"].Count());
        Assert.Equal("Constraint E subset N cross A cross N failed: (1,c,2) is not a member", Fails(definition, "({1,2},{a,b},{(1,c,2)})"));
    }

    [Fact]
    public void MemberOfUnionAndIntersection()
    {
        Parse("{(A,B,K) | A is set, B is set, K in A union B}", "({1},{2},2)");
        Fails("{(A,B,K) | A is set, B is set, K in A union B}", "({1},{2},3)");
        Parse("{(A,B,K) | A is set, B is set, K in A intersection B}", "({1,2},{2},2)");
        Fails("{(A,B,K) | A is set, B is set, K in A intersection B}", "({1,2},{2},1)");
    }

    [Fact]
    public void InIntIsMembership()
    {
        Parse("{K | K in int}", "7");
        Fails("{K | K in int}", "seven");
        Fails("{K | K in int}", "{7}");
    }

    // --- Definitions Redux uses ---

    [Fact]
    public void ReduxGraph()
    {
        const string definition = "{((N,E),K) | N is set, E subset N unorderedcross N, K is int}";
        Parse(definition, "(({1,2,3},{{1,2},{2,3}}),2)");
        Fails(definition, "(({1,2,3},{{1,2,3}}),2)");
        Fails(definition, "(({1,2,3},{{1,4}}),2)");
    }

    [Fact]
    public void ReduxDirectedGraphWithNestedPairs()
    {
        const string definition = "{(N,E) | N is set, E subset {(u,v) | u is N, v is N}}";
        Assert.Equal(2, Parse(definition, "({a,b},{(a,b),(b,a)})")["E"].Count());
        Assert.Equal("Constraint u is N failed: z is not a member", Fails(definition, "({a,b},{(z,a)})"));
        Assert.Equal("Constraint v is N failed: z is not a member", Fails(definition, "({a,b},{(a,b),(b,z)})"));
    }

    [Fact]
    public void ReduxWeightedGraph()
    {
        const string definition = "{(N,E) | N is set, E subset {(e, w) | e is N unorderedcross N, w is int}}";
        Parse(definition, "({1,2,3},{({1,2},4),({2,3},5)})");
        Assert.Equal("Constraint e is N unorderedcross N failed: {1,9} is not a member", Fails(definition, "({1,2,3},{({1,9},4)})"));
        Fails(definition, "({1,2,3},{({1,2},heavy)})");
    }

    [Fact]
    public void ReduxDirectedWeightedGraph()
    {
        const string definition = "{(N,E) | N is set, E subset {(e,w) | e is N cross N, w is int}}";
        Parse(definition, "({1,2},{((1,2),4),((2,1),5)})");
        Fails(definition, "({1,2},{((1,3),4)})");
    }

    [Fact]
    public void ReduxSetCover()
    {
        const string definition = "{(U,S) | U is set, S subset {a | a subset U}}";
        Parse(definition, "({1,2,3},{{1},{2,3}})");
        Assert.Equal("Constraint a subset U failed: 4 is not a member", Fails(definition, "({1,2,3},{{1},{4}})"));
    }

    [Fact]
    public void ReduxAutomatonShape()
    {
        const string definition = "{((N,A,E,S,F),I) | N is set, A is set, E subset N cross A cross N, S in N, F subset N, I is list}";
        Parse(definition, "(({1,2,3},{a,b},{(1,a,2),(1,b,3),(2,a,2)},1,{2}),(b,b,a))");
        Assert.Equal("Constraint S in N failed: 4 is not a member", Fails(definition, "(({1,2,3},{a,b},{(1,a,2)},4,{2}),(a))"));
        Fails(definition, "(({1,2,3},{a,b},{(1,a,2)},1,{5}),(a))");
    }

    // --- What parsing can't check is rejected when the definition is read ---

    [Theory]
    [InlineData("{(A,B) | A is set or B is set}", "\"A is set or B is set\" combines constraints with or")]
    [InlineData("{(A,B) | A is set and B is set}", "\"A is set and B is set\" combines constraints with and")]
    [InlineData("{A | not A is int}", "\"not A is int\" combines constraints with not")]
    [InlineData("{N | N subset {a,b}}", "{a,b} is a literal set")]
    [InlineData("{N | N subset (a,b)}", "\"N subset (a,b)\" uses the literal list (a,b)")]
    [InlineData("{N | X is set}", "\"X is set\" constrains X, which the format N doesn't declare")]
    [InlineData("{(N,K) | N is set, K in M}", "\"K in M\" refers to M, which isn't a name in the format")]
    [InlineData("{(N,E) | N is set, E subset {(u,v) | N is set}}", "\"N is set\" constrains N, which the format (u,v) doesn't declare")]
    [InlineData("{(N,E) | N is set, E subset {(u,v) | u in X}}", "\"u in X\" refers to X")]
    [InlineData("{G | G is graph}", "\"G is graph\": graph is not a type SPADE checks; it checks set, multiset, list, int, number, string")]
    [InlineData("{G | G is weightedGraph}", "weightedGraph is not a type SPADE checks")]
    [InlineData("{N | N in set}", "\"N in set\": set is a type, so write \"N is set\"")]
    [InlineData("{N | N subset list}", "\"N subset list\": list is a type, so write \"N is list\"")]
    [InlineData("{E | E subset set cross set}", "set is a type, not a set to combine")]
    [InlineData("{a,b}", "is a list of values, not a format followed by |")]
    [InlineData("{C | C is tensor 0 int}", "a tensor's number of dimensions must be a whole number")]
    [InlineData("{C | C subset list int}", "can only follow \"is\"")]
    public void UncheckableDefinitionsAreRejected(string definition, string reason)
    {
        FormatException fromParser = Assert.Throws<FormatException>(() => new StringParser(definition));
        Assert.StartsWith($"Definition string \"{definition}\"", fromParser.Message);
        Assert.Contains(reason, fromParser.Message);

        // The description fails the same way, rather than describing a check that wouldn't run.
        FormatException fromDefinition = Assert.Throws<FormatException>(() => DefinitionDescription.Parse(definition));
        Assert.Equal(fromParser.Message, fromDefinition.Message);
    }
}
