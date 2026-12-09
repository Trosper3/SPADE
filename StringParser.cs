using System.Diagnostics;
using System.Net.Http.Headers;
using Antlr4.Runtime;
using Antlr4.Runtime.Misc;
using Antlr4.Runtime.Tree;

using SPADE.Grammar;

namespace SPADE;

public class StringParser
{
    readonly string format;

    /// <summary>
    /// The parts of the last instance parsed, for single-threaded callers. Two threads parsing at once
    /// overwrite it; use the <see cref="ParsedInstance"/> that <see cref="parse"/> returns instead.
    /// </summary>
    [Obsolete("Use the ParsedInstance that parse() returns; this keeps only the last parse, so threads overwrite it.")]
    public Dictionary<string, UtilCollection> map = new();

    // Each part read as a tensor in the last instance parsed, for GetTensor (#30).
    private Dictionary<string, Tensor> tensors = new();

    private volatile bool hasParsed;

    // The definition string's parse tree, read and checked once when the parser is made. Parsing an
    // instance only reads it, so several threads can parse with one StringParser at once.
    private readonly IParseTree definitionTree;

    private DefinitionDescription? definition;

    /// <summary>
    /// The names and types the definition string declares, read without parsing an instance.
    /// Read on first use; safe to read from several threads, which all get the same object.
    /// </summary>
    public DefinitionDescription Definition =>
        LazyInitializer.EnsureInitialized(ref definition, () => DefinitionDescription.Parse(format));

    /// <summary>
    /// Makes a parser for instances of a definition string such as "{(N,E) | N is set, E subset N unorderedcross N}".
    /// Throws FormatException naming the definition string, and the position of the first error, when it can't be read;
    /// a malformed definition is rejected rather than guessed at. Also throws FormatException when the definition uses
    /// a constraint parsing can't check, such as "A is set or B is set", "N subset {a,b}", a constraint on a name the
    /// format doesn't declare, or a type such as "G is graph".
    /// </summary>
    public StringParser(string f)
    {
        definitionTree = DefinitionValidator.Read(f);
        format = f;
        hasParsed = false;
    }

    /// <summary>
    /// Parses an instance string and returns its parts. Throws <see cref="SpadeParseException"/> when the instance
    /// can't be read or doesn't fit the definition. Safe to call from several threads at once on one StringParser;
    /// each call returns its own result. The parser's indexer and <c>map</c> keep the last parse, for older callers.
    /// </summary>
    public ParsedInstance parse(string instance)
    {
        codeGen gen = new codeGen(format);
        ParseTreeWalker.Default.Walk(gen, definitionTree);
        gen.Parse(new UtilCollection(instance));

        ParsedInstance result = new ParsedInstance(gen.map, gen.tensors);
#pragma warning disable CS0618 // map is kept for callers written before parse() returned a result.
        map = gen.map;
        tensors = gen.tensors;
#pragma warning restore CS0618
        hasParsed = true;
        return result;
    }

    /// <summary>
    /// A part of the last instance parsed declared "is list int", "is matrix int" or "is tensor 3 number", read as a
    /// tensor with a shape (#30). Throws KeyNotFoundException when the part isn't declared with an element type.
    /// When several threads parse with this parser, use <see cref="ParsedInstance.GetTensor"/> on the result instead.
    /// </summary>
    public Tensor GetTensor(string key)
    {
        if (!hasParsed) throw new InvalidOperationException("Must parse an instance string first");
        if (tensors.TryGetValue(key, out Tensor? tensor)) return tensor;
        throw new KeyNotFoundException($"{key} is not declared as a list, matrix or tensor with an element type");
    }

    /// <summary>Looks up a part of the last instance parsed read as a tensor without throwing; false when there is none.</summary>
    public bool TryGetTensor(string key, out Tensor? tensor)
    {
        if (!hasParsed) throw new InvalidOperationException("Must parse an instance string first");
        return tensors.TryGetValue(key, out tensor);
    }

    /// <summary>
    /// A part of the last instance parsed. When several threads parse with this parser, use the
    /// <see cref="ParsedInstance"/> that <see cref="parse"/> returns instead.
    /// </summary>
    public UtilCollection this[string key]
    {
        get
        {
            if (!hasParsed) throw new InvalidOperationException("Must parse an instance string first");
#pragma warning disable CS0618
            return map[key];
#pragma warning restore CS0618
        }
    }
}
