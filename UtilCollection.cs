using System.Collections;
using System.Runtime.Serialization;
using System.Text;

namespace SPADE;

#pragma warning disable CS1591

public class UtilCollection
{
    // Made only when needed: a value uses neither, a set only `set`, a list only `list`. An
    // instance can hold millions of values, and two empty containers each more than doubled them.
    private HashSet<UtilCollection>? set;
    private List<UtilCollection>? list;
    private string? value;

    // Shared stand-ins for a container not made yet. Only ever read, never changed.
    private static readonly HashSet<UtilCollection> NoSet = new();
    private static readonly List<UtilCollection> NoList = new();

    // A list's elements, hashed, so Contains on a list takes O(1) on average instead of a scan:
    // checking "S subset L" for a list L was O(n²). Built on the first Contains, kept in step by
    // Add, and dropped when an element is replaced. Building it hashes, and so freezes, the
    // elements (not the list), as putting them in a set would. On a frozen list it never goes
    // stale, and building it twice from two threads at once only wastes work.
    private volatile HashSet<UtilCollection>? index;

    private bool isOrdered;
    private bool isValue;

    // A multiset keeps every occurrence in `list`, in input order, and how often each element
    // occurs in `counts` (#1). It is unordered, like a set.
    private bool isMultiset;
    private Dictionary<UtilCollection, int>? counts;

    // For a set read from an instance string: every element as written, duplicates included,
    // so the set can still be read as a multiset if its definition says so. Null until there is
    // a duplicate, since until then it would hold the same elements as `set`.
    private List<UtilCollection>? occurrences;
    private bool tracksOccurrences;

    // Set the first time this collection is hashed. A HashSet keeps an element under the hash it
    // had when it went in, so changing the element (or anything inside it) afterwards would leave
    // it under a stale hash, and lookups would quietly miss it. Once frozen, every change throws.
    // Hashing a list or set hashes its elements, so they freeze too, all the way down.
    // volatile: GetHashCode writes hashCode before frozen, so a thread that sees frozen also sees
    // the hash. A frozen collection is safe to read from several threads.
    private volatile bool frozen;
    private int hashCode;

    public UtilCollection()
    {

    }

    /// <summary>
    /// Reads an instance string such as <c>({1,2},{(1,2)})</c>. Throws
    /// <see cref="SpadeParseException"/> if it isn't a well-formed value, set or list.
    /// See <see cref="InstanceScanner"/> for how whitespace is handled.
    /// </summary>
    public UtilCollection(string instance)
    {
        UtilCollection parsed = InstanceScanner.Parse(instance);
        set = parsed.set;
        list = parsed.list;
        value = parsed.value;
        isOrdered = parsed.isOrdered;
        isValue = parsed.isValue;
        isMultiset = parsed.isMultiset;
        counts = parsed.counts;
        occurrences = parsed.occurrences;
        tracksOccurrences = parsed.tracksOccurrences;
    }

    internal static UtilCollection FromValue(string value)
    {
        return new UtilCollection { value = value, isValue = true };
    }

    // The scanner's own lists, taken over rather than copied: nothing else holds them.
    internal static UtilCollection FromListItems(List<UtilCollection> items)
    {
        items.TrimExcess();
        return new UtilCollection { list = items, isOrdered = true };
    }

    // A set read from an instance string keeps its elements as written only when some were
    // duplicates; without duplicates they are just the set's own elements.
    internal static UtilCollection FromSetItems(List<UtilCollection> items)
    {
        UtilCollection result = FromOwnedSet(new HashSet<UtilCollection>(items));
        result.tracksOccurrences = true;
        if (result.set!.Count != items.Count)
        {
            items.TrimExcess();
            result.occurrences = items;
        }
        return result;
    }

    private static UtilCollection FromOwnedSet(HashSet<UtilCollection> items)
    {
        return new UtilCollection { set = items };
    }

    public UtilCollection(HashSet<string> set_)
    {
        isOrdered = false;
        set = new();
        foreach (string i in set_)
        {
            set.Add(new UtilCollection(i));
        }
    }

    public UtilCollection(HashSet<HashSet<string>> set_)
    {
        isOrdered = false;
        set = new();
        foreach (HashSet<string> i in set_)
        {
            set.Add(new UtilCollection(i));
        }
    }

    // Both copy, so later changes to the caller's list or set can't change this collection.
    public UtilCollection(List<UtilCollection> list__)
    {
        list = new List<UtilCollection>(list__);
        isOrdered = true;
    }

    public UtilCollection(HashSet<UtilCollection> set__)
    {
        set = new HashSet<UtilCollection>(set__);
        isOrdered = false;
    }

    public UtilCollection this[int index]
    {
        get
        {
            if (!isOrdered) throw new InvalidOperationException("Cannot index into a set");
            return ListOrEmpty[index];
        }
        set
        {
            if (!isOrdered) throw new InvalidOperationException("Cannot index into a set");
            ThrowIfFrozen();
            ListOrEmpty[index] = value;
            // The old element may not be anywhere else in the list now, so start the index again.
            this.index = null;
        }
    }

    public void Add(UtilCollection item)
    {
        ThrowIfFrozen();
        if (isMultiset)
        {
            (list ??= new()).Add(item);
            counts![item] = CountOf(item) + 1;
        }
        else if (isOrdered)
        {
            (list ??= new()).Add(item);
            index?.Add(item);
        }
        else
        {
            set ??= new();
            if (tracksOccurrences && occurrences == null && set.Contains(item))
            {
                // The first duplicate: from here on the elements as written differ from the set's.
                occurrences = set.ToList();
            }
            set.Add(item);
            occurrences?.Add(item);
        }
    }

    public IEnumerator GetEnumerator()
    {
        if (isValue) throw new InvalidOperationException("Cannot enumerate over a value");

        if (isOrdered || isMultiset)
            return ListOrEmpty.GetEnumerator();
        else
            return SetOrEmpty.GetEnumerator();
    }

    public void assertPair(int len)
    {
        if (!isOrdered || Count() != len)
            throw new InvalidOperationException("Not a list of correct length");
    }

    public void assertPair()
    {
        assertPair(2);
    }

    public void assertCount(int len)
    {
        if (len != Count())
        {
            throw new InvalidOperationException("collection has incorrect length");
        }
    }

    public void assertOrdered()
    {
        if (!isOrdered) throw new InvalidOperationException("Not ordered");
    }

    public void assertUnordered()
    {
        if (isOrdered) throw new InvalidOperationException("Ordered");
    }

    public bool IsUnordered()
    {
        return !isOrdered;
    }
    public bool IsOrdered()
    {
        return isOrdered;
    }

    public bool IsValue()
    {
        return isValue;
    }

    public bool IsMultiset()
    {
        return isMultiset;
    }

    /// <summary>
    /// The same elements as a multiset. For a set read from an instance string, this brings back
    /// the duplicates the set dropped, so <c>{3,3,2,2}</c> gives four elements. Only for sets and multisets.
    /// </summary>
    public UtilCollection AsMultiset()
    {
        if (isValue || isOrdered) throw new InvalidOperationException("Only a set can be read as a multiset");
        if (isMultiset) return this;

        UtilCollection multiset = new UtilCollection { isMultiset = true, counts = new() };
        foreach (UtilCollection item in occurrences ?? SetOrEmpty.ToList())
        {
            multiset.Add(item);
        }
        return multiset;
    }

    /// <summary>How many times item occurs: 0 or 1 in a set, any number in a multiset or list.</summary>
    public int CountOf(UtilCollection item)
    {
        if (isValue) throw new InvalidOperationException("Cannot count in a value");
        if (isMultiset) return counts!.TryGetValue(item, out int n) ? n : 0;
        if (isOrdered) return ListOrEmpty.Count(x => x.Equals(item));
        return SetOrEmpty.Contains(item) ? 1 : 0;
    }

    /// <summary>
    /// True if every element occurs in other at least as often as it does here, so the multiset
    /// {7,7} is in {7,7,1} but not in {7,1}. Only for sets and multisets.
    /// </summary>
    public bool IsSubsetOf(UtilCollection other)
    {
        if (isValue || isOrdered || other.isValue || other.isOrdered)
            throw new InvalidOperationException("IsSubsetOf needs two sets or multisets");

        IEnumerable<UtilCollection> distinct = isMultiset ? counts!.Keys : SetOrEmpty;
        return distinct.All(item => CountOf(item) <= other.CountOf(item));
    }

    public bool Contains(UtilCollection collection)
    {
        if (isMultiset)
        {
            return counts!.ContainsKey(collection);
        }
        if (isOrdered)
        {
            return ListIndex().Contains(collection);
        }
        else
        {
            return SetOrEmpty.Contains(collection);
        }
    }

    private HashSet<UtilCollection> ListIndex()
    {
        HashSet<UtilCollection>? built = index;
        if (built == null)
        {
            // Filled before it is shared, so another thread never sees it half built.
            built = new HashSet<UtilCollection>(ListOrEmpty);
            index = built;
        }
        return built;
    }
    public int Count()
    {
        if (isOrdered || isMultiset)
        {
            return ListOrEmpty.Count;
        }
        else
        {
            return SetOrEmpty.Count;
        }
    }

    public int parseInt()
    {
        return SPADE.Grammar.Enums.IntValue.Parse(ToString());
    }

    public UtilCollection Intersect(UtilCollection other)
    {
        if (isOrdered != other.isOrdered) throw new InvalidOperationException("Can't take the intersection of a set and a list");
        if (isMultiset != other.isMultiset) throw new InvalidOperationException("Can't take the intersection of a set and a multiset");
        if (isMultiset)
        {
            // Each element occurs as often as in whichever side has fewer.
            UtilCollection result = new UtilCollection { isMultiset = true, counts = new() };
            foreach (UtilCollection item in ListOrEmpty)
            {
                if (result.CountOf(item) < other.CountOf(item)) result.Add(item);
            }
            return result;
        }
        if (!isOrdered)
        {
            return FromOwnedSet(SetOrEmpty.Intersect(other.SetOrEmpty).ToHashSet());
        }
        else
        {
            throw new NotImplementedException();
        }
    }

    public UtilCollection Union(UtilCollection other)
    {
        if (isOrdered != other.isOrdered) throw new InvalidOperationException("Can't take the union of a set and a list");
        if (isMultiset != other.isMultiset) throw new InvalidOperationException("Can't take the union of a set and a multiset");
        if (isMultiset)
        {
            // Each element occurs as often as in whichever side has more.
            UtilCollection result = new UtilCollection { isMultiset = true, counts = new() };
            foreach (UtilCollection item in ListOrEmpty) result.Add(item);
            foreach (UtilCollection item in other.ListOrEmpty)
            {
                if (result.CountOf(item) < other.CountOf(item)) result.Add(item);
            }
            return result;
        }
        if (!isOrdered)
        {
            return FromOwnedSet(SetOrEmpty.Union(other.SetOrEmpty).ToHashSet());
        }
        else
        {
            throw new NotImplementedException();
        }
    }

    public UtilCollection Cross(UtilCollection other)
    {
        UtilCollection ret = new UtilCollection();
        foreach (UtilCollection a in this)
        {
            foreach (UtilCollection b in other)
            {
                UtilCollection add = new UtilCollection(new List<UtilCollection> { a, b });
                ret.Add(add);
            }
        }
        return ret;
    }

    public override bool Equals(object? obj)
    {
        if (obj == null || GetType() != obj.GetType()) return false;

        UtilCollection other = (UtilCollection)obj;

        // A value, a list, a set and a multiset are never equal to each other, even when empty.
        if (isValue != other.isValue || isOrdered != other.isOrdered || isMultiset != other.isMultiset) return false;

        if (isValue)
        {
            return value == other.value;
        }

        if (isMultiset)
        {
            return ListOrEmpty.Count == other.ListOrEmpty.Count
                && counts!.Count == other.counts!.Count
                && counts.All(entry => other.CountOf(entry.Key) == entry.Value);
        }

        if (isOrdered)
        {
            return ListOrEmpty.SequenceEqual(other.ListOrEmpty);
        }
        else
        {
            return SetOrEmpty.SetEquals(other.SetOrEmpty);
        }
    }

    public bool NotEquals(object? obj)
    {
        if (Equals(obj)) return false;
        return true;
    }

    // Freezes this collection and everything inside it, so it can be shared between threads, or
    // kept, knowing nothing will change it. Hashing does the freezing, all the way down.
    public UtilCollection Freeze()
    {
        GetHashCode();
        return this;
    }

    public bool IsFrozen()
    {
        return frozen;
    }

    private void ThrowIfFrozen()
    {
        if (frozen)
        {
            throw new InvalidOperationException(
                "This collection has been hashed (it is in a set or used as a key) and can't be changed; "
                + "build it fully before adding it to a set.");
        }
    }

    // The first call freezes the collection, so the hash can't change and is worked out only once.
    public override int GetHashCode()
    {
        if (!frozen)
        {
            hashCode = ComputeHashCode();
            frozen = true;
        }
        return hashCode;
    }

    private int ComputeHashCode()
    {
        if (isValue)
        {
            return value!.GetHashCode();
        }

        if (isOrdered)
        {
            HashCode hash = new HashCode();
            hash.Add(isOrdered);
            foreach (UtilCollection item in ListOrEmpty)
            {
                hash.Add(item);
            }
            return hash.ToHashCode();
        }

        if (isMultiset)
        {
            // Order-independent, like a set, but every occurrence counts.
            int total = 0;
            foreach (UtilCollection item in ListOrEmpty)
            {
                total = unchecked(total + item.GetHashCode());
            }
            return HashCode.Combine(isOrdered, isMultiset, ListOrEmpty.Count, total);
        }

        // Sets are equal regardless of order, so combine element hashes with
        // an order-independent sum rather than hashing ToString(), which
        // follows insertion order.
        int sum = 0;
        foreach (UtilCollection item in SetOrEmpty)
        {
            sum = unchecked(sum + item.GetHashCode());
        }
        return HashCode.Combine(isOrdered, SetOrEmpty.Count, sum);
    }

    public List<UtilCollection> ToList()
    {
        if (isMultiset)
        {
            // A copy, so changes to it can't get out of step with the counts.
            return new List<UtilCollection>(ListOrEmpty);
        }
        if (isOrdered)
        {
            // A copy, so changes to it can't reach a collection that may already be frozen.
            return new List<UtilCollection>(ListOrEmpty);
        }
        else
        {
            return SetOrEmpty.ToList();
        }
    }

    private HashSet<UtilCollection> SetOrEmpty => set ?? NoSet;

    private List<UtilCollection> ListOrEmpty => list ?? NoList;

    /// <summary>
    /// A set or list as an instance string that reads back as the same collection. A value inside it
    /// is quoted when it has to be, such as <c>{"a,b",c}</c>. A value on its own is its text, unquoted,
    /// so <c>"hello, world"</c> read alone gives <c>hello, world</c>.
    /// </summary>
    override public string ToString()
    {
        if (isValue)
        {
            return value!;
        }

        StringBuilder sb = new StringBuilder();
        AppendTo(sb, int.MaxValue);
        return sb.ToString();
    }

    /// <summary>
    /// The text, cut to <paramref name="maxLength"/> characters and "..." when it is longer. Stops
    /// building once past the limit, so a short description of a huge collection stays cheap.
    /// </summary>
    internal string ToShortString(int maxLength)
    {
        StringBuilder sb = new StringBuilder();
        // A value on its own is its text, unquoted, as in ToString.
        if (isValue) sb.Append(value, 0, Math.Min(value!.Length, maxLength + 1));
        else AppendTo(sb, maxLength + 1);
        return sb.Length <= maxLength ? sb.ToString() : sb.ToString(0, maxLength) + "...";
    }

    // Builds the text in one buffer; adding strings with += copied it once per element. Stops once
    // the buffer holds limit characters.
    private void AppendTo(StringBuilder sb, int limit)
    {
        if (isValue)
        {
            // Inside a collection, a value that couldn't be read back as written, such as
            // "hello, world", is quoted (#22). Every other value is written as it is.
            string text = InstanceScanner.NeedsQuotes(value!) ? InstanceScanner.Quote(value!) : value!;
            sb.Append(text, 0, Math.Min(text.Length, Math.Max(0, limit - sb.Length)));
            return;
        }

        sb.Append(isOrdered ? '(' : '{');
        bool first = true;
        foreach (UtilCollection item in this)
        {
            if (sb.Length >= limit) return;
            if (!first) sb.Append(',');
            item.AppendTo(sb, limit);
            first = false;
        }
        sb.Append(isOrdered ? ')' : '}');
    }
}
