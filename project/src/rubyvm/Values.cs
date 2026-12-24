using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace UniversalRPG.RubyVm;

/// <summary>Interned symbol. Ruby <c>nil</c> is C# null, true/false are boxed bools, Integer is long/BigInteger, Float is double.</summary>
public sealed class RSymbol
{
    private static readonly Dictionary<string, RSymbol> Table = new(StringComparer.Ordinal);
    public readonly string Name;
    private RSymbol(string name) => Name = name;
    public static RSymbol Get(string name)
    {
        lock (Table)
        {
            if (!Table.TryGetValue(name, out var s)) Table[name] = s = new RSymbol(name);
            return s;
        }
    }
    public override string ToString() => Name;
}

/// <summary>Mutable string. Binary strings hold one byte per char (0..255).</summary>
public sealed class RString
{
    private string _s;
    private StringBuilder? _sb;
    public bool Frozen;
    public bool Binary;
    /// <summary>Longest string a script may build (chars); beyond this the script ends with NoMemoryError.</summary>
    public const int MaxChars = 32 * 1024 * 1024;
    private static void Check(long n) { if (n > MaxChars) throw Interp.Current.MakeError(Interp.Current.NoMemoryErrorClass, "failed to allocate memory"); }
    public RString(string s) { Check(s.Length); _s = s; }
    public string Value
    {
        get { if (_sb != null) { _s = _sb.ToString(); _sb = null; } return _s; }
        set { Check(value.Length); _s = value; _sb = null; }
    }
    public void Append(string t)
    {
        Check((long)Length + t.Length);
        if (_sb == null) { _sb = new StringBuilder(_s, Math.Max(16, _s.Length * 2)); }
        _sb.Append(t);
    }
    public int Length => _sb?.Length ?? _s.Length;
    public override string ToString() => Value;
    public byte[] ToBytesFromLatin1() => Value.Select(c => (byte)c).ToArray();
    public byte[] ToBytes() => Binary ? Latin1(Value) : Encoding.UTF8.GetBytes(Value);
    public static byte[] Latin1(string s) { var b = new byte[s.Length]; for (var i = 0; i < b.Length; i++) b[i] = (byte)s[i]; return b; }
    public static RString FromBytes(byte[] b, bool binary)
    {
        if (!binary) return new RString(Encoding.UTF8.GetString(b));
        var sb = new StringBuilder(b.Length);
        foreach (var x in b) sb.Append((char)x);
        return new RString(sb.ToString()) { Binary = true };
    }
}

public sealed class RArray
{
    public List<object?> L;
    public bool Frozen;
    public RArray() { L = new List<object?>(); }
    public RArray(List<object?> l) { L = l; }
    public RArray(IEnumerable<object?> e) { L = new List<object?>(e); }
    public int Count => L.Count;
    public object? this[int i] { get => L[i]; set => L[i] = value; }
}

public sealed class RRange
{
    public readonly object? Begin, End;
    public readonly bool Exclusive;
    public RRange(object? b, object? e, bool excl) { Begin = b; End = e; Exclusive = excl; }
}

public class RObject
{
    public RClass Class;
    public Dictionary<string, object?>? Ivars;
    public RClass? Singleton;
    public bool Frozen;
    public RObject(RClass c) { Class = c; }
    public object? GetIvar(string n) => Ivars != null && Ivars.TryGetValue(n, out var v) ? v : null;
    public void SetIvar(string n, object? v) { (Ivars ??= new Dictionary<string, object?>(StringComparer.Ordinal))[n] = v; }
    /// <summary>Payload for built-in subclasses (Exception message, Struct values, Bitmap handles, Time ticks ...).</summary>
    public object? Data;
}

public enum Visibility { Public, Private, Protected }

public sealed class RClass : RObject
{
    public string? Name;
    public RClass? Super;
    public bool IsModule;
    public bool IsSingleton;
    public object? Attached;
    public RClass? LexicalParent;
    public readonly Dictionary<string, RMethod> Methods = new(StringComparer.Ordinal);
    public readonly Dictionary<string, object?> Consts = new(StringComparer.Ordinal);
    public readonly Dictionary<string, object?> ClassVars = new(StringComparer.Ordinal);
    public readonly List<RClass> Includes = new();
    public readonly List<RClass> Prepends = new();
    public readonly List<RClass> Extended = new();
    private List<RClass>? _mro;
    private int _mroVersion = -1;
    public static int Version;
    /// <summary>Builds instances of this class: used by built-in classes whose instances need a payload.</summary>
    public Func<RClass, RObject>? Allocator;
    public Dictionary<string, RMethod?>? Cache;
    public int CacheVer = -1;
    public RClass? SingletonMeta;

    public RClass(RClass? meta, string? name, RClass? super, bool isModule = false) : base(meta!)
    {
        Name = name; Super = super; IsModule = isModule;
    }

    public List<RClass> Mro()
    {
        if (_mro != null && _mroVersion == Version) return _mro;
        var list = new List<RClass>();
        for (var c = this; c != null; c = c.Super)
        {
            AddWithModules(c, list);
        }
        _mro = list; _mroVersion = Version;
        return list;
    }

    private static void AddWithModules(RClass c, List<RClass> list)
    {
        for (var i = c.Prepends.Count - 1; i >= 0; i--) AddModule(c.Prepends[i], list);
        if (!list.Contains(c)) list.Add(c);
        for (var i = c.Includes.Count - 1; i >= 0; i--) AddModule(c.Includes[i], list);
    }

    private static void AddModule(RClass m, List<RClass> list)
    {
        if (list.Contains(m)) return;
        for (var i = m.Prepends.Count - 1; i >= 0; i--) AddModule(m.Prepends[i], list);
        list.Add(m);
        for (var i = m.Includes.Count - 1; i >= 0; i--) AddModule(m.Includes[i], list);
    }

    public bool IsSubclassOf(RClass other)
    {
        if (ReferenceEquals(this, other)) return true;
        foreach (var c in Mro()) if (ReferenceEquals(c, other)) return true;
        return false;
    }

    public override string ToString() => Name ?? "#<Class:0x0001>";
}

public abstract class RMethod
{
    public string Name = "";
    public RClass Owner = null!;
    public Visibility Vis;
    public int Arity = -1;
    public abstract object? Call(Interp it, object? self, object?[] args, RProc? blk);
    public virtual RMethod CloneFor(string name, RClass owner, Visibility vis)
    {
        var m = (RMethod)MemberwiseClone();
        m.Name = name; m.Owner = owner; m.Vis = vis;
        return m;
    }
}

public delegate object? NativeFn(Interp it, object? self, object?[] args, RProc? blk);

public sealed class NativeMethod : RMethod
{
    private readonly NativeFn _fn;
    public NativeMethod(string name, int arity, NativeFn fn) { Name = name; Arity = arity; _fn = fn; }
    public override object? Call(Interp it, object? self, object?[] args, RProc? blk)
    {
        if (Arity >= 0 && args.Length != Arity)
            throw it.ArgError($"wrong number of arguments (given {args.Length}, expected {Arity})");
        it.EnterCall();
        try { return _fn(it, self, args, blk); }
        catch (NullReferenceException) { throw blk == null ? it.MakeError(it.LocalJumpErrorClass, "no block given (yield)") : it.TypeError($"nil is not a valid argument for {Name}"); }
        catch (InvalidCastException) { throw it.TypeError($"wrong argument type for {Name}"); }
        catch (IndexOutOfRangeException) { throw it.ArgError($"wrong number of arguments for {Name} (given {args.Length})"); }
        catch (ArgumentOutOfRangeException) { throw it.ArgError($"argument out of range for {Name}"); }
        catch (FormatException) { throw it.ArgError($"invalid value for {Name}"); }
        catch (OverflowException) { throw it.MakeError(it.RangeErrorClass, $"integer out of range for {Name}"); }
        finally { it.ExitCall(); }
    }
}

public sealed class RProc
{
    public BlockNode? Node;
    public Env? Env;
    public object? Self;
    public bool IsLambda;
    public NativeFn? Native;
    public int NativeArity = -1;
    public RMethod? FromMethod;
    public Ctx? CtxOverride;
    public object? Tag = new object();
    public int Arity => Native != null ? NativeArity : Node!.Arity(IsLambda);
}

/// <summary>A Ruby exception travelling through C# frames.</summary>
public sealed class RubyError : Exception
{
    public readonly RObject Exc;
    public RubyError(RObject exc) : base("ruby error") { Exc = exc; }
    public override string Message => Interp.DescribeError(Exc);
}

public sealed class ThrowException : Exception
{
    public readonly object? Tag, Value;
    public ThrowException(object? tag, object? value) { Tag = tag; Value = value; }
}

/// <summary>Non-local <c>break</c> out of a block, caught at the call that created it.</summary>
public sealed class BreakException : Exception
{
    public readonly object? Tag, Value;
    public BreakException(object? tag, object? value) { Tag = tag; Value = value; }
}

/// <summary><c>return</c> from inside a block, caught by the method frame that created the block.</summary>
public sealed class ReturnException : Exception
{
    public readonly Ctx Target; public readonly object? Value;
    public ReturnException(Ctx t, object? v) { Target = t; Value = v; }
}

public sealed class StopIterationInternal : Exception { }

/// <summary>Raised when a sandbox limit is hit (steps, memory); surfaces to Ruby as a fatal-ish error.</summary>
public sealed class VmLimitException : Exception
{
    public VmLimitException(string m) : base(m) { }
}

/// <summary>Insertion-ordered hash with Ruby key semantics.</summary>
public sealed class RHash
{
    private sealed class Entry { public object? Key; public object? Value; public bool Dead; }
    private readonly List<Entry> _entries = new();
    private readonly Dictionary<object, Entry> _index;
    private object? _nilEntry; private Entry? _nilE;
    public object? Default;
    public RProc? DefaultProc;
    public bool Frozen;
    public bool CompareById;
    private int _dead;

    public RHash() { _index = new Dictionary<object, Entry>(KeyComparer.Instance); }

    public int Count => _entries.Count - _dead + (_nilE != null && !_nilE.Dead ? 0 : 0);

    public bool TryGet(object? key, out object? value)
    {
        if (key == null) { if (_nilE != null && !_nilE.Dead) { value = _nilE.Value; return true; } value = null; return false; }
        if (_index.TryGetValue(key, out var e)) { value = e.Value; return true; }
        value = null; return false;
    }

    public void Set(object? key, object? value)
    {
        if (key is RString rs && !rs.Frozen) { key = new RString(rs.Value) { Frozen = true, Binary = rs.Binary }; }
        if (key == null)
        {
            if (_nilE != null && !_nilE.Dead) { _nilE.Value = value; return; }
            _nilE = new Entry { Key = null, Value = value }; _entries.Add(_nilE); return;
        }
        if (_index.TryGetValue(key, out var e)) { e.Value = value; return; }
        e = new Entry { Key = key, Value = value };
        _index[key] = e; _entries.Add(e);
    }

    public bool Remove(object? key, out object? old)
    {
        if (key == null)
        {
            if (_nilE != null && !_nilE.Dead) { old = _nilE.Value; _nilE.Dead = true; _nilE = null; _dead++; Compact(); return true; }
            old = null; return false;
        }
        if (_index.TryGetValue(key, out var e)) { old = e.Value; e.Dead = true; _index.Remove(key); _dead++; Compact(); return true; }
        old = null; return false;
    }

    private void Compact()
    {
        if (_dead > 16 && _dead > _entries.Count / 2) { _entries.RemoveAll(x => x.Dead); _dead = 0; }
    }

    public void Clear() { _entries.Clear(); _index.Clear(); _nilE = null; _dead = 0; }

    public IEnumerable<KeyValuePair<object?, object?>> Pairs()
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            if (!e.Dead) yield return new KeyValuePair<object?, object?>(e.Key, e.Value);
        }
    }

    public List<KeyValuePair<object?, object?>> Snapshot() => new(Pairs());
    public RHash Dup() { var h = new RHash { Default = Default, DefaultProc = DefaultProc, CompareById = CompareById }; foreach (var p in Pairs()) h.Set(p.Key, p.Value); return h; }

    public void Rehash()
    {
        var snap = Snapshot(); Clear();
        foreach (var p in snap) Set(p.Key, p.Value);
    }
}

public sealed class KeyComparer : IEqualityComparer<object>
{
    public static readonly KeyComparer Instance = new();
    public new bool Equals(object? a, object? b) => Interp.Current.KeyEql(a, b);
    public int GetHashCode(object o) => Interp.Current.KeyHash(o);
}
