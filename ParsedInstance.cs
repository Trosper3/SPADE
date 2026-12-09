using System.Collections.ObjectModel;

namespace SPADE;

/// <summary>
/// The parts of one parsed instance, by name, as returned by <see cref="StringParser.parse"/>.
/// Each parse gets its own result, so a <see cref="StringParser"/> shared by several threads gives
/// every caller the parts of its own instance. Which names map to which parts never changes.
/// </summary>
/// <remarks>
/// The parts themselves are the parsed collections, not frozen; call <see cref="UtilCollection.Freeze"/>
/// on one before sharing it between threads.
/// </remarks>
public sealed class ParsedInstance
{
    private readonly ReadOnlyDictionary<string, UtilCollection> parts;

    internal ParsedInstance(Dictionary<string, UtilCollection> parts)
    {
        // A copy, so nothing that keeps the parser's dictionary can change this result.
        this.parts = new ReadOnlyDictionary<string, UtilCollection>(new Dictionary<string, UtilCollection>(parts));
    }

    /// <summary>Every named part, read-only.</summary>
    public IReadOnlyDictionary<string, UtilCollection> Parts => parts;

    /// <summary>The part with this name. Throws KeyNotFoundException when the instance has no such part.</summary>
    public UtilCollection this[string name]
    {
        get
        {
            if (parts.TryGetValue(name, out UtilCollection? part)) return part;
            throw new KeyNotFoundException($"The parsed instance has no part named {name}");
        }
    }

    /// <summary>Whether the instance has a part with this name.</summary>
    public bool Contains(string name)
    {
        return parts.ContainsKey(name);
    }

    /// <summary>Looks up a part by name without throwing.</summary>
    public bool TryGetPart(string name, out UtilCollection? part)
    {
        return parts.TryGetValue(name, out part);
    }
}
