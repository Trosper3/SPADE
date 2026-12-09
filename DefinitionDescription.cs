using Antlr4.Runtime;
using Antlr4.Runtime.Misc;

using SPADE.Grammar;

namespace SPADE;

/// <summary>
/// What a definition string's constraints say a named part is.
/// </summary>
public enum PartKind
{
    /// <summary>No constraint says what the part is.</summary>
    Any,

    /// <summary>"is set".</summary>
    Set,

    /// <summary>"is multiset".</summary>
    Multiset,

    /// <summary>"is list".</summary>
    List,

    /// <summary>"is int".</summary>
    Int,

    /// <summary>"is number": a decimal number such as 2.5, -0.75 or .5; every int is one.</summary>
    Number,

    /// <summary>"is string": a single value, not a set, list or multiset.</summary>
    String,

    /// <summary>"is formula": a boolean formula such as <c>!(x1 &amp; x2) | x3</c>; read it with <see cref="SPADE.Formula.Parse(UtilCollection)"/>.</summary>
    Formula,

    /// <summary>"is cnf": a boolean formula in conjunctive normal form, such as <c>(x1 | !x2) &amp; x3</c>; read it with <see cref="SPADE.Formula.Parse(UtilCollection)"/>.</summary>
    Cnf,

    /// <summary>"subset X", with no "is" type; <see cref="DefinitionPart.Of"/> holds X.</summary>
    Subset,

    /// <summary>"is X" or "in X" where X is another part or a set expression: the part is one member of X; <see cref="DefinitionPart.Of"/> holds X.</summary>
    Member,
}

/// <summary>
/// One named part of a definition string's format, such as N or E in "{(N,E) | ...}".
/// </summary>
public class DefinitionPart
{
    /// <summary>The name as written in the format, e.g. "E".</summary>
    public string Name { get; }

    /// <summary>What the part's constraints say it is. An "is set", "is multiset", "is list", "is int", "is number", "is string", "is formula" or "is cnf" constraint wins over "subset" or "in".</summary>
    public PartKind Kind { get; }

    /// <summary>
    /// The object the part is a subset or member of, as written, e.g. "N unorderedcross N" for "E subset N unorderedcross N".
    /// Taken from the first "subset" constraint, else the first "is X" or "in X" constraint; null when there is neither.
    /// </summary>
    public string? Of { get; }

    /// <summary>Child indices from the outline's root to this part, e.g. [0,1] for E in "((N,E),K)". Empty when the outline is a single name.</summary>
    public IReadOnlyList<int> Path { get; }

    /// <summary>Every top-level constraint on this part, as written, in definition order. Parsing checks each one.</summary>
    public IReadOnlyList<string> Constraints { get; }

    internal DefinitionPart(string name, PartKind kind, string? of, IReadOnlyList<int> path, IReadOnlyList<string> constraints)
    {
        Name = name;
        Kind = kind;
        Of = of;
        Path = path;
        Constraints = constraints;
    }

    public override string ToString()
    {
        return Of == null ? $"{Name}: {Kind}" : $"{Name}: {Kind} of {Of}";
    }
}

/// <summary>
/// The names and types a definition string declares, read without parsing an instance.
/// Only the outermost set's format and constraints describe parts; sets nested inside a constraint are part of that constraint's text.
/// Every constraint described is one parsing checks: a definition with a constraint parsing couldn't check is rejected,
/// by this and by <see cref="StringParser"/> alike.
/// </summary>
public class DefinitionDescription
{
    /// <summary>The format with whitespace removed, e.g. "((N,E),K)".</summary>
    public string Outline { get; }

    /// <summary>The named parts, in the order they appear in <see cref="Outline"/>.</summary>
    public IReadOnlyList<DefinitionPart> Parts { get; }

    private readonly Dictionary<string, DefinitionPart> byName;

    private DefinitionDescription(string outline, List<DefinitionPart> parts)
    {
        Outline = outline;
        Parts = parts.AsReadOnly();
        byName = new();
        foreach (DefinitionPart part in parts)
            byName.TryAdd(part.Name, part);
    }

    /// <summary>The part with this name. Throws KeyNotFoundException when the outline has no such name.</summary>
    public DefinitionPart this[string name]
    {
        get
        {
            if (byName.TryGetValue(name, out DefinitionPart? part)) return part;
            throw new KeyNotFoundException($"The definition {Outline} has no part named {name}");
        }
    }

    /// <summary>Whether the outline has a part with this name.</summary>
    public bool Contains(string name)
    {
        return byName.ContainsKey(name);
    }

    /// <summary>Looks up a part by name without throwing.</summary>
    public bool TryGetPart(string name, out DefinitionPart? part)
    {
        return byName.TryGetValue(name, out part);
    }

    /// <summary>
    /// Reads a definition string such as "{(N,E) | N is set, E subset N unorderedcross N}".
    /// Throws FormatException naming the definition string when it can't be read, or uses a constraint parsing can't check
    /// (the same message <see cref="StringParser"/>'s constructor gives).
    /// </summary>
    public static DefinitionDescription Parse(string definition)
    {
        collParser.SetContext set = DefinitionValidator.Read(definition).set();
        collParser.FormatContext format = set.format();

        // Walk the outline once for its text and the path to every name.
        List<(string name, List<int> path)> names = new();
        string outline = WalkOutline(format, new List<int>(), names);
        HashSet<string> nameSet = names.Select(n => n.name).ToHashSet();

        // DefinitionValidator has made sure every constraint is simple and names a part.
        Dictionary<string, List<collParser.ConstraintContext>> simple = new();
        foreach (string name in nameSet)
            simple[name] = new();
        foreach (collParser.ConstraintContext constraint in set.constraint())
            simple[constraint.TERM().GetText()].Add(constraint);

        List<DefinitionPart> parts = new();
        HashSet<string> seen = new();
        foreach ((string name, List<int> path) in names)
        {
            if (!seen.Add(name)) continue;
            (PartKind kind, string? of) = Classify(simple[name]);
            List<string> texts = simple[name].Select(c => SourceText(c)).ToList();
            parts.Add(new DefinitionPart(name, kind, of, path.AsReadOnly(), texts.AsReadOnly()));
        }

        return new DefinitionDescription(outline, parts);
    }

    // The format's text without whitespace, recording the child-index path to each name.
    private static string WalkOutline(collParser.FormatContext format, List<int> path, List<(string, List<int>)> names)
    {
        if (format.TERM() != null)
        {
            string name = format.TERM().GetText();
            names.Add((name, new List<int>(path)));
            return name;
        }

        collParser.FormatContext[] children = format.format();
        List<string> texts = new();
        for (int i = 0; i < children.Length; i++)
        {
            path.Add(i);
            texts.Add(WalkOutline(children[i], path, names));
            path.RemoveAt(path.Count - 1);
        }
        string open = format.Start.Text;
        string close = open == "{" ? "}" : ")";
        return open + string.Join(",", texts) + close;
    }

    // An "is set/multiset/list/int/number/string/formula/cnf" wins the kind; Of comes from the first subset, else the first membership.
    private static (PartKind, string?) Classify(List<collParser.ConstraintContext> constraints)
    {
        PartKind? type = null;
        string? subsetOf = null;
        string? memberOf = null;

        foreach (collParser.ConstraintContext constraint in constraints)
        {
            string definition = constraint.DEFINITION().GetText();
            collParser.ObjectContext obj = constraint.@object();
            string objText = SourceText(obj);

            if (definition == "subset")
            {
                subsetOf ??= objText;
                continue;
            }

            if (definition == "is")
            {
                if (obj.BUILT_IN() != null)
                {
                    PartKind? builtIn = objText switch
                    {
                        "set" => PartKind.Set,
                        "multiset" => PartKind.Multiset,
                        "list" => PartKind.List,
                        "string" => PartKind.String,
                        _ => null,
                    };
                    type ??= builtIn;
                    continue;
                }
                if (obj.BUILT_IN_SET() != null)
                {
                    type ??= objText == "number" ? PartKind.Number : PartKind.Int;
                    continue;
                }
                // "formula" and "cnf" are plain words to the grammar (#44).
                if (obj.TERM() != null && FormulaParser.IsTypeWord(objText))
                {
                    type ??= objText == "cnf" ? PartKind.Cnf : PartKind.Formula;
                    continue;
                }
            }

            // "is X" / "in X": a member of another part or of a set expression.
            memberOf ??= objText;
        }

        string? of = subsetOf ?? memberOf;
        if (type != null) return (type.Value, of);
        if (subsetOf != null) return (PartKind.Subset, subsetOf);
        if (memberOf != null) return (PartKind.Member, memberOf);
        return (PartKind.Any, null);
    }

    // A rule's text as written in the definition string, spacing included.
    private static string SourceText(ParserRuleContext context)
    {
        return context.Start.InputStream.GetText(Interval.Of(context.Start.StartIndex, context.Stop.StopIndex));
    }
}
