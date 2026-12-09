using System.ComponentModel.Design;
using System.Reflection;
using System.Threading.Tasks.Dataflow;
using Antlr4.Runtime;
using Antlr4.Runtime.Misc;
using Antlr4.Runtime.Tree;

using SPADE.Grammar.descriptor;
using SPADE.Grammar.Enums;

namespace SPADE.Grammar;

class codeGen : IcollListener
{
    public Dictionary<string, UtilCollection> map;

    // Each top-level part declared "is list int", "is matrix ..." or "is tensor ...", read as a tensor (#30).
    public Dictionary<string, Tensor> tensors;

    // Where the definition being read puts its tensors: tensors for the top-level definition, and a dictionary of its
    // own for each nested one, so a nested part never replaces a top-level part of the same name.
    private Dictionary<string, Tensor> scopeTensors;
    private readonly Stack<Dictionary<string, Tensor>> outerScopeTensors = new();

    // The definition string, for naming it in errors.
    private readonly string definition;

    public Stack<FormatDescriptor> formatStack;
    public SetDescriptor? setDescriptor;

    public Stack<SetDescriptor> setDescriptorStack;

    public Stack<ConstraintDescriptor> constraintDescriptorStack;
    public Stack<Stack<ConstraintDescriptor>> constraintDescriptorStackStack;

    public codeGen(string definition = "") : base()
    {
        this.definition = definition;
        map = new();
        tensors = new();
        scopeTensors = tensors;
        formatStack = new();
        setDescriptorStack = new();
        constraintDescriptorStack = new();
        constraintDescriptorStackStack = new();
    }

    public void Parse(UtilCollection utilCollection)
    {
        setDescriptor!.isMember(utilCollection);
    }

    // A rule's text as written in the definition string, spacing included, for error messages.
    private static string SourceText(ParserRuleContext context)
    {
        return context.Start.InputStream.GetText(Interval.Of(context.Start.StartIndex, context.Stop.StopIndex));
    }

    /// <summary>
    /// Enter a parse tree produced by <see cref="collParser.start"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void EnterStart([NotNull] collParser.StartContext context)
    {

    }
    /// <summary>
    /// Exit a parse tree produced by <see cref="collParser.start"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void ExitStart([NotNull] collParser.StartContext context)
    {
        setDescriptor = setDescriptorStack.Pop();

        if (setDescriptorStack.Count() != 0)
            throw new Exception("set Descriptor stack not empty");

    }
    /// <summary>
    /// Enter a parse tree produced by <see cref="collParser.format"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void EnterFormat([NotNull] collParser.FormatContext context)
    {
        /*
        if (context.format().Length != 0)
        {
            UtilCollection curr = formatStack.Pop();
            for (int i = context.format().Length - 1; i >= 0; i--) 
            //has to iterate backwards, since the leftmost one should be popped first
            {
                formatStack.Push(curr[i]);
            }
        }
        if (context.TERM() != null)
        {
            map.Add(context.TERM().ToString()!, formatStack.Pop());
        }
    */
    }
    /// <summary>
    /// Exit a parse tree produced by <see cref="collParser.format"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void ExitFormat([NotNull] collParser.FormatContext context)
    {
        if (context.format().Length != 0)
        {
            List<FormatDescriptor> lst = new();
            for (int i = 0; i < context.format().Length; i++)
            {
                lst.Add(formatStack.Pop());
            }
            lst.Reverse(); // have to reverse the list, since the leftmost should be the one that was popped first
            formatStack.Push(new FormatDescriptor(lst, SourceText(context)));
        }
        if (context.TERM() != null)
        {
            formatStack.Push(new FormatDescriptor(context.TERM().ToString()!));
        }

        /*
        if (context.Parent is not collParser.FormatContext)
        {
            map = new();
            FormatDescriptor form = formatStack.Pop();
            if (formatStack.Count() != 0) throw new Exception("formatStack not empty after eval");
            form.parseFunc(map, collection);
        }
        */
    }
    /// <summary>
    /// Enter a parse tree produced by <see cref="collParser.constraint"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void EnterConstraint([NotNull] collParser.ConstraintContext context)
    {
    }
    /// <summary>
    /// Exit a parse tree produced by <see cref="collParser.constraint"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void ExitConstraint([NotNull] collParser.ConstraintContext context)
    {
        if (context.@object().shaped() != null)
        {
            ShapeDescriptor shape = ShapeDescriptor.Read(context.@object().shaped(), definition);
            constraintDescriptorStack.Push(new ConstraintDescriptor(context.TERM().ToString()!, shape, scopeTensors, SourceText(context)));
        }
        else if (context.@object().BUILT_IN() != null)
        {
            constraintDescriptorStack.Push(new ConstraintDescriptor(context.TERM().ToString()!, context.DEFINITION().ToString()!, context.@object().BUILT_IN().ToString()!, SourceText(context)));
        }
        else if (context.@object().BUILT_IN_SET() != null && context.DEFINITION().ToString() == "is")
        {
            // "N is int" and "N is number" are type checks, like "N is set". The set descriptor
            // pushed for them is only needed by other definitions, such as "S subset int".
            setDescriptorStack.Pop();
            constraintDescriptorStack.Push(new ConstraintDescriptor(context.TERM().ToString()!, context.DEFINITION().ToString()!, context.@object().BUILT_IN_SET().ToString()!, SourceText(context)));
        }
        else
        {
            constraintDescriptorStack.Push(new ConstraintDescriptor(context.TERM().ToString()!, context.DEFINITION().ToString()!, setDescriptorStack.Pop(), SourceText(context)));
        }
    }
    /// <summary>
    /// Enter a parse tree produced by <see cref="collParser.object"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void EnterObject([NotNull] collParser.ObjectContext context)
    {
    }
    /// <summary>
    /// Exit a parse tree produced by <see cref="collParser.object"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void ExitObject([NotNull] collParser.ObjectContext context)
    {
        if (context.BUILT_IN() != null)
        {
            //setDescriptorStack.Push(new SetDescriptor(map, context.BUILT_IN().ToString()!));
        }

        if (context.BUILT_IN_SET() != null)
        {
            BuiltInSet builtInSet = context.BUILT_IN_SET().GetText() == "number" ? BuiltInSet.numbers : BuiltInSet.integers;
            setDescriptorStack.Push(new SetDescriptor(map, builtInSet));
        }

        if (context.TERM() != null)
        {
            setDescriptorStack.Push(new SetDescriptor(map, context.TERM().ToString()!));
        }

        if (context.BIN_OP() != null)
        {
            SetDescriptor right = setDescriptorStack.Pop();
            SetDescriptor left = setDescriptorStack.Pop();
            switch (context.BIN_OP().ToString())
            {
                case "union":
                    setDescriptorStack.Push(left.Union(right));
                    break;
                case "intersection":
                    setDescriptorStack.Push(left.Intersect(right));
                    break;
                case "cross":
                    setDescriptorStack.Push(left.Cross(right));
                    break;
                case "unorderedcross":
                    setDescriptorStack.Push(left.UnorderedCross(right));
                    break;
            }

        }
    }
    /// <summary>
    /// Enter a parse tree produced by <see cref="collParser.set"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void EnterSet([NotNull] collParser.SetContext context)
    {
        // The top-level definition is the first set entered; every later one is nested inside it.
        bool topLevel = constraintDescriptorStackStack.Count == 0;
        constraintDescriptorStackStack.Push(constraintDescriptorStack);
        constraintDescriptorStack = new();
        outerScopeTensors.Push(scopeTensors);
        scopeTensors = topLevel ? tensors : new();
    }
    /// <summary>
    /// Exit a parse tree produced by <see cref="collParser.set"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void ExitSet([NotNull] collParser.SetContext context)
    {
        // The top-level definition's own constraint stack sits alone on the stack of stacks; a nested one's sits above it.
        bool nested = constraintDescriptorStackStack.Count > 1;
        setDescriptorStack.Push(
            // A stack lists its newest item first; reversed, the constraints run in the order they
            // are written, so the first one written that fails is the one reported.
            new SetDescriptor(map, formatStack.Pop(), constraintDescriptorStack.Reverse().ToList(), nested)
        );

        constraintDescriptorStack = constraintDescriptorStackStack.Pop();
        scopeTensors = outerScopeTensors.Pop();
    }
    /// <summary>
    /// Enter a parse tree produced by <see cref="collParser.list"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void EnterList([NotNull] collParser.ListContext context)
    {
    }
    /// <summary>
    /// Exit a parse tree produced by <see cref="collParser.list"/>.
    /// </summary>
    /// <param name="context">The parse tree.</param>
    public void ExitList([NotNull] collParser.ListContext context)
    {
    }

    public void EnterShaped([NotNull] collParser.ShapedContext context)
    {
    }

    // A shaped type pushes nothing; its constraint reads it (#30).
    public void ExitShaped([NotNull] collParser.ShapedContext context)
    {
    }

    public void EnterScalar([NotNull] collParser.ScalarContext context)
    {
    }

    public void ExitScalar([NotNull] collParser.ScalarContext context)
    {
    }

    public void EnterSizes([NotNull] collParser.SizesContext context)
    {
    }

    public void ExitSizes([NotNull] collParser.SizesContext context)
    {
    }

    public void VisitTerminal(ITerminalNode node)
    {
    }

    public void VisitErrorNode(IErrorNode node)
    {
    }

    public void EnterEveryRule(ParserRuleContext ctx)
    {
    }

    public void ExitEveryRule(ParserRuleContext ctx)
    {
    }
}