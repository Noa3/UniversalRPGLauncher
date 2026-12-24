using System;
using System.Collections.Generic;

namespace UniversalRPG.Rgss;

/// <summary>What a Ruby value is, without being one.</summary>
/// <remarks>
/// <para>
/// The seven kinds below are the ones the language itself defines, and a value
/// is a fact about the data rather than a thing with behaviour. Nothing here
/// knows how to add, compare, call or convert anything; that belongs to whatever
/// would eventually use these values, and until there is one, keeping the
/// behaviour out of the data keeps the data honest.
/// </para>
/// <para>
/// A game object's own class is deliberately not in this list. A script may
/// define a class and every value of it is a <see cref="Object"/>, with the
/// class kept alongside as text. Putting the class in here would mean the data
/// layer had to know what classes exist, and it does not.
/// </para>
/// </remarks>
public enum RubyValueKind
{
    /// <summary>The absence of a value, which is a value in its own right.</summary>
    Nil,

    /// <summary>A whole number.</summary>
    /// <remarks>
    /// Ruby integers have no width, so a value this reader can hold says so
    /// rather than silently wrapping. A game may well use a number this reader
    /// refuses, and finding that out at read time is better than finding out
    /// later as an arithmetic answer that looks plausible.
    /// </remarks>
    Integer,

    /// <summary>A number with a fraction.</summary>
    Float,

    /// <summary>One of the two values the language answers with by itself.</summary>
    /// <remarks>
    /// True and false are not numbers in Ruby even though a whole number can
    /// stand in for either, so they are a kind of their own here. A reader that
    /// folded them into the whole numbers would lose the difference between the
    /// name and the number, and a game uses that difference.
    /// </remarks>
    Boolean,

    /// <summary>A sequence of characters, which is bytes and not characters.</summary>
    /// <remarks>
    /// A game's strings come from whatever encoding its author used, usually
    /// CP932 on a Japanese install. The bytes are kept as they are, and
    /// decoding is a separate decision this reader does not make.
    /// </remarks>
    String,

    /// <summary>A name, which is a thing you refer to rather than a thing you hold.</summary>
    Symbol,

    /// <summary>A range, for <c>0...n</c> and <c>a..b</c>.</summary>
    /// <remarks>
    /// <strong>And it is its own kind and not an array.</strong> A game writes
    /// <c>for i in 0...n</c> and <c>(1..3).include?(x)</c>, and a reader that
    /// turned a range into an array would answer a list where the game asked a
    /// question -- **and <c>1..3</c> is not <c>[1, 2, 3]</c>**: it has a beginning,
    /// an end and whether the end is included.
    /// </remarks>
    Range,

    /// <summary>A pattern, which is data and is never matched by this reader.</summary>
    /// <remarks>
    /// A regular expression is kept as its source and its options. Nothing here
    /// compiles it or runs it, because running a pattern from a game is running
    /// something the game brought with it.
    /// </remarks>
    Regexp,

    /// <summary>
    /// A piece of a script that can be called, and that this runtime holds as
    /// a value.
    /// </summary>
    /// <remarks>
    /// <strong>A kind of its own and not a number or a name.</strong> A lambda
    /// answers its arity, takes arguments and answers a value, and <strong>a
    /// reader that filed it under a number could not tell it from
    /// zero</strong> -- and a game that stores a lambda in a variable and
    /// calls it later is the most ordinary thing a script does.
    /// </remarks>
    Proc,

    /// <summary>A whole value with an identity, which anything can be asked about.</summary>
    /// <remarks>
    /// This covers numbers, strings, symbols, patterns and a game's own
    /// objects alike, because from the outside they answer the same questions.
    /// What one of them actually is lives beside it, not inside it.
    /// </remarks>
    Object,
}

/// <summary>
/// A value a Ruby script could have, held as data.
/// </summary>
/// <remarks>
/// A value here knows what it is and what is in it. It does not know what any of
/// that means: comparing two of them, adding them, or reading a field is a
/// decision the language makes, and this layer has no opinion about any of them.
/// The split is not ceremony. Once values start answering questions, the answer
/// depends on a world this data layer cannot see, and the two get tangled in a
/// way that neither can be tested on its own.
/// </remarks>
public sealed class RubyValue : IEquatable<RubyValue>
{
    private RubyValue(RubyValueKind pKind)
    {
        Kind = pKind;
    }

    /// <summary>What this value is.</summary>
    public RubyValueKind Kind { get; }

    /// <summary>The number, for a <see cref="RubyValueKind.Integer"/>.</summary>
    public long Integer { get; private init; }

    /// <summary>The number, for a <see cref="RubyValueKind.Float"/>.</summary>
    public double Real { get; private init; }

    /// <summary>The bytes, for a <see cref="RubyValueKind.String"/>.</summary>
    public byte[] Bytes { get; private init; } = [];

    /// <summary>
    /// The block, for the kind that holds one.
    /// </summary>
    /// <remarks>
    /// <strong>It is the node and not a compiled thing.</strong> The
    /// interpreter has no compiled blocks and no objects, <strong>and a node
    /// is what it can actually run</strong> -- so a lambda here is the same
    /// tree the program was written as, and calling it walks that tree.
    /// </remarks>
    public RubyNode? Block { get; private init; }

    /// <summary>The name, for a <see cref="RubyValueKind.Symbol"/>.</summary>
    public string? Name { get; private init; }

    /// <summary>The pattern text, for a <see cref="RubyValueKind.Regexp"/>.</summary>
    public string? Source { get; private init; }

    /// <summary>The pattern flags, for a <see cref="RubyValueKind.Regexp"/>.</summary>
    public int Options { get; private init; }

    /// <summary>Which of the two it is, for a <see cref="RubyValueKind.Boolean"/>.</summary>
    public bool Boolean { get; private init; }

    /// <summary>What is inside, for a list and for a hash.</summary>
    /// <remarks>
    /// <para>
    /// <strong>And the type is <c>List</c>, and not
    /// <c>IReadOnlyList</c>.</strong> A hash on this runtime is a flat
    /// list of key/value pairs, **and <c>h[:a] = 1</c> has to write into
    /// it** — **and measured: with the read-only type the write did not
    /// compile, and a reader that could not write a hash could not run
    /// a menu, an options screen or a save slot.**
    /// </para>
    /// <para>
    /// <strong>And the read-only type is not a guarantee here.</strong> It
    /// only says what the property hands out; **the value behind it has
    /// always been a <c>List</c>**, **and the other places in this reader
    /// already wrote through it** — **and a type that says "read" while
    /// every caller writes is a type that lies.**
    /// </para>
    /// </remarks>
    public List<RubyValue> Items { get; private init; } = [];

    /// <summary>What is inside, for a whole value.</summary>
    /// <remarks>
    /// An object's members are held as written, keyed by name. A key that is
    /// not a name yet is still accepted, because a game may index an object with
    /// a symbol this reader has no name for.
    /// </remarks>
    public IReadOnlyDictionary<RubyValue, RubyValue> Members { get; private init; }
        = new Dictionary<RubyValue, RubyValue>();

    /// <summary>
    /// The class a game's own value was declared with, as written, or null.
    /// </summary>
    /// <remarks>
    /// This is the name from the script and never a loaded type. A value that
    /// says `Sprite` says so because the file said so, and this layer has not
    /// looked up whether such a thing exists anywhere.
    /// </remarks>
    public string? ClassName { get; private init; }

    /// <summary>
    /// The fields a script wrote on this object, by name.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And not the members a host owns.</strong> A host that hands
    /// over a game object has its own data in <c>Members</c>,
    /// <strong>and a script that wrote a field of the same name must not
    /// change it</strong> — so the two tables are apart and neither one
    /// hides the other.
    /// </para>
    /// <para>
    /// <strong>One per object, and not one for the program.</strong> Two
    /// actors of the same class hold different levels,
    /// <strong>and one shared table would have given every actor the last
    /// one's level</strong> — a game where every character walks with the
    /// same number, and where nothing in the script says why.
    /// </para>
    /// <para>
    /// <strong>And a dictionary, so a field is found by name.</strong> A
    /// list would make finding one a search,
    /// <strong>and a game that reads a field in a loop would pay for the
    /// search every time.</strong>
    /// </para>
    /// </remarks>
    public Dictionary<string, RubyValue> Felder { get; set; } =
        new(StringComparer.Ordinal);

    /// <summary>
    /// Whether this value came out of a data file.
    /// </summary>
    /// <remarks>
    /// <strong>And this is what tells the engine's data objects from the scripts' own.</strong> A
    /// data object answers a field it never defined a method for -- `$data_system.start_x` is
    /// `@start_x`, and no script ever writes `attr_reader :start_x`, because in XP that class is
    /// the engine's and not the scripts'. **And a script object does not:** a name that is not a
    /// method is a `NoMethodError` in Ruby, and a runtime that answered a field there would turn a
    /// typo in the game's own code into a value that looks like game state.
    ///
    /// **And the class name does not decide it.** Measured on a real XP game: the scripts do define
    /// `RPG::System`, so "the scripts do not know this class" was false and the fallback did not
    /// apply -- and `$data_system.start_x` was still nil. What decides it is where the object came
    /// from, and this flag is set by the data host when it loads one.
    /// </remarks>
    public bool AusDaten { get; set; }

    /// <summary>
    /// Marks this value, and everything inside it, as loaded from a data file.
    /// </summary>
    /// <remarks>
    /// <strong>And it goes all the way down on purpose.</strong> `$data_actors[0].name` is a field
    /// of an object inside an array inside a global, and a reader that marked only the root would
    /// answer the root's fields and not the ones a game reads on every frame.
    /// </remarks>
    public void MarkiereAlsDaten()
    {
        AusDaten = true;
        foreach (var feld in Felder.Values)
        {
            feld.MarkiereAlsDaten();
        }

        foreach (var feld in Members.Values)
        {
            feld.MarkiereAlsDaten();
        }

        foreach (var feld in Items)
        {
            feld.MarkiereAlsDaten();
        }
    }

    /// <summary>
    /// Whether this value is a list rather than a whole value.
    /// </summary>
    /// <remarks>
    /// Ruby tells the two apart by asking the value, not by the shape of its
    /// contents, so the difference is kept rather than guessed from whether
    /// anything happens to be inside.
    /// </remarks>
    public bool IsList { get; private init; }

    /// <summary>
    /// Whether this value is a hash rather than a list.
    /// </summary>
    /// <remarks>
    /// <strong>A second flag and not a guess from the contents.</strong> A
    /// hash and a list are both <c>Object</c> here, <strong>and a reader that
    /// told them apart by looking for an odd number of items would be wrong
    /// on a hash with an odd number of pairs</strong> — and a game's
    /// options hash has an odd number of pairs about as often as a list has an
    /// odd number of values.
    /// </remarks>
    public bool IsHash { get; private init; }

    /// <summary>
    /// A hash as a value, from its pairs.
    /// </summary>
    /// <param name="pItems">The pairs, key then value.</param>
    /// <returns>The value.</returns>
    /// <remarks>
    /// <strong>The pairs are flat and in order.</strong> There is no hash
    /// type in this runtime and no objects to put a key on,
    /// <strong>so a key/value list is the honest shape</strong> — and a game
    /// that reads <c>opts[:k]</c> gets it by looking for the key, which is
    /// what a lookup on this shape has to do.
    /// </remarks>
    public static RubyValue OfHash(IReadOnlyList<RubyValue> pItems) =>
        new(RubyValueKind.Object)
        {
            Items = new List<RubyValue>(pItems),
            IsHash = true,
        };

    /// <summary>Whether this value is the absence of one.</summary>
    public bool IsNil => Kind == RubyValueKind.Nil;

    public static RubyValue Nil { get; } = new(RubyValueKind.Nil);

    public static RubyValue OfBoolean(bool pValue) =>
        new(RubyValueKind.Boolean) { Boolean = pValue };

    /// <summary>A range as a value, with its items already walked.</summary>
    /// <remarks>
    /// <para>
    /// <strong>And the items are materialised, and that is a limit and it is
    /// written down.</strong> <c>for i in 0...20</c> is what a window's loop is
    /// written with, and walking twenty numbers is nothing; **a range of a
    /// million would be a million values in memory**, so anything larger than
    /// <see cref="Grenze"/> keeps its bounds and reports them rather than
    /// pretending.
    /// </para>
    /// <para>
    /// <strong>And <c>IsList</c> is set on purpose</strong>, so that every list
    /// method this reader already has -- <c>each</c>, <c>to_a</c>, <c>size</c>,
    /// <c>first</c>, <c>last</c>, <c>include?</c> -- works on a range without a
    /// second implementation of each of them.
    /// </para>
    /// </remarks>
    public static RubyValue OfRange(
        RubyValue pAnfang, RubyValue pEnde, bool pAusschliesslich)
    {
        var liste = new List<RubyValue>();
        if (pAnfang.Kind == RubyValueKind.Integer
            && pEnde.Kind == RubyValueKind.Integer)
        {
            var von = pAnfang.Integer;
            var bis = pEnde.Integer - (pAusschliesslich ? 1 : 0);
            for (var i = von; i <= bis && liste.Count < Grenze; i++)
            {
                liste.Add(OfInteger(i));
            }
        }

        return new(RubyValueKind.Range)
        {
            RangeBegin = pAnfang,
            RangeEnd = pEnde,
            RangeExclusive = pAusschliesslich,
            Items = liste,
            IsList = true,
        };
    }

    /// <summary>How many items a range walks before it stops.</summary>
    public const int Grenze = 100000;

    /// <summary>The range's beginning.</summary>
    public RubyValue? RangeBegin { get; private init; }

    /// <summary>The range's end.</summary>
    public RubyValue? RangeEnd { get; private init; }

    /// <summary>Whether the end is not part of the range.</summary>
    public bool RangeExclusive { get; private init; }

    /// <summary>A block as a value.</summary>
    public static RubyValue OfBlock(RubyNode pBlock) => new(RubyValueKind.Proc)
    {
        Block = pBlock,
    };

    /// <summary>
    /// A list, and it can grow.
    /// </summary>
    /// <param name="pItems">The values it starts with.</param>
    /// <returns>The list.</returns>
    /// <remarks>
    /// <para>
    /// <strong>The values are copied into a list, and not kept as they
    /// are.</strong> A caller hands over whatever it has — an array from a
    /// collection expression, a read-only view —
    /// <strong>and an array does not grow</strong>.
    /// </para>
    /// <para>
    /// <strong>And that is what makes `push` work.</strong>
    /// <c>akteure.push(held)</c> changes the list the name points at, and
    /// <strong>a reader whose lists cannot grow makes every loop that
    /// gathers something a loop that gathers nothing</strong> — measured:
    /// <c>3.times { |i| g.push(i) }</c> left <c>g</c> empty, and that is how
    /// every status window builds its rows.
    /// </para>
    /// <para>
    /// <strong>And a hash goes through a different door.</strong> Its pairs
    /// are read from the same list, and <c>hash.push</c> is a mistake in
    /// Ruby rather than a change,
    /// <strong>so the two are apart</strong> and neither hides the other.
    /// </para>
    /// </remarks>
    public static RubyValue OfArray(IReadOnlyList<RubyValue> pItems) =>
        new(RubyValueKind.Object)
        {
            Items = new List<RubyValue>(pItems),
            IsList = true,
        };

    public static RubyValue OfInteger(long pValue) =>
        new(RubyValueKind.Integer) { Integer = pValue };

    public static RubyValue OfReal(double pValue) =>
        new(RubyValueKind.Float) { Real = pValue };

    /// <summary>Largest string a game script may build (doubling a string would otherwise eat all memory).</summary>
    public const int MaxStringBytes = 32 * 1024 * 1024;

    public static RubyValue OfBytes(byte[] pBytes)
    {
        if (pBytes.Length > MaxStringBytes)
        {
            throw new RubyRuntimeException("NoMemoryError", "failed to allocate memory: string too large");
        }
        return new(RubyValueKind.String) { Bytes = pBytes };
    }

    public static RubyValue OfSymbol(string pName) =>
        new(RubyValueKind.Symbol) { Name = pName };

    public static RubyValue OfRegexp(string pSource, int pOptions) =>
        new(RubyValueKind.Regexp) { Source = pSource, Options = pOptions };

    public static RubyValue OfObject(
        string? pClassName, IReadOnlyDictionary<RubyValue, RubyValue> pMembers) =>
        new(RubyValueKind.Object) { ClassName = pClassName, Members = pMembers };

    public static RubyValue OfEmptyObject(string? pClassName) =>
        new(RubyValueKind.Object)
        {
            ClassName = pClassName,
            Members = new Dictionary<RubyValue, RubyValue>(),
        };

    /// <summary>
    /// Whether two values are the same thing, by what they are.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two integers with the same number are the same integer. Two strings with
    /// the same bytes are the same string. Two objects are the same object only
    /// if they are the same reference, because an object in a game is defined by
    /// its identity and not by what is inside it: two objects that happen to hold
    /// the same members are still two objects.
    /// </para>
    /// <para>
    /// This is the identity the language gives a value, not an answer to a
    /// question a script may ask. Ruby's own equality asks more than this and
    /// gives each class a say, so a script that compares two values the way Ruby
    /// does is doing something this does not do for it.
    /// </para>
    /// </remarks>
    public bool Equals(RubyValue? pOther)
    {
        if (ReferenceEquals(this, pOther))
        {
            return true;
        }
        if (pOther == null || pOther.Kind != Kind)
        {
            return false;
        }
        switch (Kind)
        {
            case RubyValueKind.Nil:
                return true;
            case RubyValueKind.Integer:
                return Integer == pOther.Integer;
            case RubyValueKind.Float:
                // A float and an integer are different kinds, and a number that
                // is the same either way is a question about converting, not
                // about whether two values are the same.
                return Real.Equals(pOther.Real);
            case RubyValueKind.String:
                return Bytes.AsSpan().SequenceEqual(pOther.Bytes);
            case RubyValueKind.Symbol:
                return string.Equals(Name, pOther.Name, StringComparison.Ordinal);
            case RubyValueKind.Regexp:
                return Options == pOther.Options
                    && string.Equals(Source, pOther.Source, StringComparison.Ordinal);
            case RubyValueKind.Boolean:
                return Boolean == pOther.Boolean;
            case RubyValueKind.Object:
                return false;
            default:
                return false;
        }
    }

    public override bool Equals(object? pOther) => Equals(pOther as RubyValue);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        switch (Kind)
        {
            case RubyValueKind.Integer:
                hash.Add(Integer);
                break;
            case RubyValueKind.Float:
                hash.Add(Real);
                break;
            case RubyValueKind.String:
                hash.AddBytes(Bytes);
                break;
            case RubyValueKind.Symbol:
                hash.Add(Name, StringComparer.Ordinal);
                break;
            case RubyValueKind.Regexp:
                hash.Add(Source, StringComparer.Ordinal);
                hash.Add(Options);
                break;
            case RubyValueKind.Boolean:
                hash.Add(Boolean);
                break;
            case RubyValueKind.Object:
                // A whole value is identified by who holds the reference, so its
                // hash follows that too. Two that hold the same members are two
                // values and must not be filed under one number.
                hash.Add(RuntimeHelpersGetHash());
                break;
        }
        return hash.ToHashCode();
    }

    private int RuntimeHelpersGetHash() =>
        System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    public override string ToString()
    {
        return Kind switch
        {
            RubyValueKind.Nil => "nil",
            RubyValueKind.Integer => Integer.ToString(System.Globalization.CultureInfo.InvariantCulture),
            RubyValueKind.Float => Real.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            RubyValueKind.String => $"\"{Bytes.Length} bytes\"",
            RubyValueKind.Symbol => Name ?? "",
            RubyValueKind.Regexp => Source ?? "",
            RubyValueKind.Boolean => Boolean ? "true" : "false",
            RubyValueKind.Object => IsList ? $"[{Items.Count} items]" : ClassName ?? "object",
            _ => "?",
        };
    }
}
