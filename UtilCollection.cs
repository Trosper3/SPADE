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

    internal static UtilCollection FromSetItems(List<UtilCollection> items)
    {
        return FromOwnedSet(new HashSet<UtilCollection>(items));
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
        if (isOrdered)
        {
            (list ??= new()).Add(item);
            index?.Add(item);
        }
        else
        {
            (set ??= new()).Add(item);
        }
    }

    public IEnumerator GetEnumerator()
    {
        if (isValue) throw new InvalidOperationException("Cannot enumerate over a value");

        if (isOrdered)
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

    public bool Contains(UtilCollection collection)
    {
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
        if (isOrdered)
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
        return int.Parse(ToString());
    }

    public UtilCollection Intersect(UtilCollection other)
    {
        if (isOrdered != other.isOrdered) throw new InvalidOperationException("Can't take the intersection of a set and a list");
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

        // A value, a list and a set are never equal to each other, even when empty.
        if (isValue != other.isValue || isOrdered != other.isOrdered) return false;

        if (isValue)
        {
            return value == other.value;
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

    override public string ToString()
    {
        if (isValue)
        {
            return value!;
        }

        StringBuilder sb = new StringBuilder();
        AppendTo(sb);
        return sb.ToString();
    }

    // Builds the text in one buffer; adding strings with += copied it once per element.
    private void AppendTo(StringBuilder sb)
    {
        if (isValue)
        {
            sb.Append(value);
            return;
        }

        sb.Append(isOrdered ? '(' : '{');
        bool first = true;
        foreach (UtilCollection item in ToList())
        {
            if (!first) sb.Append(',');
            item.AppendTo(sb);
            first = false;
        }
        sb.Append(isOrdered ? ')' : '}');
    }
}
