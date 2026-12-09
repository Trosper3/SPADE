using Antlr4.Runtime;
using Antlr4.Runtime.Misc;

using SPADE.Grammar;
using SPADE.Grammar.descriptor;

namespace SPADE;

/// <summary>
/// Rejects definition strings the grammar reads but parsing can't check, so a definition never
/// promises a check that doesn't run. Both <see cref="StringParser"/> and
/// <see cref="DefinitionDescription"/> read definitions through <see cref="Read"/>, so they accept
/// and reject the same strings with the same message.
/// </summary>
/// <remarks>
/// Rejected, with a FormatException naming the definition and the construct:
/// <list type="bullet">
/// <item>compound constraints (and, or, not and the rest): parsing has no way to check them;</item>
/// <item>literal sets and lists such as <c>N subset {a,b}</c>;</item>
/// <item>a constraint on a name its set's format doesn't declare, or a reference to a name no enclosing format declares;</item>
/// <item>a type parsing doesn't check, such as <c>G is graph</c>, and a type used as a set, such as <c>N in set</c>;</item>
/// <item>a shape SPADE can't check, such as <c>tensor 0 int</c> (see <see cref="ShapeDescriptor.Read"/>).</item>
/// </list>
/// </remarks>
internal static class DefinitionValidator
{
    /// <summary>Reads a definition string into its parse tree, and rejects what parsing couldn't check.</summary>
    public static collParser.StartContext Read(string definition)
    {
        collParser.StartContext tree = ThrowingErrorListener.Parse(definition);
        collParser.SetContext top = tree.set();
        if (top.format() == null)
            throw new FormatException($"Definition string \"{definition}\" is a list of values, not a format followed by |");
        CheckSet(definition, top, new HashSet<string>());
        return tree;
    }

    // enclosing: the names declared by the formats of the sets this one sits inside.
    private static void CheckSet(string definition, collParser.SetContext set, HashSet<string> enclosing)
    {
        collParser.FormatContext? format = set.format();
        if (format == null)
            throw Unchecked(definition, $"{SourceText(set)} is a literal set; name the set in the format instead");

        HashSet<string> own = new();
        Names(format, own);
        HashSet<string> visible = new(enclosing);
        visible.UnionWith(own);

        foreach (collParser.ConstraintContext constraint in set.constraint())
        {
            string text = SourceText(constraint);
            if (constraint.TERM() == null)
            {
                string op = constraint.NOT() != null ? "not" : constraint.BIN_LOG_OP().GetText();
                throw Unchecked(definition, $"\"{text}\" combines constraints with {op}; write simple constraints separated by commas, which must all hold");
            }

            string subject = constraint.TERM().GetText();
            if (!own.Contains(subject))
                throw Unchecked(definition, $"\"{text}\" constrains {subject}, which the format {SourceText(format)} doesn't declare");

            collParser.ObjectContext obj = constraint.@object();
            if (obj.BUILT_IN() != null)
            {
                string type = obj.BUILT_IN().GetText();
                if (!ConstraintDescriptor.TypeNames.Contains(type))
                    throw Unchecked(definition, $"\"{text}\": {type} is not a type SPADE checks; it checks {string.Join(", ", ConstraintDescriptor.TypeNames)}");
                if (constraint.DEFINITION().GetText() != "is")
                    throw Unchecked(definition, $"\"{text}\": {type} is a type, so write \"{subject} is {type}\"");
                continue;
            }
            CheckObject(definition, obj, visible, text);
        }
    }

    private static void CheckObject(string definition, collParser.ObjectContext obj, HashSet<string> visible, string text)
    {
        if (obj.BIN_OP() != null)
        {
            foreach (collParser.ObjectContext operand in obj.@object())
                CheckObject(definition, operand, visible, text);
        }
        else if (obj.set() != null)
        {
            CheckSet(definition, obj.set(), visible);
        }
        else if (obj.list() != null)
        {
            throw Unchecked(definition, $"\"{text}\" uses the literal list {SourceText(obj.list())}; name it in the format instead");
        }
        else if (obj.TERM() != null)
        {
            string name = obj.TERM().GetText();
            if (!visible.Contains(name))
                throw Unchecked(definition, $"\"{text}\" refers to {name}, which isn't a name in the format");
        }
        else if (obj.BUILT_IN() != null)
        {
            throw Unchecked(definition, $"\"{text}\": {obj.BUILT_IN().GetText()} is a type, not a set to combine");
        }
        else if (obj.shaped() != null)
        {
            // "list int size m" and the like: read now, so a shape SPADE can't check, such as
            // "tensor 0 int", is rejected with the definition rather than on the first parse.
            ShapeDescriptor.Read(obj.shaped(), definition);
        }
        // int (BUILT_IN_SET) is a set every value can be tested against.
    }

    private static void Names(collParser.FormatContext format, HashSet<string> names)
    {
        if (format.TERM() != null)
        {
            names.Add(format.TERM().GetText());
            return;
        }
        foreach (collParser.FormatContext child in format.format())
            Names(child, names);
    }

    private static FormatException Unchecked(string definition, string reason)
    {
        return new FormatException($"Definition string \"{definition}\" can't be checked: {reason}");
    }

    // A rule's text as written in the definition string, spacing included.
    private static string SourceText(ParserRuleContext context)
    {
        return context.Start.InputStream.GetText(Interval.Of(context.Start.StartIndex, context.Stop.StopIndex));
    }
}
