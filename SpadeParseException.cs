namespace SPADE;

/// <summary>
/// Thrown when an instance string can't be read or doesn't fit its definition string.
/// Every bad-input case throws this type, so callers can tell bad input apart from a bug.
/// </summary>
public class SpadeParseException : FormatException
{
    /// <summary>
    /// The most characters of instance text an error repeats, in its message, <see cref="Element"/> or
    /// <see cref="MissingValue"/>. Longer text is cut to this many characters followed by "...", so an error
    /// about a huge part stays small enough to log or send back.
    /// </summary>
    public const int MaxTextLength = 60;

    // Cuts instance text the same way messages do.
    internal static string? Shorten(string? text)
    {
        return text == null || text.Length <= MaxTextLength ? text : text.Substring(0, MaxTextLength) + "...";
    }

    private readonly string? element;
    private readonly string? missingValue;

    /// <summary>
    /// Character position in the instance string, counting from 1, when the error has one.
    /// For an error from <see cref="Formula.Parse(string)"/> or <see cref="Formula.ParseCnf(string)"/>, the position in the formula's text.
    /// </summary>
    public int? Position { get; }

    /// <summary>What the parser expected at <see cref="Position"/>, when the error has one.</summary>
    public string? Expected { get; }

    /// <summary>
    /// What the parser found instead, when the error has one. Cut to <see cref="MaxTextLength"/> characters
    /// and "..." when longer, such as a very long variable name in a formula.
    /// </summary>
    public string? Found { get; }

    /// <summary>
    /// The name of the part the error belongs to, from the outermost format of the definition string,
    /// e.g. "E" for a failed <c>E subset N unorderedcross N</c>. Set for failed constraints and type checks,
    /// including those inside a nested set, which belong to the part that set constrains.
    /// Null for syntax errors and for an instance whose shape doesn't match the format.
    /// </summary>
    public string? Part { get; internal init; }

    /// <summary>
    /// The member or value of <see cref="Part"/> that failed, e.g. "{1,9}" for an edge that isn't a member,
    /// or the whole value for a failed type check. Cut to <see cref="MaxTextLength"/> characters and "...",
    /// like the message, when longer.
    /// </summary>
    public string? Element { get => element; internal init => element = Shorten(value); }

    /// <summary>
    /// When <see cref="Element"/> failed because a piece of it is missing from another part, that piece,
    /// e.g. "9" for the edge {1,9} when N is {1,2}. Null when the set isn't built from parts, such as <c>int</c>.
    /// Cut to <see cref="MaxTextLength"/> characters and "...", like the message, when longer.
    /// </summary>
    public string? MissingValue { get => missingValue; internal init => missingValue = Shorten(value); }

    /// <summary>The part <see cref="MissingValue"/> is missing from, e.g. "N". Null when <see cref="MissingValue"/> is.</summary>
    public string? ExpectedIn { get; internal init; }

    /// <summary>A syntax error at a position, e.g. "expected , or } at position 14, found x".</summary>
    public SpadeParseException(int position, string expected, string found)
        : base($"expected {expected} at position {position}, found {found}")
    {
        Position = position;
        Expected = expected;
        Found = found;
    }

    /// <summary>An error with no single position, such as a failed constraint.</summary>
    public SpadeParseException(string message)
        : base(message)
    {
    }

    // An error at a position with its own wording, such as a formula error (#44), whose position
    // counts in the formula's text.
    internal SpadeParseException(string message, int position, string? expected = null, string? found = null)
        : base(message)
    {
        Position = position;
        Expected = expected;
        Found = Shorten(found);
    }

    // An error caused by another, such as a failed "is formula" check caused by the formula's syntax error.
    internal SpadeParseException(string message, Exception? inner)
        : base(message, inner)
    {
    }

    // A copy with the same message and position, for an outer constraint to claim an inner error
    // as its own (#19). The original stays as the inner exception.
    private SpadeParseException(SpadeParseException inner)
        : base(inner.Message, inner)
    {
        Position = inner.Position;
        Expected = inner.Expected;
        Found = inner.Found;
        Part = inner.Part;
        Element = inner.Element;
        MissingValue = inner.MissingValue;
        ExpectedIn = inner.ExpectedIn;
    }

    /// <summary>The same error, message unchanged, belonging to another part and element.</summary>
    internal SpadeParseException BelongingTo(string part, string element, string? missingValue, string? expectedIn)
    {
        return new SpadeParseException(this)
        {
            Part = part,
            Element = element,
            MissingValue = missingValue,
            ExpectedIn = expectedIn,
        };
    }
}
