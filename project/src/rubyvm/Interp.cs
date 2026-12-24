using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;

namespace UniversalRPG.RubyVm;

public sealed class UndefMarker : RMethod
{
    public static readonly UndefMarker Instance = new();
    public override object? Call(Interp it, object? self, object?[] args, RProc? blk) => throw new InvalidOperationException();
}

public sealed class ProcMethod : RMethod
{
    public readonly RProc Proc;
    public ProcMethod(RProc p) { Proc = p; Arity = p.Arity; }
    public override object? Call(Interp it, object? self, object?[] args, RProc? blk)
    {
        var ctx = Proc.Env!.C.Clone();
        ctx.Self = self; ctx.Method = null; ctx.MethodName = Name; ctx.MethodOwner = Owner; ctx.Args = args; ctx.Block = blk;
        ctx.ReturnTarget = ctx;
        var saved = Proc.IsLambda;
        return it.CallProcWithCtx(Proc, args, blk, ctx, true);
    }
}

public sealed class AttrReader : RMethod
{
    public readonly string Ivar;
    public AttrReader(string name) { Ivar = "@" + name; Arity = 0; }
    public override object? Call(Interp it, object? self, object?[] args, RProc? blk)
    {
        if (args.Length != 0) throw it.ArgError($"wrong number of arguments (given {args.Length}, expected 0)");
        return it.GetIvar(self, Ivar);
    }
}

public sealed class AttrWriter : RMethod
{
    public readonly string Ivar;
    public AttrWriter(string name) { Ivar = "@" + name; Arity = 1; }
    public override object? Call(Interp it, object? self, object?[] args, RProc? blk)
    {
        if (args.Length != 1) throw it.ArgError($"wrong number of arguments (given {args.Length}, expected 1)");
        it.SetIvar(self, Ivar, args[0]); return args[0];
    }
}

public sealed class RRegexp
{
    public string Source = ""; public string Flags = "";
    public System.Text.RegularExpressions.Regex Rx = null!;
    public string ToSource() => (Flags.Contains('i') || Flags.Contains('m') || Flags.Contains('x'))
        ? $"(?{(Flags.Contains('m') ? "m" : "")}{(Flags.Contains('i') ? "i" : "")}{(Flags.Contains('x') ? "x" : "")}-{(Flags.Contains('m') ? "" : "m")}{(Flags.Contains('i') ? "" : "i")}{(Flags.Contains('x') ? "" : "x")}:{Source})" : $"(?-mix:{Source})";
}

public sealed partial class Interp
{
    public static readonly object True = true, False = false;
    [ThreadStatic] private static Interp? _current;
    public static Interp Current { get => _current ?? throw new InvalidOperationException("no interpreter on this thread"); set => _current = value; }
    public static int ConstVersion;
    public static bool Truthy(object? v) => v != null && !(v is bool b && !b);
    public static object Bool(bool b) => b ? True : False;

    public Sig Signal; public object? SigVal; public int Line; public string File = "(ruby)";
    public RObject? CurrentException;
    public readonly Dictionary<string, object?> Globals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _gAlias = new(StringComparer.Ordinal);

    // core classes
    public RClass BasicObjectClass = null!, ObjectClass = null!, ModuleClass = null!, ClassClass = null!, KernelModule = null!, ComparableModule = null!, EnumerableModule = null!;
    public RClass NilClass = null!, TrueClass = null!, FalseClass = null!, NumericClass = null!, IntegerClass = null!, FloatClass = null!, StringClass = null!, SymbolClass = null!,
        ArrayClass = null!, HashClass = null!, RangeClass = null!, ProcClass = null!, MethodClass = null!, RegexpClass = null!, MatchDataClass = null!, TimeClass = null!, StructClass = null!, MathModule = null!;
    public RClass ExceptionClass = null!, StandardErrorClass = null!, RuntimeErrorClass = null!, ArgumentErrorClass = null!, TypeErrorClass = null!, NameErrorClass = null!, NoMethodErrorClass = null!,
        ZeroDivisionErrorClass = null!, IndexErrorClass = null!, KeyErrorClass = null!, RangeErrorClass = null!, StopIterationClass = null!, LocalJumpErrorClass = null!, FrozenErrorClass = null!,
        SystemStackErrorClass = null!, NotImplementedErrorClass = null!, IOErrorClass = null!, EOFErrorClass = null!, FloatDomainErrorClass = null!, ScriptErrorClass = null!, SecurityErrorClass = null!, NoMemoryErrorClass = null!,
        SystemExitClass = null!, InterruptClass = null!, UncaughtThrowErrorClass = null!, LoadErrorClass = null!, SyntaxErrorClass = null!, EncodingErrorClass = null!, ThreadErrorClass = null!, FiberErrorClass = null!, RegexpErrorClass = null!;
    public RObject MainObject = null!;
    public RString? MainToS;

    // sandbox
    /// <summary>Game scripts that reopen a class with another superclass keep running (RGSS games ship such scripts).</summary>
    public bool LenientSuperclass;
    public long StepLimit = long.MaxValue; public long Steps;
    public int MaxDepth = 3000; private int _depth;
    public CancellationToken Cancellation;
    public Action<string>? ErrOutput; public RClass ENOENTClass = null!;
    public Action<string>? Output;                // puts/print sink; null = discard

    public Interp()
    {
        Current = this;
        Bootstrap();
    }

    public void Tick()
    {
        if (++Steps > StepLimit) throw new VmLimitException("this script ran too many steps without finishing; the runtime stops it rather than hang");
        if ((Steps & 0x7FF) == 0) Cancellation.ThrowIfCancellationRequested();
        if ((Steps & 0xFFF) == 0 && GC.GetTotalMemory(false) > MaxHeapBytes)
        {
            GC.Collect();
            if (GC.GetTotalMemory(true) > MaxHeapBytes) throw MakeError(NoMemoryErrorClass, "failed to allocate memory");
        }
    }
    /// <summary>Managed heap size above which a running script is stopped with NoMemoryError.</summary>
    public long MaxHeapBytes = 1536L * 1024 * 1024;

    public void EnterCall()
    {
        if (++_depth > MaxDepth) { _depth--; throw new RubyError(MakeException(SystemStackErrorClass, "stack level too deep")); }
        if ((_depth & 0x7) == 0 && !RuntimeHelpers.TryEnsureSufficientExecutionStack()) { _depth--; throw new RubyError(MakeException(SystemStackErrorClass, "stack level too deep")); }
    }
    public void ExitCall() { _depth--; }
    public int Depth => _depth;
    public void ResetDepth() { _depth = 0; }

    // ------------------------------------------------------------------ running code

    public object? Eval(string src, string file = "(eval)", object? self = null)
    {
        var prev = Current; Current = this;
        try
        {
            var node = Parser.ParseProgram(src, file, out var scope);
            var ctx = new Ctx { It = this, Self = self ?? MainObject, Cref = ObjectClass, Lex = new LexScope(ObjectClass, null), DefVis = Visibility.Private };
            ctx.ReturnTarget = ctx;
            var env = new Env(scope.Names.Count, null, ctx);
            var old = File; File = file;
            try
            {
                var r = node.Eval(env);
                if (Signal != Sig.None) { r = SigVal; Signal = Sig.None; SigVal = null; }
                return r;
            }
            finally { File = old; }
        }
        catch (SyntaxError se) { throw new RubyError(MakeException(SyntaxErrorClass, se.Message)); }
        finally { Current = prev; }
    }

    // ------------------------------------------------------------------ class machinery

    public RClass ClassOfForDispatch(object? o)
    {
        switch (o)
        {
            case null: return NilClass;
            case RClass c: return SingletonOf(c);
            case RObject ro: return ro.Singleton ?? ro.Class;
            case long: return IntegerClass;
            case RString: return StringClass;
            case RSymbol: return SymbolClass;
            case RArray: return ArrayClass;
            case RHash: return HashClass;
            case double: return FloatClass;
            case bool b: return b ? TrueClass : FalseClass;
            case RRange: return RangeClass;
            case RProc: return ProcClass;
            case BigInteger: return IntegerClass;
            case RRegexp: return RegexpClass;
        }
        return ObjectClass;
    }

    public RClass ClassOf(object? o)
    {
        if (o is RObject ro) return ro.Class is { IsSingleton: true } ? RealClass(ro.Class) : ro.Class;
        return ClassOfForDispatch(o);
    }

    public RClass RealClass(RClass c) { while (c.IsSingleton && c.Super != null) c = c.Super; return c; }
    public RClass RealSuper(RClass c) { var s = c.Super; while (s != null && s.IsSingleton) s = s.Super; return s!; }

    public RClass SingletonOf(object? o)
    {
        if (o is RClass c)
        {
            if (c.SingletonMeta != null) return c.SingletonMeta;
            RClass sup = c.IsModule ? ModuleClass : (c.Super != null ? SingletonOf(c.Super) : ClassClass);
            var meta = new RClass(ClassClass, null, sup) { IsSingleton = true, Attached = c };
            c.SingletonMeta = meta; c.Singleton = meta;
            RClass.Version++;
            return meta;
        }
        if (o is RObject ro)
        {
            if (ro.Singleton != null) return ro.Singleton;
            var meta = new RClass(ClassClass, null, ro.Class) { IsSingleton = true, Attached = ro };
            ro.Singleton = meta; RClass.Version++;
            return meta;
        }
        throw TypeError("can't define singleton");
    }

    public RClass DefineClass(string name, RClass? super, RClass? under = null)
    {
        var c = new RClass(ClassClass, name, super);
        c.LexicalParent = under;
        (under ?? ObjectClass).Consts[name] = c; ConstVersion++;
        if (under != null && under != ObjectClass) c.Name = under.Name + "::" + name;
        return c;
    }

    public RClass DefineModule(string name, RClass? under = null)
    {
        var m = new RClass(ModuleClass, name, null, true);
        m.LexicalParent = under;
        (under ?? ObjectClass).Consts[name] = m; ConstVersion++;
        if (under != null && under != ObjectClass) m.Name = under.Name + "::" + name;
        return m;
    }

    public RClass DefineClassUnder(RClass container, string name, RClass? super, bool isModule)
    {
        RClass c = isModule ? new RClass(ModuleClass, name, null, true) : new RClass(ClassClass, name, super);
        c.LexicalParent = container;
        c.Name = container == ObjectClass ? name : container.Name + "::" + name;
        container.Consts[name] = c; ConstVersion++;
        RClass.Version++;
        return c;
    }

    public void Inherited(RClass sup, RClass sub)
    {
        var m = FindMethod(SingletonOf(sup), "inherited");
        if (m != null && m is not NativeMethod) m.Call(this, sup, new object?[] { sub }, null);
    }

    public void MethodAdded(RClass c, string name)
    {
        if (c.IsSingleton) return;
        var m = FindMethod(SingletonOf(c), "method_added");
        if (m != null && m is not NativeMethod) m.Call(this, c, new object?[] { RSymbol.Get(name) }, null);
    }

    public RMethod? FindMethod(RClass cls, string name)
    {
        if (cls.Cache == null || cls.CacheVer != RClass.Version) { cls.Cache = new Dictionary<string, RMethod?>(StringComparer.Ordinal); cls.CacheVer = RClass.Version; }
        else if (cls.Cache.TryGetValue(name, out var cached)) return cached;
        RMethod? found = null;
        foreach (var c in cls.Mro())
        {
            if (c.Methods.TryGetValue(name, out var m)) { found = m is UndefMarker ? null : m; break; }
        }
        cls.Cache[name] = found;
        return found;
    }

    public void AddMethod(RClass c, string name, RMethod m)
    {
        m.Name = name; m.Owner = c; c.Methods[name] = m; RClass.Version++;
    }

    public void Def(RClass c, string name, int arity, NativeFn fn) => AddMethod(c, name, new NativeMethod(name, arity, fn));
    public void DefS(RClass c, string name, int arity, NativeFn fn) => AddMethod(SingletonOf(c), name, new NativeMethod(name, arity, fn));
    public void DefPrivate(RClass c, string name, int arity, NativeFn fn) { var m = new NativeMethod(name, arity, fn) { Vis = Visibility.Private }; AddMethod(c, name, m); }
    public void Alias(RClass c, string newName, string old) { var m = c.Methods[old]; AddMethod(c, newName, m.CloneFor(newName, c, m.Vis)); }

    public void AliasMethod(RClass c, string newName, string oldName)
    {
        var m = FindMethod(c, oldName);
        if (m == null && c.IsModule) m = FindMethod(ObjectClass, oldName);
        if (m == null) throw MakeError(NameErrorClass, $"undefined method `{oldName}' for class '{c.Name}'");
        var copy = m.CloneFor(m.Name, m.Owner, m.Vis);
        c.Methods[newName] = copy; RClass.Version++;
    }

    public void UndefMethod(RClass c, string name)
    {
        c.Methods[name] = UndefMarker.Instance; RClass.Version++;
    }

    public bool IsKindOf(object? o, RClass c) => ClassOfForDispatch(o).IsSubclassOf(c);
    public bool IsA(object? o, RClass c) => ClassOfForDispatch(o).IsSubclassOf(c);

    // ------------------------------------------------------------------ sending

    public object? Send(object? recv, string name, params object?[] args) => Send(recv, name, args, null);

    public object? Send(object? recv, string name, object?[] args, RProc? blk)
    {
        var m = FindMethod(ClassOfForDispatch(recv), name);
        if (m == null) return MethodMissing(recv, name, args, blk, false, null);
        Tick();
        return m.Call(this, recv, args, blk);
    }

    public object? SendChecked(object? recv, string name, object?[] args, RProc? blk, bool selfCall, Ctx? ctx)
    {
        var m = FindMethod(ClassOfForDispatch(recv), name);
        if (m == null) return MethodMissing(recv, name, args, blk, false, ctx);
        if (!selfCall && m.Vis == Visibility.Private) throw NoMethodVis(recv, name, "private");
        if (!selfCall && m.Vis == Visibility.Protected && ctx != null && !IsKindOf(ctx.Self, m.Owner)) throw NoMethodVis(recv, name, "protected");
        Tick();
        return m.Call(this, recv, args, blk);
    }

    public bool RespondTo(object? recv, string name, bool includePrivate = false)
    {
        var m = FindMethod(ClassOfForDispatch(recv), name);
        if (m != null) return includePrivate || m.Vis == Visibility.Public;
        var rm = FindMethod(ClassOfForDispatch(recv), "respond_to_missing?");
        if (rm != null && rm is not NativeMethod) return Truthy(rm.Call(this, recv, new object?[] { RSymbol.Get(name), Bool(includePrivate) }, null));
        return false;
    }

    public object? MethodMissing(object? recv, string name, object?[] args, RProc? blk, bool isVCall, Ctx? ctx)
    {
        var mm = FindMethod(ClassOfForDispatch(recv), "method_missing");
        if (mm != null && mm is not NativeMethod)
        {
            var full = new object?[args.Length + 1]; full[0] = RSymbol.Get(name); Array.Copy(args, 0, full, 1, args.Length);
            return mm.Call(this, recv, full, blk);
        }
        var desc = DescribeForError(recv);
        if (isVCall) throw MakeError(NameErrorClass, $"undefined local variable or method `{name}' for {desc}", RSymbol.Get(name));
        throw MakeError(NoMethodErrorClass, $"undefined method `{name}' for {desc}", RSymbol.Get(name));
    }

    public string DescribeForError(object? recv)
    {
        if (recv == null) return "nil";
        if (recv is bool b) return b ? "true" : "false";
        if (ReferenceEquals(recv, MainObject)) return "main";
        if (recv is RClass c) return (c.IsModule ? "module " : "class ") + c.Name;
        return "an instance of " + ClassOf(recv).Name;
    }

    public RubyError NoMethodVis(object? recv, string name, string vis) =>
        MakeError(NoMethodErrorClass, $"{vis} method `{name}' called for {DescribeForError(recv)}", RSymbol.Get(name));

    public object? CallSuper(Ctx c, object?[] args, RProc? blk)
    {
        var self = c.Self; var name = c.MethodName!; var owner = c.MethodOwner!;
        var mro = ClassOfForDispatch(self).Mro();
        var idx = mro.IndexOf(owner);
        for (var i = idx + 1; i < mro.Count; i++)
        {
            if (mro[i].Methods.TryGetValue(name, out var m))
            {
                if (m is UndefMarker) break;
                Tick();
                return m.Call(this, self, args, blk);
            }
        }
        if (name == "initialize" || name == "inherited" || name == "method_added" || name == "included" || name == "extended") return null;
        if (name == "respond_to_missing?") return False;
        if (name == "method_missing") throw MakeError(NoMethodErrorClass, $"undefined method `{(args.Length > 0 ? ToStr(args[0]) : "?")}' for {DescribeForError(self)}");
        throw MakeError(NoMethodErrorClass, $"super: no superclass method '{name}' for {DescribeForError(self)}");
    }

    public bool HasSuper(Ctx c)
    {
        if (c.MethodName == null || c.MethodOwner == null) return false;
        var mro = ClassOfForDispatch(c.Self).Mro(); var idx = mro.IndexOf(c.MethodOwner);
        for (var i = idx + 1; i < mro.Count; i++) if (mro[i].Methods.ContainsKey(c.MethodName)) return true;
        return false;
    }

    public object?[] CurrentMethodArgs(Env e)
    {
        var root = e; while (root.Up != null) root = root.Up;
        var m = e.C.Method;
        if (m == null) return e.C.Args;
        var pl = m.Def.Params; var l = new List<object?>();
        foreach (var p in pl.Pre) l.Add(root.V[p.Slot]);
        foreach (var p in pl.Opt) l.Add(root.V[p.Slot]);
        if (pl.Rest != null && pl.Rest.Slot >= 0) l.AddRange(((RArray)root.V[pl.Rest.Slot]!).L);
        foreach (var p in pl.Post) l.Add(root.V[p.Slot]);
        if (pl.Kw.Count > 0 || (pl.KwRest != null && pl.KwRest.Slot >= 0))
        {
            var h = new RHash();
            foreach (var k in pl.Kw) h.Set(RSymbol.Get(k.Name), root.V[k.Slot]);
            if (pl.KwRest is { Slot: >= 0 } kr && root.V[kr.Slot] is RHash kh) foreach (var p in kh.Pairs()) h.Set(p.Key, p.Value);
            if (h.Count > 0) l.Add(h);
        }
        return l.ToArray();
    }

    // ------------------------------------------------------------------ procs

    public RProc? ToProc(object? v)
    {
        switch (v)
        {
            case null: return null;
            case RProc p: return p;
            case RSymbol s:
            {
                var name = s.Name;
                return new RProc { Native = (it, self, args, blk) => { if (args.Length == 0) throw ArgError("no receiver given"); var rest = new object?[args.Length - 1]; Array.Copy(args, 1, rest, 0, rest.Length); return it.Send(args[0], name, rest, blk); }, NativeArity = -2, IsLambda = true };
            }
            case RObject o when o.Class == MethodClass: return (RProc)Send(o, "to_proc")!;
        }
        var r = Send(v, "to_proc");
        if (r is RProc rp) return rp;
        throw TypeError($"wrong argument type {ClassOf(v).Name} (expected Proc)");
    }

    public object? CallProc(RProc p, params object?[] args) => CallProcFull(p, args, null);

    public object? CallProcFull(RProc p, object?[] args, RProc? blk)
    {
        if (p.Native != null) return p.Native(this, p.Self, args, blk);
        return CallProcWithCtx(p, args, blk, p.CtxOverride ?? p.Env!.C, false);
    }

    /// <summary>instance_eval / class_eval / define_method style invocation with a different self.</summary>
    public object? CallProcWithSelf(RProc p, object? self, object?[] args, RClass? cref = null, RProc? blk = null)
    {
        if (p.Native != null) return p.Native(this, self, args, blk);
        var ctx = p.Env!.C.Clone();
        ctx.Self = self; if (cref != null) { ctx.Cref = cref; ctx.Lex = new LexScope(cref, p.Env.C.Lex); }
        ctx.DefVis = Visibility.Public; ctx.ModuleFunction = false;
        return CallProcWithCtx(p, args, blk, ctx, false);
    }

    public object? CallProcWithCtx(RProc p, object?[] args, RProc? blk, Ctx ctx, bool asMethod)
    {
        var node = p.Node!;
        var env = new Env(node.NumVars, p.Env, ctx);
        var lambda = p.IsLambda || asMethod;
        EnterCall();
        try
        {
            while (true)
            {
                BindParams(node.Params, env, args, lambda, "block", blk, !node.HasExplicitParams);
                var r = node.Body?.Eval(env);
                if (Signal != Sig.None)
                {
                    var sig = Signal; var v = SigVal; Signal = Sig.None; SigVal = null;
                    switch (sig)
                    {
                        case Sig.Next: return v;
                        case Sig.Break:
                            if (lambda) return v;
                            throw new BreakException(p.Tag, v);
                        case Sig.Return:
                            if (lambda) return v;
                            throw new ReturnException(ctx.ReturnTarget, v);
                        case Sig.Redo: continue;
                        default: return r;
                    }
                }
                return r;
            }
        }
        catch (ReturnException re) when (asMethod && ReferenceEquals(re.Target, ctx)) { return re.Value; }
        catch (ReturnException re) when (p.IsLambda && ReferenceEquals(re.Target, ctx.ReturnTarget) && false) { return re.Value; }
        finally { ExitCall(); }
    }

    public void BindParams(ParamList pl, Env env, object?[] args, bool strict, string name, RProc? blk, bool implicitParams = false)
    {
        var v = env.V;
        if (implicitParams) return;
        if (pl.IsSimple && pl.Pre.Count == args.Length && pl.Pre.Count < 4)
        {
            for (var i = 0; i < pl.Pre.Count; i++)
            {
                var p = pl.Pre[i];
                if (p.Destructure != null) Destructure(env, p.Destructure, args[i]); else v[p.Slot] = args[i];
            }
            return;
        }
        var pre = pl.Pre.Count; var post = pl.Post.Count; var opt = pl.Opt.Count;
        // keyword arguments
        RHash? kw = null;
        var wantsKw = pl.Kw.Count > 0 || pl.KwRest != null;
        if (wantsKw && args.Length > 0 && args[^1] is RHash lastH && AllSymbolKeys(lastH) && (args.Length > pre + post + opt || pl.Rest != null || strict == false || true))
        {
            if (args.Length > pre + post || lastH.Count > 0) { kw = lastH; var na = new object?[args.Length - 1]; Array.Copy(args, na, na.Length); args = na; }
        }
        if (!strict)
        {
            if (args.Length == 1 && args[0] is RArray single && (pre + post + opt > 1 || (pl.Rest != null && pre + post + opt > 0) || (pl.Rest != null && pl.Rest.Slot >= 0 && pre + post + opt == 0 && false)))
                args = single.L.ToArray();
            else if (args.Length == 1 && args[0] != null && pre + post + opt > 1 && args[0] is not RArray && FindMethod(ClassOfForDispatch(args[0]), "to_ary") is { } ta)
                args = ((RArray)ta.Call(this, args[0], Array.Empty<object?>(), null)!).L.ToArray();
        }
        else if (args.Length < pre + post || (pl.Rest == null && args.Length > pre + post + opt))
        {
            if (kw != null && args.Length + 1 >= pre + post && args.Length + 1 <= pre + post + opt && false) { }
            throw ArgError($"wrong number of arguments (given {args.Length}, expected {ArityText(pl)})");
        }
        var n = args.Length;
        var avail = Math.Max(0, n - pre - post);
        var optGiven = Math.Min(opt, avail);
        var restCount = Math.Max(0, avail - opt);
        var idx = 0;
        for (var i = 0; i < pre; i++, idx++) AssignParam(env, pl.Pre[i], idx < n ? args[idx] : null);
        for (var i = 0; i < opt; i++)
        {
            var p = pl.Opt[i];
            if (i < optGiven) { v[p.Slot] = args[idx++]; }
            else v[p.Slot] = p.Default!.Eval(env);
        }
        if (pl.Rest != null)
        {
            var rest = new List<object?>();
            for (var i = 0; i < restCount && idx < n; i++) rest.Add(args[idx++]);
            if (pl.Rest.Slot >= 0) v[pl.Rest.Slot] = new RArray(rest);
        }
        else if (!strict) idx = Math.Min(idx + restCount, n);
        for (var i = 0; i < post; i++, idx++) AssignParam(env, pl.Post[i], idx < n ? args[idx] : null);
        if (wantsKw)
        {
            var used = 0;
            foreach (var k in pl.Kw)
            {
                object? val = null; var found = false;
                if (kw != null && kw.TryGet(RSymbol.Get(k.Name), out val)) { found = true; used++; }
                if (!found)
                {
                    if (k.Default == null) throw ArgError($"missing keyword: :{k.Name}");
                    val = k.Default.Eval(env);
                }
                v[k.Slot] = val;
            }
            if (pl.KwRest != null)
            {
                var rest = new RHash();
                if (kw != null) foreach (var p in kw.Pairs()) { if (!(p.Key is RSymbol ks && pl.Kw.Exists(x => x.Name == ks.Name))) rest.Set(p.Key, p.Value); }
                if (pl.KwRest.Slot >= 0) v[pl.KwRest.Slot] = rest;
            }
            else if (kw != null && used < kw.Count && strict)
            {
                foreach (var p in kw.Pairs()) if (!(p.Key is RSymbol ks && pl.Kw.Exists(x => x.Name == ks.Name))) throw ArgError($"unknown keyword: {Inspect(p.Key)}");
            }
        }
        if (pl.BlockParam is { Slot: >= 0 }) v[pl.BlockParam.Slot] = blk;
    }

    private static bool AllSymbolKeys(RHash h) { foreach (var p in h.Pairs()) if (p.Key is not RSymbol) return false; return true; }

    private static string ArityText(ParamList pl)
    {
        var req = pl.Pre.Count + pl.Post.Count;
        if (pl.Rest != null) return req + "+";
        if (pl.Opt.Count > 0) return req + ".." + (req + pl.Opt.Count);
        return req.ToString();
    }

    private void AssignParam(Env env, Param p, object? val)
    {
        if (p.Destructure != null) Destructure(env, p.Destructure, val); else env.V[p.Slot] = val;
    }

    private void Destructure(Env env, Param[] items, object? val)
    {
        var arr = ToAryForMasgn(val).L;
        var restAt = Array.FindIndex(items, x => x.RestSlot >= 0);
        if (restAt < 0)
        {
            for (var i = 0; i < items.Length; i++) AssignParam(env, items[i], i < arr.Count ? arr[i] : null);
            return;
        }
        var post = items.Length - restAt - 1;
        for (var i = 0; i < restAt; i++) AssignParam(env, items[i], i < arr.Count ? arr[i] : null);
        var restEnd = Math.Max(restAt, arr.Count - post);
        if (items[restAt].Slot >= 0) env.V[items[restAt].Slot] = new RArray(arr.GetRange(Math.Min(restAt, arr.Count), Math.Max(0, restEnd - restAt)));
        for (var i = 0; i < post; i++) AssignParam(env, items[restAt + 1 + i], restEnd + i < arr.Count ? arr[restEnd + i] : null);
    }

    // ------------------------------------------------------------------ variables

    private readonly ConditionalWeakTable<object, Dictionary<string, object?>> _extIvars = new();

    public object? GetIvar(object? self, string name)
    {
        if (self is RObject o) return o.Ivars != null && o.Ivars.TryGetValue(name, out var v) ? v : null;
        if (self != null && _extIvars.TryGetValue(self, out var d) && d.TryGetValue(name, out var v2)) return v2;
        return null;
    }

    public void SetIvar(object? self, string name, object? val)
    {
        if (self is RObject o)
        {
            if (o.Frozen) throw MakeError(FrozenErrorClass, $"can't modify frozen {ClassOf(o).Name}: {Inspect(o)}");
            (o.Ivars ??= new Dictionary<string, object?>(StringComparer.Ordinal))[name] = val; return;
        }
        if (self == null || self is bool || self is long || self is double) throw MakeError(FrozenErrorClass, $"can't modify frozen {ClassOf(self).Name}");
        _extIvars.GetOrCreateValue(self)[name] = val;
    }

    public IEnumerable<string> IvarNames(object? self)
    {
        if (self is RObject o) { if (o.Ivars != null) foreach (var k in o.Ivars.Keys) yield return k; }
        else if (self != null && _extIvars.TryGetValue(self, out var d)) foreach (var k in d.Keys) yield return k;
    }

    public object? GetGlobal(string name)
    {
        if (_gAlias.TryGetValue(name, out var a)) name = a;
        if (name.Length == 2 && name[1] >= '1' && name[1] <= '9') return MatchGroup(name[1] - '0');
        if (name == "$~") return LastMatch;
        if (name == "$`" && LastMatch?.Data is MatchInfo pm) return new RString(pm.Input.Substring(0, pm.M.Index));
        if (name == "$'" && LastMatch?.Data is MatchInfo qm) return new RString(qm.Input.Substring(qm.M.Index + qm.M.Length));
        return Globals.TryGetValue(name, out var v) ? v : null;
    }
    public bool HasGlobal(string name) => Globals.ContainsKey(_gAlias.TryGetValue(name, out var a) ? a : name);
    public void SetGlobal(string name, object? v)
    {
        if (_gAlias.TryGetValue(name, out var a)) name = a;
        if (name == "$~") { LastMatch = v as RObject; return; }
        Globals[name] = v;
    }
    public void AliasGlobal(string n, string o) { _gAlias[n] = o; }

    private RClass CVarHolder(Ctx c)
    {
        var k = c.Cref;
        if (k.IsSingleton && k.Attached is RClass ac) k = ac;
        else if (k.IsSingleton) k = RealClass(k);
        if (k == ObjectClass && c.Self != MainObject && c.Self is not RClass) k = ClassOf(c.Self);
        return k;
    }

    public bool HasCVar(Ctx c, string name) { var h = CVarHolder(c); foreach (var k in h.Mro()) if (k.ClassVars.ContainsKey(name)) return true; return false; }
    public object? GetCVar(Ctx c, string name)
    {
        var h = CVarHolder(c);
        foreach (var k in h.Mro()) if (k.ClassVars.TryGetValue(name, out var v)) return v;
        throw MakeError(NameErrorClass, $"uninitialized class variable {name} in {h.Name}");
    }
    public void SetCVar(Ctx c, string name, object? v)
    {
        var h = CVarHolder(c);
        foreach (var k in h.Mro()) if (k.ClassVars.ContainsKey(name)) { k.ClassVars[name] = v; return; }
        h.ClassVars[name] = v;
    }

    // ------------------------------------------------------------------ constants

    public bool TryLookupConst(LexScope? lex, string name, out object? value)
    {
        for (var l = lex; l != null; l = l.Parent)
        {
            if (l.Mod.Consts.TryGetValue(name, out value)) return true;
        }
        if (lex != null)
        {
            foreach (var k in lex.Mod.Mro()) if (k.Consts.TryGetValue(name, out value)) return true;
        }
        if (ObjectClass.Consts.TryGetValue(name, out value)) return true;
        value = null; return false;
    }

    public bool TryLookupConstNoObjectFallbackLexical(LexScope? lex, string name, out object? value)
    {
        for (var l = lex; l != null; l = l.Parent) if (l.Mod.Consts.TryGetValue(name, out value)) return true;
        value = null; return false;
    }

    public object? LookupConst(LexScope lex, string name)
    {
        if (TryLookupConst(lex, name, out var v)) return v;
        var cm = FindMethod(SingletonOf(lex.Mod), "const_missing");
        if (cm != null && cm is not NativeMethod) return cm.Call(this, lex.Mod, new object?[] { RSymbol.Get(name) }, null);
        throw MakeError(NameErrorClass, $"uninitialized constant {(lex.Mod == ObjectClass ? "" : lex.Mod.Name + "::")}{name}", RSymbol.Get(name));
    }

    public object? LookupConstIn(RClass c, string name, bool inherit)
    {
        foreach (var k in inherit ? c.Mro() : new List<RClass> { c })
            if (k.Consts.TryGetValue(name, out var v)) return v;
        if (c.IsModule || true) { if (ObjectClass.Consts.TryGetValue(name, out var ov) && c == ObjectClass) return ov; }
        var cm = FindMethod(SingletonOf(c), "const_missing");
        if (cm != null && cm is not NativeMethod) return cm.Call(this, c, new object?[] { RSymbol.Get(name) }, null);
        throw MakeError(NameErrorClass, $"uninitialized constant {(c == ObjectClass ? "" : c.Name + "::")}{name}", RSymbol.Get(name));
    }

    public void SetConst(RClass target, string name, object? v)
    {
        target.Consts[name] = v; ConstVersion++;
        if (v is RClass c && c.Name == null) c.Name = target == ObjectClass ? name : target.Name + "::" + name;
    }

    // ------------------------------------------------------------------ errors

    public RObject MakeException(RClass cls, string msg)
    {
        var e = new RObject(cls) { Data = new ExcData { Message = new RString(msg) } };
        return e;
    }

    public RubyError MakeError(RClass cls, string msg, object? extra = null)
    {
        var e = MakeException(cls, msg);
        ((ExcData)e.Data!).Line = Line; ((ExcData)e.Data!).File = File;
        if (extra != null) e.SetIvar("@name", extra);
        return new RubyError(e);
    }

    public RubyError ArgError(string m) => MakeError(ArgumentErrorClass, m);
    public RubyError TypeError(string m) => MakeError(TypeErrorClass, m);
    public RubyError RuntimeError(string m) => MakeError(RuntimeErrorClass, m);
    public RubyError NameErr(string m) => MakeError(NameErrorClass, m);
    public RubyError IndexError(string m) => MakeError(IndexErrorClass, m);
    public RubyError FrozenError(object? o) => MakeError(FrozenErrorClass, $"can't modify frozen {ClassOf(o).Name}: {Inspect(o)}");

    public static string DescribeError(RObject exc)
    {
        var d = exc.Data as ExcData;
        var msg = d?.Message is RString s ? s.Value : d?.Message?.ToString() ?? "";
        return $"{exc.Class.Name}: {msg}";
    }

    public sealed class ExcData { public object? Message; public RArray? Backtrace; public object? Cause; public int Line; public string? File; }

    // ------------------------------------------------------------------ conversions & helpers

    public string ToStr(object? v)
    {
        switch (v)
        {
            case RString s: return s.Value;
            case null: return "";
            case long l: return l.ToString(System.Globalization.CultureInfo.InvariantCulture);
            case RSymbol sym: return sym.Name;
            case double d: return FloatToS(d);
        }
        var r = Send(v, "to_s");
        return r is RString rs ? rs.Value : AnyToS(v);
    }

    public string AnyToS(object? v) => v is RObject o ? $"#<{ClassOf(o).Name}>" : (v?.ToString() ?? "");

    private readonly List<object> _inspecting = new();
    public string Inspect(object? v)
    {
        switch (v)
        {
            case null: return "nil";
            case bool b: return b ? "true" : "false";
            case RArray or RHash:
            {
                foreach (var x in _inspecting) if (ReferenceEquals(x, v)) return v is RArray ? "[...]" : "{...}";
                _inspecting.Add(v);
                try { return InspectCollection(v); } finally { _inspecting.RemoveAt(_inspecting.Count - 1); }
            }
        }
        var r = Send(v, "inspect");
        return r is RString s ? s.Value : AnyToS(v);
    }

    private string InspectCollection(object v)
    {
        if (v is RArray a)
        {
            var sb = new System.Text.StringBuilder("[");
            for (var i = 0; i < a.L.Count; i++) { if (i > 0) sb.Append(", "); sb.Append(Inspect(a.L[i])); }
            return sb.Append(']').ToString();
        }
        var h = (RHash)v; var sb2 = new System.Text.StringBuilder("{"); var first = true;
        foreach (var p in h.Pairs()) { if (!first) sb2.Append(", "); first = false; sb2.Append(Inspect(p.Key)).Append("=>").Append(Inspect(p.Value)); }
        return sb2.Append('}').ToString();
    }

    public RString Str(string s) => new RString(s);

    public bool Equal(object? a, object? b)
    {
        if (ReferenceEquals(a, b)) { if (a is double d && double.IsNaN(d)) return false; return true; }
        switch (a)
        {
            case null: return b == null;
            case long la: if (b is long lb) return la == lb; if (b is double db) return la == db; break;
            case double da: if (b is double db2) return da == db2; if (b is long lb2) return da == lb2; break;
            case RString sa: if (b is RString sb) return sa.Value == sb.Value; if (b is RObject) break; return false;
            case RSymbol: return false;
            case bool ba: return b is bool bb && ba == bb;
        }
        return Truthy(Send(a, "==", b));
    }

    public bool CaseEq(object? pattern, object? v)
    {
        switch (pattern)
        {
            case long or double or RString or RSymbol or null or bool: return Equal(pattern, v);
            case RClass c when !(FindMethod(SingletonOf(c), "===") is { } m && m is not NativeMethod): return IsKindOf(v, c);
        }
        return Truthy(Send(pattern, "===", v));
    }

    public RArray SplatToArray(object? v)
    {
        switch (v)
        {
            case RArray a: return new RArray(new List<object?>(a.L));
            case null: return new RArray();
            case RHash h: { var l = new List<object?>(); foreach (var p in h.Pairs()) l.Add(new RArray(new[] { p.Key, p.Value })); return new RArray(l); }
        }
        if (FindMethod(ClassOfForDispatch(v), "to_a") is { } m && v is not RString) { var r = m.Call(this, v, Array.Empty<object?>(), null); if (r is RArray ra) return ra; }
        return new RArray(new object?[] { v });
    }

    public RArray ToAryForMasgn(object? v)
    {
        if (v is RArray a) return a;
        if (v == null) return new RArray(new object?[] { null });
        if (v is RObject o && FindMethod(ClassOfForDispatch(v), "to_ary") is { } m) { if (m.Call(this, v, Array.Empty<object?>(), null) is RArray ra) return ra; }
        return new RArray(new object?[] { v });
    }

    public object? Binop(string op, object? a, object? b)
    {
        if (a is long x && b is long y)
        {
            switch (op)
            {
                case "+": { var r = x + y; if (((x ^ r) & (y ^ r)) < 0) return (BigInteger)x + y; return r; }
                case "-": { var r = x - y; if (((x ^ y) & (x ^ r)) < 0) return (BigInteger)x - y; return r; }
                case "*": { try { return checked(x * y); } catch (OverflowException) { return (BigInteger)x * y; } }
            }
        }
        else if (a is double da && b is double db)
        {
            switch (op) { case "+": return da + db; case "-": return da - db; case "*": return da * db; case "/": return da / db; }
        }
        return Send(a, op, b);
    }

    // equality for hash keys
    public bool KeyEql(object? a, object? b)
    {
        if (ReferenceEquals(a, b)) return true;
        switch (a)
        {
            case long la: return b is long lb && la == lb;
            case double da: return b is double db && (da == db || (double.IsNaN(da) && double.IsNaN(db)));
            case RString sa: return b is RString sb && sa.Value == sb.Value;
            case RSymbol: return false;
            case bool ba: return b is bool bb && ba == bb;
            case BigInteger bi: return b is BigInteger bj && bi == bj;
            case RArray aa:
            {
                if (b is not RArray ab || aa.Count != ab.Count) return false;
                EnterCall();
                try { for (var i = 0; i < aa.Count; i++) if (!KeyEql(aa[i], ab[i])) return false; }
                finally { ExitCall(); }
                return true;
            }
            case RHash ha: return b is RHash hb && Equal(ha, hb);
            case RRange ra: return b is RRange rb && KeyEql(ra.Begin, rb.Begin) && KeyEql(ra.End, rb.End) && ra.Exclusive == rb.Exclusive;
            case RObject { Data: TimeData tda }: return b is RObject { Data: TimeData tdb } && tda.Utc == tdb.Utc;
            case RObject { Data: RHash } when SetClass != null: return b is RObject { Data: RHash } && Equal(a, b);
            case RObject o:
            {
                var m = FindMethod(ClassOfForDispatch(o), "eql?");
                if (m != null && m is not NativeMethod) return Truthy(m.Call(this, a, new[] { b }, null));
                if (o.Class.Data is "struct" || (o.Data is StructData sd1 && b is RObject ob && ob.Data is StructData sd2 && ReferenceEquals(o.Class, ob.Class))) { if (b is RObject ob2 && ob2.Data is StructData s2 && o.Data is StructData s1 && ReferenceEquals(o.Class, ob2.Class)) { for (var i = 0; i < s1.Values.Length; i++) if (!KeyEql(s1.Values[i], s2.Values[i])) return false; return true; } }
                return false;
            }
        }
        return false;
    }

    public int KeyHash(object? o)
    {
        switch (o)
        {
            case null: return 0;
            case long l: return l.GetHashCode();
            case double d: return d.GetHashCode();
            case RString s: return s.Value.GetHashCode();
            case RSymbol sym: return RuntimeHelpers.GetHashCode(sym);
            case bool b: return b ? 1 : 2;
            case BigInteger bi: return bi.GetHashCode();
            case RArray a: { EnterCall(); try { var h = new HashCode(); foreach (var x in a.L) h.Add(KeyHash(x)); return h.ToHashCode(); } finally { ExitCall(); } }
            case RHash rh: { EnterCall(); try { var sum = rh.Count; foreach (var pr in rh.Pairs()) sum += KeyHash(pr.Key) * 31 ^ KeyHash(pr.Value); return sum; } finally { ExitCall(); } }
            case RRange rr: return HashCode.Combine(KeyHash(rr.Begin), KeyHash(rr.End), rr.Exclusive);
            case RRegexp rx: return rx.Source.GetHashCode();
            case RObject { Data: TimeData td }: return td.Utc.GetHashCode();
            case RObject { Data: RHash sh } when SetClass != null: return KeyHash(sh);
            case RObject ro:
            {
                var m = FindMethod(ClassOfForDispatch(ro), "hash");
                if (m != null && m is not NativeMethod) { var r = m.Call(this, o, Array.Empty<object?>(), null); return r is long rl ? rl.GetHashCode() : 0; }
                if (ro.Data is StructData sd) { var h = new HashCode(); foreach (var x in sd.Values) h.Add(KeyHash(x)); return h.ToHashCode(); }
                return RuntimeHelpers.GetHashCode(ro);
            }
        }
        return RuntimeHelpers.GetHashCode(o);
    }

    public sealed class StructData { public object?[] Values = Array.Empty<object?>(); }

    public static string FloatToS(double d)
    {
        if (double.IsNaN(d)) return "NaN";
        if (double.IsPositiveInfinity(d)) return "Infinity";
        if (double.IsNegativeInfinity(d)) return "-Infinity";
        if (d == 0) return 1 / d < 0 ? "-0.0" : "0.0";
        var r = d.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        // normalise to Ruby's notation
        string mant; int exp = 0;
        var neg = r.StartsWith('-'); if (neg) r = r.Substring(1);
        var ei = r.IndexOfAny(new[] { 'E', 'e' });
        string digits; int pointPos;
        if (ei >= 0) { mant = r.Substring(0, ei); exp = int.Parse(r.Substring(ei + 1), System.Globalization.CultureInfo.InvariantCulture); } else mant = r;
        var dot = mant.IndexOf('.');
        digits = dot >= 0 ? mant.Remove(dot, 1) : mant;
        pointPos = (dot >= 0 ? dot : mant.Length) + exp;
        var trimmedLead = digits.TrimStart('0'); pointPos -= digits.Length - trimmedLead.Length; digits = trimmedLead.TrimEnd('0');
        if (digits.Length == 0) digits = "0";
        var sb = new StringBuilder(); if (neg) sb.Append('-');
        // decimal exponent of first digit
        var e10 = pointPos - 1;
        if (e10 < -4 || e10 >= 15)
        {
            sb.Append(digits[0]).Append('.').Append(digits.Length > 1 ? digits.Substring(1) : "0");
            sb.Append('e').Append(e10 < 0 ? '-' : '+').Append(Math.Abs(e10).ToString("00"));
        }
        else if (pointPos <= 0) { sb.Append("0.").Append(new string('0', -pointPos)).Append(digits); }
        else if (pointPos >= digits.Length) { sb.Append(digits).Append(new string('0', pointPos - digits.Length)).Append(".0"); }
        else { sb.Append(digits, 0, pointPos).Append('.').Append(digits, pointPos, digits.Length - pointPos); }
        return sb.ToString();
    }
}
