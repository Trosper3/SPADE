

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
        collection = () => map[name];
    }

    public SetDescriptor(Dictionary<String, UtilCollection> _map, BuiltInSet builtInSet)
    {
        map = _map;
        isMember = (checkedColl) => int.TryParse(checkedColl.ToString(), out _);
        genSet = () => throw new Exception("Can't generate infinite integer set");
    }

    public SetDescriptor(Dictionary<string, UtilCollection> _map, FormatDescriptor formatDescriptor, List<ConstraintDescriptor> constraintDescriptors)
    {
        map = _map;
        // OrderBy is stable, so the other constraints keep their order.
        constraintDescriptors = constraintDescriptors.OrderBy(c => c.DeclaresMultiset ? 0 : 1).ToList();
        isMember = (collection) =>
        {
            formatDescriptor.parseFunc(map, collection);
            foreach (ConstraintDescriptor constraintDescriptor in constraintDescriptors)
            {
                constraintDescriptor.check(map);
            }
            return true;
        };

        genSet = () => throw new NotImplementedException("generating every set descriptor not implemented");
    }

    /*
        Func<UtilCollection, bool> _isMember = (a) => 
        Func<UtilCollection> _genSet = () =>
        return new SetDescriptor(_isMember, _genSet);
    */


    public SetDescriptor Cross(SetDescriptor other)
    {
        Func<UtilCollection, bool> _isMember = (a) =>
            a.IsOrdered() && a.Count() == 2 && isMember(a[0]) && other.isMember(a[1]);
        Func<UtilCollection> _genSet = () => genSet().Cross(other.genSet());
        return new SetDescriptor(map, _isMember, _genSet);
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
        return new SetDescriptor(map, _isMember, _genSet);
    }

    public SetDescriptor Union(SetDescriptor other)
    {

        Func<UtilCollection, bool> _isMember = (a) => isMember(a) || other.isMember(a);
        Func<UtilCollection> _genSet = () => genSet().Union(other.genSet());
        return new SetDescriptor(map, _isMember, _genSet) { collection = Combined(other, (a, b) => a.Union(b)) };
    }

    public SetDescriptor Intersect(SetDescriptor other)
    {
        Func<UtilCollection, bool> _isMember = (a) => isMember(a) && other.isMember(a);
        Func<UtilCollection> _genSet = () => genSet().Intersect(other.genSet());
        return new SetDescriptor(map, _isMember, _genSet) { collection = Combined(other, (a, b) => a.Intersect(b)) };
    }

    private Func<UtilCollection>? Combined(SetDescriptor other, Func<UtilCollection, UtilCollection, UtilCollection> op)
    {
        Func<UtilCollection>? mine = collection, theirs = other.collection;
        return mine == null || theirs == null ? null : () => op(mine(), theirs());
    }

}