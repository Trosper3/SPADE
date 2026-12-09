using SPADE;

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

    // Values in error messages are shortened, so a huge instance doesn't make a huge message.
    public static string Describe(UtilCollection collection)
    {
        const int maxLength = 60;
        string s = collection.ToString();
        return s.Length <= maxLength ? s : s.Substring(0, maxLength) + "...";
    }

    // The types "X is ..." can check, besides int (its own token). The grammar also accepts other
    // words here, such as graph; a definition using one is rejected when it is read (see
    // DefinitionValidator), since nothing would check it.
    internal static readonly string[] TypeNames = { "set", "multiset", "list" };

    // "N is multiset" changes how N is read, so it runs before the other constraints (#1).
    public bool DeclaresMultiset => definition == "is" && built_in == "multiset";

    private SpadeParseException Failure(string reason)
    {
        return new SpadeParseException($"Constraint {text} failed: {reason}");
    }


    // "K in N" and "K is N" (or any set expression): K must be one of the set's members.
    private void CheckMember(Dictionary<string, UtilCollection> map)
    {
        if (!set!.isMember(map[term]))
        {
            throw Failure($"{Describe(map[term])} is not a member");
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
                                throw Failure($"{Describe(map[term])} is not a set");
                            }
                            break;
                        case "list":
                            if (map[term].IsUnordered())
                            {
                                throw Failure($"{Describe(map[term])} is not a list");
                            }
                            break;
                        case "multiset":
                            if (map[term].IsValue() || map[term].IsOrdered())
                            {
                                throw Failure($"{Describe(map[term])} is not a multiset");
                            }
                            map[term] = map[term].AsMultiset();
                            break;
                        case "int":
                            if (!map[term].IsValue() || !int.TryParse(map[term].ToString(), out _))
                            {
                                throw Failure($"{Describe(map[term])} is not an integer");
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
                        throw Failure($"{Describe(map[term])} is not a set");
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
                                throw Failure($"{Describe(item)} occurs {part.CountOf(item)} times, more than the {whole.CountOf(item)} in {Describe(whole)}");
                            }
                        }
                        break;
                    }
                    foreach (UtilCollection item in map[term])
                    {
                        if (!set.isMember(item))
                        {
                            throw Failure($"{Describe(item)} is not a member");
                        }
                    }
                }
                break;
        }
    }
}