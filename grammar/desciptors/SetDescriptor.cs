

using System.Reflection.Metadata.Ecma335;
using System.Threading.Tasks;

using SPADE;
using SPADE.Grammar.Enums;

namespace SPADE.Grammar.descriptor;

class SetDescriptor
{
    public Func<UtilCollection, bool> isMember;

    public Func<UtilCollection> genSet;

    public Dictionary<String, UtilCollection> map;

    // Why an item isn't a member: the first piece of it missing from a part named in the set
    // expression, with that part, or null when the set isn't built from parts (#19).
    private Func<UtilCollection, (string Value, string Part)?> missing = (a) => null;

    // Names declared by nested set definitions in this expression, such as e and w in
    // {(e,w) | ...}. Errors about them belong to the part the nested set constrains.
    public HashSet<string> declaredNames = new();

    // The finite collection this descriptor stands for, when it names one: "N", a literal such as {1,2}, or a union or
    // intersection of those. Null for int, cross products and nested definitions, whose members can only be tested
    // one at a time. A multiset subset constraint uses it to compare how often each element occurs (#1).
    public Func<UtilCollection>? collection;

    public SetDescriptor(Dictionary<String, UtilCollection> _map)
    {
        map = _map;
        isMember = (a) => false;
        genSet = () => new UtilCollection("");
    }

    public SetDescriptor(Dictionary<String, UtilCollection> _map, Func<UtilCollection, bool> _isMember, Func<UtilCollection> _genSet)
    {
        map = _map;
        isMember = _isMember;
        genSet = _genSet;
    }

    // A set built from two others, such as N cross N.
    private SetDescriptor(SetDescriptor left, SetDescriptor right, Func<UtilCollection, bool> _isMember, Func<UtilCollection> _genSet, Func<UtilCollection, (string Value, string Part)?> _missing)
        : this(left.map, _isMember, _genSet)
    {
        missing = _missing;
        declaredNames.UnionWith(left.declaredNames);
        declaredNames.UnionWith(right.declaredNames);
    }
    public SetDescriptor(Dictionary<String, UtilCollection> _map, UtilCollection collection)
    {
        map = _map;
        isMember = (checkedColl) => collection.Contains(checkedColl);
        genSet = () => collection;
        this.collection = () => collection;
    }

    public SetDescriptor(Dictionary<String, UtilCollection> _map, String name)
    {
        map = _map;
        isMember = (checkedColl) => map[name].Contains(checkedColl);
        genSet = () => map[name];
        missing = (checkedColl) => map[name].Contains(checkedColl) ? null : (ConstraintDescriptor.Describe(checkedColl), name);
        collection = () => map[name];
    }

    public SetDescriptor(Dictionary<String, UtilCollection> _map, BuiltInSet builtInSet)
    {
        map = _map;
        if (builtInSet == BuiltInSet.numbers)
        {
            // A single value only: a set or list's text is never a number anyway, but say so.
            isMember = (checkedColl) => checkedColl.IsValue() && NumberValue.IsNumber(checkedColl.ToString());
            genSet = () => throw new Exception("Can't generate infinite number set");
            return;
        }
        isMember = (checkedColl) => checkedColl.IsValue() && IntValue.TryParse(checkedColl.ToString(), out _);
        genSet = () => throw new Exception("Can't generate infinite integer set");
    }

    /// <param name="nested">
    /// True for a definition inside another one, such as {C | C is list int} in "E subset {C | C is list int}". Its
    /// names are its own: once a member is checked, any outer part it shadowed gets its value back (review on #47).
    /// </param>
    public SetDescriptor(Dictionary<string, UtilCollection> _map, FormatDescriptor formatDescriptor, List<ConstraintDescriptor> constraintDescriptors, bool nested = false)
    {
        map = _map;
        declaredNames.UnionWith(formatDescriptor.names);
        // OrderBy is stable, so the other constraints keep their order.
        constraintDescriptors = constraintDescriptors.OrderBy(c => c.DeclaresMultiset ? 0 : 1).ToList();
        isMember = (collection) =>
        {
            Dictionary<string, UtilCollection?> shadowed = new();
            if (nested)
                foreach (string name in formatDescriptor.names)
                    shadowed.TryAdd(name, map.GetValueOrDefault(name));
            try
            {
                formatDescriptor.parseFunc(map, collection);
                // Size names start free for each instance, and are shared by its constraints (#30).
                SizeBindings sizes = new(map, formatDescriptor.names);
                foreach (ConstraintDescriptor constraintDescriptor in constraintDescriptors)
                {
                    constraintDescriptor.check(map, sizes);
                }
                return true;
            }
            finally
            {
                foreach (var (name, value) in shadowed)
                {
                    if (value == null) map.Remove(name);
                    else map[name] = value;
                }
            }
        };

        genSet = () => throw new NotImplementedException("generating every set descriptor not implemented");
    }

    /*
        Func<UtilCollection, bool> _isMember = (a) => 
        Func<UtilCollection> _genSet = () =>
        return new SetDescriptor(_isMember, _genSet);
    */

    /// <summary>
    /// For an item that isn't a member: the first piece of it missing from a part named in the set
    /// expression, and that part. Null when no such piece is found, e.g. for <c>int</c>, <c>number</c> or a set
    /// literal, or when the item has the wrong shape (a value where cross needs a pair).
    /// </summary>
    public (string Value, string Part)? FindMissing(UtilCollection item)
    {
        try
        {
            return missing(item);
        }
        catch (SpadeParseException)
        {
            // A nested set that throws reports its own error, not a missing piece.
            return null;
        }
    }


    // The sets a cross product is made of, when this descriptor is one: [N, A, N] for "N cross A cross N".
    private List<SetDescriptor>? crossFactors;

    public SetDescriptor Cross(SetDescriptor other)
    {
        // "N cross A cross N" reads left to right as (N cross A) cross N, but means triples (n,a,m),
        // as in mathematics, not pairs ((n,a),m). So a cross of a cross adds a factor instead.
        List<SetDescriptor> factors = new(crossFactors ?? new List<SetDescriptor> { this }) { other };
        Func<UtilCollection, bool> _isMember = (a) =>
        {
            if (!a.IsOrdered() || a.Count() != factors.Count) return false;
            for (int i = 0; i < factors.Count; i++)
            {
                if (!factors[i].isMember(a[i])) return false;
            }
            return true;
        };
        Func<UtilCollection> _genSet = () =>
        {
            List<List<UtilCollection>> tuples = new() { new() };
            foreach (SetDescriptor factor in factors)
            {
                List<List<UtilCollection>> longer = new();
                foreach (List<UtilCollection> tuple in tuples)
                {
                    foreach (UtilCollection item in factor.genSet())
                    {
                        longer.Add(new List<UtilCollection>(tuple) { item });
                    }
                }
                tuples = longer;
            }
            UtilCollection set = new("{}");
            foreach (List<UtilCollection> tuple in tuples) set.Add(new UtilCollection(tuple));
            return set;
        };
        Func<UtilCollection, (string Value, string Part)?> _missing = (a) =>
        {
            if (!a.IsOrdered() || a.Count() != factors.Count) return null;
            for (int i = 0; i < factors.Count; i++)
            {
                if (!factors[i].isMember(a[i])) return factors[i].missing(a[i]);
            }
            return null;
        };
        return new SetDescriptor(this, other, _isMember, _genSet, _missing) { crossFactors = factors };
    }

    public SetDescriptor UnorderedCross(SetDescriptor other)
    {
        Func<UtilCollection, bool> _isMember = (a) =>
        {
            // Each member is an unordered pair {x,y}: one element x from the left set and one
            // element y from the right, like the edge {a,b}. A list such as (a,b) is an ordered
            // pair and belongs to cross, and a plain value is not an edge.
            if (a.IsValue() || a.IsOrdered()) return false;

            // {a,a} reads as {a}, so a pair has 1 element (x = y, which must then be in both
            // sets) or 2 (one from each side, either way round). {} and {a,b,c} are not pairs.
            List<UtilCollection> items = a.ToList();
            if (items.Count == 1)
            {
                return isMember(items[0]) && other.isMember(items[0]);
            }
            if (items.Count == 2)
            {
                return (isMember(items[0]) && other.isMember(items[1]))
                    || (isMember(items[1]) && other.isMember(items[0]));
            }
            return false;
        };
        Func<UtilCollection> _genSet = () =>
        {
            UtilCollection set = new("{}");
            foreach (UtilCollection first in genSet())
            {
                foreach (UtilCollection second in other.genSet())
                {
                    UtilCollection pair = new("{}");
                    pair.Add(first);
                    pair.Add(second);
                    set.Add(pair);
                }
            }
            return set;
        };
        Func<UtilCollection, (string Value, string Part)?> _missing = (a) =>
        {
            // Only a pair can be missing a piece; {} or {a,b,c} has the wrong shape.
            if (a.IsValue() || a.IsOrdered() || a.Count() < 1 || a.Count() > 2) return null;
            foreach (UtilCollection item in a)
            {
                if (!isMember(item) && !other.isMember(item))
                {
                    return missing(item) ?? other.missing(item);
                }
            }
            return null;
        };
        return new SetDescriptor(this, other, _isMember, _genSet, _missing);
    }

    public SetDescriptor Union(SetDescriptor other)
    {

        Func<UtilCollection, bool> _isMember = (a) => isMember(a) || other.isMember(a);
        Func<UtilCollection> _genSet = () => genSet().Union(other.genSet());
        // Missing from both sides; the left one is named.
        Func<UtilCollection, (string Value, string Part)?> _missing = (a) => missing(a) ?? other.missing(a);
        return new SetDescriptor(this, other, _isMember, _genSet, _missing) { collection = Combined(other, (a, b) => a.Union(b)) };
    }

    public SetDescriptor Intersect(SetDescriptor other)
    {
        Func<UtilCollection, bool> _isMember = (a) => isMember(a) && other.isMember(a);
        Func<UtilCollection> _genSet = () => genSet().Intersect(other.genSet());
        Func<UtilCollection, (string Value, string Part)?> _missing = (a) => !isMember(a) ? missing(a) : other.missing(a);
        return new SetDescriptor(this, other, _isMember, _genSet, _missing) { collection = Combined(other, (a, b) => a.Intersect(b)) };
    }

    private Func<UtilCollection>? Combined(SetDescriptor other, Func<UtilCollection, UtilCollection, UtilCollection> op)
    {
        Func<UtilCollection>? mine = collection, theirs = other.collection;
        return mine == null || theirs == null ? null : () => op(mine(), theirs());
    }

}