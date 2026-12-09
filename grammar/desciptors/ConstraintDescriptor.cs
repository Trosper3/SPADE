using SPADE;
using SPADE.Grammar.Enums;

namespace SPADE.Grammar.descriptor;

class ConstraintDescriptor
{
    String term;
    String definition;
    SetDescriptor? set;
    String? built_in;
    // The constraint as written in the definition string, e.g. "E subset N unorderedcross N".
    String text;

    public ConstraintDescriptor(String _term, String _definition, SetDescriptor _set, String _text)
    {
        term = _term;
        definition = _definition;
        set = _set;
        text = _text;
    }

    public ConstraintDescriptor(String _term, String _definition, String _built_in, String _text)
    {
        term = _term;
        definition = _definition;
        built_in = _built_in;
        text = _text;
    }

    // Values in error messages and error properties are shortened, so a huge instance doesn't make
    // a huge message or property.
    public static string Describe(UtilCollection collection)
    {
        return collection.ToShortString(SpadeParseException.MaxTextLength);
    }

    // The types "X is ..." can check (int and number are their own token; formula and cnf are plain
    // words). The grammar also accepts other words here, such as graph; a definition using one is
    // rejected when it is read (see DefinitionValidator), since nothing would check it.
    internal static readonly string[] TypeNames = { "set", "multiset", "list", "int", "number", "string", "formula", "cnf" };

    // "N is multiset" changes how N is read, so it runs before the other constraints (#1).
    public bool DeclaresMultiset => definition == "is" && built_in == "multiset";

    // The failure belongs to this constraint's name, so a caller can find the part without reading
    // the message (#19). The element is shortened like the message, since a server may echo it.
    private SpadeParseException Failure(string reason, UtilCollection element, (string Value, string Part)? missing = null, Exception? cause = null)
    {
        string message = $"Constraint {text} failed: {reason}";
        return new SpadeParseException(message, cause)
        {
            Part = term,
            Element = Describe(element),
            MissingValue = missing?.Value,
            ExpectedIn = missing?.Part,
        };
    }


    // "K in N" and "K is N" (or any set expression): K must be one of the set's members.
    private void CheckMember(Dictionary<string, UtilCollection> map)
    {
        UtilCollection item = map[term];
        if (!IsMember(item))
        {
            throw Failure($"{Describe(item)} is not a member", item, set!.FindMissing(item));
        }
    }

    private bool IsMember(UtilCollection item)
    {
        try
        {
            return set!.isMember(item);
        }
        catch (SpadeParseException e)
        {
            // A constraint inside a nested set failed, such as w is int in
            // {(e,w) | ...}. The message stays, but the error belongs to this part
            // and item. A missing piece is dropped if its part is a nested name.
            bool nested = e.ExpectedIn == null || set!.declaredNames.Contains(e.ExpectedIn);
            throw e.BelongingTo(term, Describe(item), nested ? null : e.MissingValue, nested ? null : e.ExpectedIn);
        }
    }

    public void check(Dictionary<string, UtilCollection> map)
    {
        switch (definition)
        {
            case "is":
                if (built_in != null)
                    switch (built_in)
                    {
                        case "set":
                            if (map[term].IsValue() || map[term].IsOrdered() || map[term].IsMultiset())
                            {
                                throw Failure($"{Describe(map[term])} is not a set", map[term]);
                            }
                            break;
                        case "list":
                            if (map[term].IsUnordered())
                            {
                                throw Failure($"{Describe(map[term])} is not a list", map[term]);
                            }
                            break;
                        case "multiset":
                            if (map[term].IsValue() || map[term].IsOrdered())
                            {
                                throw Failure($"{Describe(map[term])} is not a multiset", map[term]);
                            }
                            map[term] = map[term].AsMultiset();
                            break;
                        case "int":
                            if (!map[term].IsValue() || !IntValue.TryParse(map[term].ToString(), out _))
                            {
                                throw Failure($"{Describe(map[term])} is not an integer", map[term]);
                            }
                            break;
                        case "number":
                            if (!map[term].IsValue() || !NumberValue.IsNumber(map[term].ToString()))
                            {
                                throw Failure($"{Describe(map[term])} is not a number", map[term]);
                            }
                            break;
                        case "formula":
                        case "cnf":
                            // A formula is a single value; one with ( ) or , in it is quoted in the instance (#44).
                            string kind = built_in == "cnf" ? "a CNF formula" : "a formula";
                            if (!map[term].IsValue())
                            {
                                throw Failure($"{Describe(map[term])} is not {kind}; a formula with ( ) or , in it is written in double quotes, like \"(x1 | x2) & x3\"", map[term]);
                            }
                            try
                            {
                                if (built_in == "cnf") Formula.ParseCnf(map[term].ToString());
                                else Formula.Parse(map[term].ToString());
                            }
                            catch (SpadeParseException e)
                            {
                                throw Failure($"{Describe(map[term])} is not {kind}: {e.Message}", map[term], cause: e);
                            }
                            break;
                        case "string":
                            // Any single value is a string, a number-looking one like 5 included.
                            if (!map[term].IsValue())
                            {
                                throw Failure($"{Describe(map[term])} is not a string", map[term]);
                            }
                            break;
                        default:
                            // DefinitionValidator rejects every other type when the definition is read.
                            throw new InvalidOperationException($"Constraint {text} names a type SPADE doesn't check");
                    }
                else
                    CheckMember(map);
                break;

            case "in":
                CheckMember(map);
                break;

            case "subset":
                if (set != null)
                {
                    if (map[term].IsValue())
                    {
                        throw Failure($"{Describe(map[term])} is not a set", map[term]);
                    }
                    // Between two multisets, subset counts: {7,7} is not in {7} (#1).
                    UtilCollection? whole = set.collection?.Invoke();
                    if (map[term].IsMultiset() && whole != null && whole.IsMultiset())
                    {
                        UtilCollection part = map[term];
                        foreach (UtilCollection item in part)
                        {
                            if (part.CountOf(item) > whole.CountOf(item))
                            {
                                throw Failure($"{Describe(item)} occurs {part.CountOf(item)} times, more than the {whole.CountOf(item)} in {Describe(whole)}", item);
                            }
                        }
                        break;
                    }
                    foreach (UtilCollection item in map[term])
                    {
                        if (!IsMember(item))
                        {
                            throw Failure($"{Describe(item)} is not a member", item, set.FindMissing(item));
                        }
                    }
                }
                break;
        }
    }
}