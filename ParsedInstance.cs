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
    private readonly ReadOnlyDictionary<string, Tensor> tensors;

    internal ParsedInstance(Dictionary<string, UtilCollection> parts, Dictionary<string, Tensor> tensors)
    {
        // Copies, so nothing that keeps the parser's dictionaries can change this result.
        this.parts = new ReadOnlyDictionary<string, UtilCollection>(new Dictionary<string, UtilCollection>(parts));
        this.tensors = new ReadOnlyDictionary<string, Tensor>(new Dictionary<string, Tensor>(tensors));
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

    /// <summary>
    /// Every top-level part declared "is list int", "is matrix int" or "is tensor 3 number", read as a tensor (#30),
    /// read-only. A part of a nested definition is never here, even when it shares a top-level part's name.
    /// </summary>
    public IReadOnlyDictionary<string, Tensor> Tensors => tensors;

    /// <summary>
    /// A part declared "is list int", "is matrix int" or "is tensor 3 number", read as a tensor with a shape (#30).
    /// Throws KeyNotFoundException when the part isn't declared with an element type.
    /// </summary>
    public Tensor GetTensor(string name)
    {
        if (tensors.TryGetValue(name, out Tensor? tensor)) return tensor;
        throw new KeyNotFoundException($"{name} is not declared as a list, matrix or tensor with an element type");
    }

    /// <summary>Looks up a part read as a tensor without throwing; false when there is none.</summary>
    public bool TryGetTensor(string name, out Tensor? tensor)
    {
        return tensors.TryGetValue(name, out tensor);
    }
}
