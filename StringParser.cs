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
        codeGen gen = new codeGen();
        ParseTreeWalker.Default.Walk(gen, definitionTree);
        gen.Parse(new UtilCollection(instance));

        ParsedInstance result = new ParsedInstance(gen.map);
#pragma warning disable CS0618 // map is kept for callers written before parse() returned a result.
        map = gen.map;
#pragma warning restore CS0618
        hasParsed = true;
        return result;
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
