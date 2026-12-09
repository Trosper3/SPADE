using System.Diagnostics;
using SPADE;
using Xunit;

namespace SPADE.Tests;

// Contains on a list uses a hash index, so "S subset L" for a list L is linear, not quadratic.
public class ListMembershipTests
{
    private static UtilCollection C(string s) => new UtilCollection(s);

    [Fact]
    public void FindsElementsByValue()
    {
        UtilCollection list = C("(a,{1,2},(x,y),a)");
        Assert.True(list.Contains(C("a")));
        Assert.True(list.Contains(C("{2,1}")));
        Assert.True(list.Contains(C("(x,y)")));
        Assert.False(list.Contains(C("(y,x)")));
        Assert.False(list.Contains(C("{a}")));
        Assert.False(C("()").Contains(C("a")));
    }

    [Fact]
    public void SeesElementsAddedAfterAContainsCall()
    {
        UtilCollection list = C("(a,b)");
        Assert.False(list.Contains(C("c")));

        list.Add(C("c"));
        Assert.True(list.Contains(C("c")));
        Assert.Equal(3, list.Count());
    }

    [Fact]
    public void SeesAnElementReplacedAfterAContainsCall()
    {
        UtilCollection list = C("(a,b)");
        Assert.True(list.Contains(C("a")));

        list[0] = C("z");
        Assert.False(list.Contains(C("a")));
        Assert.True(list.Contains(C("z")));
    }

    [Fact]
    public void ReplacingOneOfTwoCopiesKeepsTheOther()
    {
        UtilCollection list = C("(a,a)");
        Assert.True(list.Contains(C("a")));

        list[0] = C("z");
        Assert.True(list.Contains(C("a")));
    }

    [Fact]
    public void AddingToAnEmptyListWorks()
    {
        UtilCollection list = C("()");
        list.Add(C("1"));
        Assert.True(list.Contains(C("1")));
        Assert.Equal("(1)", list.ToString());
    }

    // Like an element of a set, an element of a list freezes once Contains has hashed it.
    [Fact]
    public void ContainsFreezesTheElementsButNotTheList()
    {
        UtilCollection element = C("{1}");
        UtilCollection list = new UtilCollection(new List<UtilCollection> { element });
        Assert.True(list.Contains(C("{1}")));

        Assert.True(element.IsFrozen());
        Assert.False(list.IsFrozen());
        list.Add(C("2"));
        Assert.True(list.Contains(C("2")));
    }

    [Fact]
    public void FrozenListAnswersFromSeveralThreads()
    {
        UtilCollection list = C("(" + string.Join(",", Enumerable.Range(0, 1000)) + ")").Freeze();
        Parallel.For(0, 2000, i =>
        {
            Assert.Equal(i < 1000, list.Contains(C(i.ToString())));
        });
    }

    [Fact]
    public void SubsetOfALargeListIsFast()
    {
        string values = string.Join(",", Enumerable.Range(0, 50_000));
        StringParser parser = new StringParser("{(L,S) | L is list, S subset L}");

        Stopwatch watch = Stopwatch.StartNew();
        parser.parse($"(({values}),{{{values}}})");
        watch.Stop();

        Assert.Equal(50_000, parser["S"].Count());
        // Scanning the list for each element took over 15 s here; the index takes well under a second.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"took {watch.Elapsed}");
    }
}
