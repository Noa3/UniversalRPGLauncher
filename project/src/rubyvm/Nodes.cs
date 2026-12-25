using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace UniversalRPG.RubyVm;

public enum Sig { None, Next, Break, Return, Redo, Retry }

public sealed class LexScope
{
    public readonly RClass Mod; public readonly LexScope? Parent;
    public LexScope(RClass m, LexScope? p) { Mod = m; Parent = p; }
}

/// <summary>Per-method-activation context shared by all blocks created in it.</summary>
public sealed class Ctx
{
    public Interp It = null!;
    public object? Self;
    public RClass Cref = null!;
    public LexScope Lex = null!;
    public UserMethod? Method;
    public string? MethodName;
    public RClass? MethodOwner;
    public object?[] Args = Array.Empty<object?>();
    public RProc? Block;
    public Visibility DefVis = Visibility.Public;
    public bool ModuleFunction;
    public Ctx ReturnTarget = null!;
    public int Line;
    public Ctx Clone() { var c = (Ctx)MemberwiseClone(); return c; }
}

public sealed class Env
{
    public object?[] V;
    public Env? Up;
    public Ctx C;
    public Env(int n, Env? up, Ctx c) { V = n == 0 ? Array.Empty<object?>() : new object?[n]; Up = up; C = c; }
}

public abstract class Node
{
    public int Line;
    public abstract object? Eval(Env e);
    public virtual string? DefinedKind(Env e) => "expression";
}

public sealed class Lit : Node
{
    public readonly object? V; public Lit(object? v) { V = v; }
    public override object? Eval(Env e) => V;
    public override string? DefinedKind(Env e) => V == null ? "nil" : V is bool b ? (b ? "true" : "false") : "expression";
}

public sealed class SelfNode : Node
{
    public override object? Eval(Env e) => e.C.Self;
    public override string? DefinedKind(Env e) => "self";
}

public sealed class StrNode : Node
{
    public readonly string S; public StrNode(string s) { S = s; }
    public override object? Eval(Env e) => new RString(S);
}

public sealed class DStrNode : Node
{
    public readonly object[] Parts; // string | Node
    public DStrNode(object[] p) { Parts = p; }
    public override object? Eval(Env e)
    {
        var sb = new StringBuilder();
        foreach (var p in Parts)
        {
            if (p is string s) sb.Append(s);
            else sb.Append(e.C.It.ToStr(((Node)p).Eval(e)));
        }
        return new RString(sb.ToString());
    }
}

public sealed class DSymNode : Node
{
    public readonly DStrNode Str; public DSymNode(DStrNode s) { Str = s; }
    public override object? Eval(Env e) => RSymbol.Get(((RString)Str.Eval(e)!).Value);
}

public sealed class RegexNode : Node
{
    public readonly object[] Parts; public readonly string Flags; private object? _cached;
    public RegexNode(object[] p, string flags) { Parts = p; Flags = flags; }
    public override object? Eval(Env e)
    {
        if (_cached != null) return _cached;
        var sb = new StringBuilder(); var dynamic = false;
        foreach (var p in Parts)
        {
            if (p is string s) sb.Append(s);
            else
            {
                dynamic = true;
                var v = ((Node)p).Eval(e);
                if (v is RRegexp rr) sb.Append(rr.ToSource()); else sb.Append(e.C.It.ToStr(v));
            }
        }
        var r = e.C.It.MakeRegexp(sb.ToString(), Flags);
        if (!dynamic || Flags.Contains('o')) _cached = r;
        return r;
    }
}

public sealed class SplatNode : Node
{
    public readonly Node Inner; public SplatNode(Node n) { Inner = n; }
    public override object? Eval(Env e) => e.C.It.SplatToArray(Inner.Eval(e));
}

public sealed class DoubleSplat : Node
{
    public readonly Node Inner; public DoubleSplat(Node n) { Inner = n; }
    public override object? Eval(Env e) => Inner.Eval(e);
}

public sealed class BlockPass : Node
{
    public readonly Node? Inner; public BlockPass(Node? n) { Inner = n; }
    public override object? Eval(Env e) => Inner?.Eval(e);
}

public sealed class ArrayNode : Node
{
    public readonly Node[] Elems; public ArrayNode(Node[] n) { Elems = n; }
    public override object? Eval(Env e)
    {
        var l = new List<object?>(Elems.Length);
        foreach (var n in Elems)
        {
            if (n is SplatNode) l.AddRange(((RArray)n.Eval(e)!).L);
            else l.Add(n.Eval(e));
        }
        return new RArray(l);
    }
}

public sealed class HashNode : Node
{
    public readonly (Node? K, Node V)[] Pairs; public bool IsBraceless;
    public HashNode((Node? K, Node V)[] p) { Pairs = p; }
    public override object? Eval(Env e)
    {
        var h = new RHash();
        foreach (var (k, v) in Pairs)
        {
            if (k == null)
            {
                var o = v.Eval(e);
                if (o is RHash oh) foreach (var p in oh.Pairs()) h.Set(p.Key, p.Value);
                else if (o != null) throw e.C.It.TypeError("no implicit conversion into Hash");
            }
            else h.Set(k.Eval(e), v.Eval(e));
        }
        return h;
    }
}

public sealed class RangeNode : Node
{
    public readonly Node? B, E; public readonly bool Excl;
    public RangeNode(Node? b, Node? en, bool x) { B = b; E = en; Excl = x; }
    public override object? Eval(Env e) => new RRange(B?.Eval(e), E?.Eval(e), Excl);
}

public sealed class LVar : Node
{
    public readonly int Depth, Idx; public readonly string Name;
    public LVar(string n, int d, int i) { Name = n; Depth = d; Idx = i; }
    public override object? Eval(Env e)
    {
        for (var d = Depth; d > 0; d--) e = e.Up!;
        return e.V[Idx];
    }
    public override string? DefinedKind(Env e) => "local-variable";
}

public sealed class LAsgn : Node
{
    public readonly int Depth, Idx; public readonly Node Val; public readonly string Name;
    public LAsgn(string n, int d, int i, Node v) { Name = n; Depth = d; Idx = i; Val = v; }
    public override object? Eval(Env e)
    {
        var v = Val.Eval(e);
        var t = e; for (var d = Depth; d > 0; d--) t = t.Up!;
        t.V[Idx] = v; return v;
    }
    public override string? DefinedKind(Env e) => "assignment";
}

public sealed class IVarNode : Node
{
    public readonly string Name; public IVarNode(string n) { Name = n; }
    public override object? Eval(Env e) => e.C.It.GetIvar(e.C.Self, Name);
    public override string? DefinedKind(Env e) => e.C.Self is RObject o && o.Ivars != null && o.Ivars.ContainsKey(Name) ? "instance-variable" : null;
}

public sealed class IAsgn : Node
{
    public readonly string Name; public readonly Node Val;
    public IAsgn(string n, Node v) { Name = n; Val = v; }
    public override object? Eval(Env e) { var v = Val.Eval(e); e.C.It.SetIvar(e.C.Self, Name, v); return v; }
    public override string? DefinedKind(Env e) => "assignment";
}

public sealed class GVarNode : Node
{
    public readonly string Name; public GVarNode(string n) { Name = n; }
    public override object? Eval(Env e) => e.C.It.GetGlobal(Name);
    public override string? DefinedKind(Env e) => e.C.It.HasGlobal(Name) ? "global-variable" : null;
}

public sealed class GAsgn : Node
{
    public readonly string Name; public readonly Node Val;
    public GAsgn(string n, Node v) { Name = n; Val = v; }
    public override object? Eval(Env e) { var v = Val.Eval(e); e.C.It.SetGlobal(Name, v); return v; }
    public override string? DefinedKind(Env e) => "assignment";
}

public sealed class CVarNode : Node
{
    public readonly string Name; public CVarNode(string n) { Name = n; }
    public override object? Eval(Env e) => e.C.It.GetCVar(e.C, Name);
    public override string? DefinedKind(Env e) => e.C.It.HasCVar(e.C, Name) ? "class variable" : null;
}

public sealed class CAsgn : Node
{
    public readonly string Name; public readonly Node Val;
    public CAsgn(string n, Node v) { Name = n; Val = v; }
    public override object? Eval(Env e) { var v = Val.Eval(e); e.C.It.SetCVar(e.C, Name, v); return v; }
    public override string? DefinedKind(Env e) => "assignment";
}

public sealed class ConstNode : Node
{
    public readonly string Name; private object? _cache; private int _ver = -1; private LexScope? _lex;
    public ConstNode(string n) { Name = n; }
    public override object? Eval(Env e)
    {
        if (_ver == Interp.ConstVersion && ReferenceEquals(_lex, e.C.Lex)) return _cache;
        var v = e.C.It.LookupConst(e.C.Lex, Name);
        _cache = v; _ver = Interp.ConstVersion; _lex = e.C.Lex; return v;
    }
    public override string? DefinedKind(Env e) => e.C.It.TryLookupConst(e.C.Lex, Name, out _) ? "constant" : null;
}

public sealed class ScopedConst : Node
{
    public readonly Node? Scope; public readonly string Name;
    public ScopedConst(Node? s, string n) { Scope = s; Name = n; }
    public override object? Eval(Env e)
    {
        if (Scope == null) return e.C.It.LookupConstIn(e.C.It.ObjectClass, Name, true);
        var s = Scope.Eval(e);
        if (s is not RClass c) throw e.C.It.TypeError(e.C.It.Inspect(s) + " is not a class/module");
        return e.C.It.LookupConstIn(c, Name, true);
    }
    public override string? DefinedKind(Env e)
    {
        try { var s = Scope?.Eval(e); if (s is RClass c) return c.Consts.ContainsKey(Name) ? "constant" : null; return null; } catch (RubyError) { return null; }
    }
}

public sealed class ConstAsgn : Node
{
    public readonly Node? Scope; public readonly string Name; public readonly Node Val;
    public ConstAsgn(Node? s, string n, Node v) { Scope = s; Name = n; Val = v; }
    public override object? Eval(Env e)
    {
        var target = Scope == null ? e.C.Lex.Mod : (RClass)Scope.Eval(e)!;
        var v = Val.Eval(e);
        e.C.It.SetConst(target, Name, v);
        return v;
    }
}

public sealed class Seq : Node
{
    public readonly Node[] Body; public Seq(Node[] b) { Body = b; }
    public override object? Eval(Env e)
    {
        object? r = null; var it = e.C.It;
        foreach (var n in Body)
        {
            r = n.Eval(e);
            if (it.Signal != Sig.None) return r;
        }
        return r;
    }
}

public sealed class AndNode : Node
{
    public readonly Node A, B; public AndNode(Node a, Node b) { A = a; B = b; }
    public override object? Eval(Env e) { var a = A.Eval(e); if (!Interp.Truthy(a) || e.C.It.Signal != Sig.None) return a; return B.Eval(e); }
}
public sealed class OrNode : Node
{
    public readonly Node A, B; public OrNode(Node a, Node b) { A = a; B = b; }
    public override object? Eval(Env e) { var a = A.Eval(e); if (Interp.Truthy(a) || e.C.It.Signal != Sig.None) return a; return B.Eval(e); }
}
public sealed class NotNode : Node
{
    public readonly Node A; public NotNode(Node a) { A = a; }
    public override object? Eval(Env e)
    {
        var v = A.Eval(e);
        if (v is RObject o && !(v is RClass) && e.C.It.FindMethod(e.C.It.ClassOfForDispatch(v), "!") is { } m && m is not NativeMethod) return m.Call(e.C.It, v, Array.Empty<object?>(), null);
        return !Interp.Truthy(v);
    }
}

public sealed class IfNode : Node
{
    public readonly Node Cond; public readonly Node? Then, Else;
    public IfNode(Node c, Node? t, Node? el) { Cond = c; Then = t; Else = el; }
    public override object? Eval(Env e)
    {
        var c = Cond.Eval(e);
        if (e.C.It.Signal != Sig.None) return c;
        return Interp.Truthy(c) ? Then?.Eval(e) : Else?.Eval(e);
    }
}

public sealed class WhileNode : Node
{
    public readonly Node Cond; public readonly Node? Body; public readonly bool Until, DoWhile;
    public WhileNode(Node c, Node? b, bool until, bool doWhile) { Cond = c; Body = b; Until = until; DoWhile = doWhile; }
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        var first = DoWhile;
        while (true)
        {
            if (!first)
            {
                var c = Cond.Eval(e);
                if (it.Signal != Sig.None) return null;
                if (Interp.Truthy(c) == Until) break;
            }
            first = false;
            it.Tick();
            Body?.Eval(e);
            if (it.Signal != Sig.None)
            {
                if (it.Signal == Sig.Break) { it.Signal = Sig.None; var v = it.SigVal; it.SigVal = null; return v; }
                if (it.Signal == Sig.Next) { it.Signal = Sig.None; it.SigVal = null; continue; }
                return null;
            }
        }
        return null;
    }
}

public sealed class ForNode : Node
{
    public readonly Node Target; public readonly Node Iter; public readonly Node? Body; public readonly Func<Env, object?, object?> Assign;
    public ForNode(Node target, Node iter, Node? body, Func<Env, object?, object?> assign) { Target = target; Iter = iter; Body = body; Assign = assign; }
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        var coll = Iter.Eval(e);
        object? result = coll;
        var proc = new RProc
        {
            Native = (i, self, args, blk) =>
            {
                Assign(e, args.Length == 1 ? args[0] : new RArray(args));
                Body?.Eval(e);
                if (i.Signal != Sig.None)
                {
                    if (i.Signal == Sig.Break) { i.Signal = Sig.None; var v = i.SigVal; i.SigVal = null; throw new BreakException(null, v); }
                    if (i.Signal == Sig.Next) { i.Signal = Sig.None; i.SigVal = null; }
                }
                return null;
            },
            NativeArity = -1,
        };
        try { it.Send(coll, "each", Array.Empty<object?>(), proc); }
        catch (BreakException b) when (b.Tag == null) { return b.Value; }
        return result;
    }
}

public sealed class CaseNode : Node
{
    public readonly Node? Subject; public readonly (Node[] Conds, Node? Body)[] Whens; public readonly Node? Else;
    public CaseNode(Node? s, (Node[], Node?)[] w, Node? el) { Subject = s; Whens = w; Else = el; }
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        if (Subject == null)
        {
            foreach (var (conds, body) in Whens)
                foreach (var c in conds) if (Interp.Truthy(c.Eval(e))) return body?.Eval(e);
            return Else?.Eval(e);
        }
        var v = Subject.Eval(e);
        foreach (var (conds, body) in Whens)
        {
            foreach (var c in conds)
            {
                if (c is SplatNode sp)
                {
                    foreach (var x in ((RArray)sp.Eval(e)!).L) if (it.CaseEq(x, v)) return body?.Eval(e);
                }
                else if (it.CaseEq(c.Eval(e), v)) return body?.Eval(e);
            }
        }
        return Else?.Eval(e);
    }
}

public sealed class ReturnNode : Node
{
    public readonly Node? Val; public ReturnNode(Node? v) { Val = v; }
    public override object? Eval(Env e)
    {
        var v = Val?.Eval(e); var it = e.C.It;
        if (it.Signal != Sig.None) return v;
        it.SigVal = v; it.Signal = Sig.Return; return v;
    }
}
public sealed class BreakNode : Node
{
    public readonly Node? Val; public BreakNode(Node? v) { Val = v; }
    public override object? Eval(Env e) { var v = Val?.Eval(e); var it = e.C.It; it.SigVal = v; it.Signal = Sig.Break; return v; }
}
public sealed class NextNode : Node
{
    public readonly Node? Val; public NextNode(Node? v) { Val = v; }
    public override object? Eval(Env e) { var v = Val?.Eval(e); var it = e.C.It; it.SigVal = v; it.Signal = Sig.Next; return v; }
}
public sealed class RedoNode : Node { public override object? Eval(Env e) { e.C.It.Signal = Sig.Redo; return null; } }
public sealed class RetryNode : Node { public override object? Eval(Env e) { e.C.It.Signal = Sig.Retry; return null; } }

public sealed class RescueClause
{
    public Node[] Classes = Array.Empty<Node>();
    public Func<Env, object?, object?>? Assign;
    public Node? Body;
}

public sealed class BeginNode : Node
{
    public bool PlainBegin;
    public Node? Body; public RescueClause[] Rescues = Array.Empty<RescueClause>(); public Node? ElseBody, Ensure;
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        object? result = null;
        try
        {
            while (true)
            {
                try
                {
                    result = Body?.Eval(e);
                    if (it.Signal == Sig.None && ElseBody != null) result = ElseBody.Eval(e);
                    return result;
                }
                catch (RubyError err) when (Rescues.Length > 0)
                {
                    var clause = Match(e, err.Exc);
                    if (clause == null) throw;
                    var saved = it.CurrentException; it.CurrentException = err.Exc;
                    it.SetGlobal("$!", err.Exc);
                    try
                    {
                        clause.Assign?.Invoke(e, err.Exc);
                        result = clause.Body?.Eval(e);
                    }
                    finally { it.CurrentException = saved; }
                    if (it.Signal == Sig.Retry) { it.Signal = Sig.None; continue; }
                    return result;
                }
                catch (VmLimitException) { throw; }
                catch (StackGuardException sg) when (Rescues.Length > 0)
                {
                    var exc = it.MakeException(it.SystemStackErrorClass, "stack level too deep");
                    var clause = Match(e, exc);
                    if (clause == null) throw;
                    clause.Assign?.Invoke(e, exc);
                    result = clause.Body?.Eval(e);
                    _ = sg;
                    return result;
                }
            }
        }
        finally
        {
            if (Ensure != null)
            {
                var sig = it.Signal; var sv = it.SigVal; it.Signal = Sig.None;
                Ensure.Eval(e);
                if (it.Signal == Sig.None) { it.Signal = sig; it.SigVal = sv; }
            }
        }
    }

    private RescueClause? Match(Env e, RObject exc)
    {
        var it = e.C.It;
        foreach (var r in Rescues)
        {
            if (r.Classes.Length == 0) { if (exc.Class.IsSubclassOf(it.StandardErrorClass)) return r; continue; }
            foreach (var cn in r.Classes)
            {
                if (cn is SplatNode sp) { foreach (var k in ((RArray)sp.Eval(e)!).L) if (it.CaseEq(k, exc)) return r; }
                else if (it.CaseEq(cn.Eval(e), exc)) return r;
            }
        }
        return null;
    }
}

public sealed class RescueMod : Node
{
    public readonly Node Body, Rescue; public RescueMod(Node b, Node r) { Body = b; Rescue = r; }
    public override object? Eval(Env e)
    {
        try { return Body.Eval(e); }
        catch (RubyError err) when (err.Exc.Class.IsSubclassOf(e.C.It.StandardErrorClass)) { e.C.It.SetGlobal("$!", err.Exc); return Rescue.Eval(e); }
    }
}

public sealed class DefinedNode : Node
{
    public readonly Node Inner; public DefinedNode(Node n) { Inner = n; }
    public override object? Eval(Env e)
    {
        string? k;
        try { k = Inner.DefinedKind(e); } catch (RubyError) { k = null; }
        return k == null ? null : new RString(k);
    }
}

// ---------------------------------------------------------------- parameters & blocks

public sealed class Param
{
    public string Name = "";
    public int Slot;
    public Node? Default;
    public Param[]? Destructure; // for |(a, b), c|
    public int RestSlot = -1;
}

public sealed class ParamList
{
    public List<Param> Pre = new();
    public List<Param> Opt = new();
    public Param? Rest;            // Name may be "" for bare *
    public List<Param> Post = new();
    public List<Param> Kw = new(); // Default==null => required keyword
    public Param? KwRest;
    public Param? BlockParam;
    public bool HasRestMarker;
    public int Required => Pre.Count + Post.Count;
    public int ArityValue(bool lambda)
    {
        var req = Required;
        if (Rest != null || (Opt.Count > 0 && lambda) || (!lambda && Opt.Count > 0)) return -(req + 1);
        var kwReq = false; foreach (var k in Kw) if (k.Default == null) kwReq = true;
        if (kwReq && req == 0) return 1;
        return req;
    }
    public bool IsSimple => Opt.Count == 0 && Rest == null && Post.Count == 0 && Kw.Count == 0 && KwRest == null && BlockParam == null;
}

public sealed class BlockNode : Node
{
    public ParamList Params = new();
    public Node? Body;
    public int NumVars;
    public bool IsLambdaLiteral;
    public bool HasExplicitParams;
    public int Arity(bool lambda) => HasExplicitParams ? Params.ArityValue(lambda) : (lambda ? 0 : 0);
    public override object? Eval(Env e) => throw new InvalidOperationException();
}

public sealed class LambdaNode : Node
{
    public readonly BlockNode Block; public LambdaNode(BlockNode b) { Block = b; }
    public override object? Eval(Env e) => new RProc { Node = Block, Env = e, Self = e.C.Self, IsLambda = true };
}

// ---------------------------------------------------------------- calls

public sealed class CallNode : Node
{
    public Node? Recv;
    public string Name = "";
    public Node[] Args = Array.Empty<Node>();
    public BlockNode? Block;
    public Node? BlockArg;
    public bool SafeNav;
    public bool HasSplat;
    public bool IsVCall;       // bare identifier: could be a local-less method call
    public bool SelfRecv;      // receiver is literally `self`
    public bool IsAttrAsgn;
    // inline cache
    private RClass? _cc; private int _cv = -1; private RMethod? _cm;

    public override object? Eval(Env e)
    {
        var it = e.C.It;
        object? recv;
        if (Recv == null) recv = e.C.Self;
        else
        {
            recv = Recv.Eval(e);
            if (it.Signal != Sig.None) return null;
            if (SafeNav && recv == null) return null;
        }
        object?[] args;
        if (Args.Length == 0) args = Array.Empty<object?>();
        else if (!HasSplat && Args.Length == 1 && Args[0] is not HashNode { IsBraceless: true }) args = new[] { Args[0].Eval(e) };
        else args = EvalArgs(e);
        if (it.Signal != Sig.None) return null;
        RProc? blk = null;
        if (Block != null) blk = new RProc { Node = Block, Env = e, Self = e.C.Self };
        else if (BlockArg != null) blk = it.ToProc(BlockArg.Eval(e));
        it.Line = Line;
        if (Block == null)
            return Dispatch(it, e, recv, args, blk);
        try { return Dispatch(it, e, recv, args, blk); }
        catch (BreakException b) when (ReferenceEquals(b.Tag, blk!.Tag)) { return b.Value; }
    }

    private object? Dispatch(Interp it, Env e, object? recv, object?[] args, RProc? blk)
    {
        var cls = it.ClassOfForDispatch(recv);
        RMethod? m;
        if (ReferenceEquals(cls, _cc) && _cv == RClass.Version) m = _cm;
        else { m = it.FindMethod(cls, Name); _cc = cls; _cv = RClass.Version; _cm = m; }
        if (m == null) return it.MethodMissing(recv, Name, args, blk, IsVCall && Recv == null, e.C);
        if (m.Vis != Visibility.Public && Recv != null && !SelfRecv)
        {
            if (m.Vis == Visibility.Private && !(IsAttrAsgn && SelfRecv)) throw it.NoMethodVis(recv, Name, "private");
            if (m.Vis == Visibility.Protected && !it.IsKindOf(e.C.Self, m.Owner)) throw it.NoMethodVis(recv, Name, "protected");
        }
        it.Tick();
        return m.Call(it, recv, args, blk);
    }

    private object?[] EvalArgs(Env e)
    {
        var l = new List<object?>(Args.Length + 2);
        foreach (var a in Args)
        {
            if (a is SplatNode) l.AddRange(((RArray)a.Eval(e)!).L);
            else if (a is HashNode { IsBraceless: true } hn)
            {
                var h = (RHash)hn.Eval(e)!;
                if (h.Count > 0 || hn.Pairs.Length == 0 || true) { if (h.Count > 0) l.Add(h); }
            }
            else l.Add(a.Eval(e));
        }
        return l.ToArray();
    }

    public override string? DefinedKind(Env e)
    {
        var it = e.C.It;
        object? recv;
        if (Recv == null) recv = e.C.Self; else { try { recv = Recv.Eval(e); } catch (RubyError) { return null; } }
        var m = it.FindMethod(it.ClassOfForDispatch(recv), Name);
        if (m == null) return null;
        if (m.Vis == Visibility.Private && Recv != null && !SelfRecv) return null;
        return "method";
    }
}

public sealed class SuperNode : Node
{
    public Node[] Args = Array.Empty<Node>(); public bool Zsuper; public BlockNode? Block; public Node? BlockArg; public bool HasSplat;
    public override object? Eval(Env e)
    {
        var it = e.C.It; var c = e.C;
        if (c.Method == null && c.MethodOwner == null) throw it.RuntimeError("super called outside of method");
        object?[] args;
        if (Zsuper) args = it.CurrentMethodArgs(e);
        else
        {
            var l = new List<object?>();
            foreach (var a in Args)
            {
                if (a is SplatNode) l.AddRange(((RArray)a.Eval(e)!).L);
                else if (a is HashNode { IsBraceless: true } hn) { var h = (RHash)hn.Eval(e)!; if (h.Count > 0) l.Add(h); }
                else l.Add(a.Eval(e));
            }
            args = l.ToArray();
        }
        RProc? blk = c.Block;
        if (Block != null) blk = new RProc { Node = Block, Env = e, Self = c.Self };
        else if (BlockArg != null) blk = it.ToProc(BlockArg.Eval(e));
        it.Line = Line;
        try { return it.CallSuper(c, args, blk); }
        catch (BreakException b) when (Block != null && ReferenceEquals(b.Tag, blk!.Tag)) { return b.Value; }
    }
    public override string? DefinedKind(Env e) => e.C.It.HasSuper(e.C) ? "super" : null;
}

public sealed class YieldNode : Node
{
    public Node[] Args = Array.Empty<Node>(); public bool HasSplat;
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        var blk = e.C.Block;
        if (blk == null) throw it.MakeError(it.LocalJumpErrorClass, "no block given (yield)");
        object?[] args;
        if (Args.Length == 0) args = Array.Empty<object?>();
        else
        {
            var l = new List<object?>(Args.Length);
            foreach (var a in Args)
            {
                if (a is SplatNode) l.AddRange(((RArray)a.Eval(e)!).L);
                else if (a is HashNode { IsBraceless: true } hn) { var h = (RHash)hn.Eval(e)!; if (h.Count > 0) l.Add(h); }
                else l.Add(a.Eval(e));
            }
            args = l.ToArray();
        }
        if (it.Signal != Sig.None) return null;
        return it.CallProc(blk, args);
    }
    public override string? DefinedKind(Env e) => e.C.Block != null ? "yield" : null;
}

public sealed class BlockGiven : Node
{
    public override object? Eval(Env e) => e.C.Block != null;
}

// ---------------------------------------------------------------- assignment forms

public sealed class AttrAsgn : Node
{
    public readonly Node Recv; public readonly string Name; public readonly Node Val; public readonly bool SelfRecv, SafeNav;
    public AttrAsgn(Node r, string n, Node v, bool self, bool safe) { Recv = r; Name = n; Val = v; SelfRecv = self; SafeNav = safe; }
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        var r = Recv.Eval(e);
        if (SafeNav && r == null) return null;
        var v = Val.Eval(e);
        if (it.Signal != Sig.None) return v;
        it.Line = Line;
        it.SendChecked(r, Name + "=", new[] { v }, null, SelfRecv, e.C);
        return v;
    }
    public override string? DefinedKind(Env e) => "assignment";
}

public sealed class IndexAsgn : Node
{
    public readonly Node Recv; public readonly Node[] Idx; public readonly Node Val;
    public IndexAsgn(Node r, Node[] i, Node v) { Recv = r; Idx = i; Val = v; }
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        var r = Recv.Eval(e);
        var l = new List<object?>();
        foreach (var a in Idx) { if (a is SplatNode) l.AddRange(((RArray)a.Eval(e)!).L); else l.Add(a.Eval(e)); }
        var v = Val.Eval(e);
        if (it.Signal != Sig.None) return v;
        l.Add(v);
        it.Line = Line;
        it.SendChecked(r, "[]=", l.ToArray(), null, Recv is SelfNode, e.C);
        return v;
    }
    public override string? DefinedKind(Env e) => "assignment";
}

/// <summary>Read-modify-write for <c>a += 1</c>, <c>a ||= 1</c>, <c>a[i] += 1</c>, <c>a.b += 1</c>.</summary>
public sealed class OpAsgnNode : Node
{
    public readonly Node Target;       // LVar/IVarNode/GVarNode/CVarNode/ConstNode/CallNode(index or attr)
    public readonly string Op;         // "+", "||", "&&", ...
    public readonly Node Val;
    public readonly Func<Env, object?, object?>? Store; // for simple variable targets
    public OpAsgnNode(Node t, string op, Node v, Func<Env, object?, object?>? store) { Target = t; Op = op; Val = v; Store = store; }

    public override object? Eval(Env e)
    {
        var it = e.C.It;
        if (Target is CallNode cn)
        {
            var recv = cn.Recv == null ? e.C.Self : cn.Recv.Eval(e);
            if (cn.SafeNav && recv == null) return null;
            object?[] idx;
            if (cn.Name == "[]") { var l = new List<object?>(); foreach (var a in cn.Args) { if (a is SplatNode) l.AddRange(((RArray)a.Eval(e)!).L); else l.Add(a.Eval(e)); } idx = l.ToArray(); }
            else idx = Array.Empty<object?>();
            var cur = it.SendChecked(recv, cn.Name, idx, null, cn.SelfRecv || cn.Recv == null, e.C);
            object? nv;
            if (Op == "||") { if (Interp.Truthy(cur)) return cur; nv = Val.Eval(e); }
            else if (Op == "&&") { if (!Interp.Truthy(cur)) return cur; nv = Val.Eval(e); }
            else nv = it.Binop(Op, cur, Val.Eval(e));
            var setName = cn.Name == "[]" ? "[]=" : cn.Name + "=";
            var sargs = new object?[idx.Length + 1]; Array.Copy(idx, sargs, idx.Length); sargs[idx.Length] = nv;
            it.SendChecked(recv, setName, sargs, null, cn.SelfRecv || cn.Recv == null, e.C);
            return nv;
        }
        object? current;
        if (Op == "||")
        {
            try { current = Target is ConstNode or CVarNode or GVarNode ? (Target.DefinedKind(e) == null ? null : Target.Eval(e)) : Target.Eval(e); }
            catch (RubyError) { current = null; }
            if (Interp.Truthy(current)) return current;
            return Store!(e, Val.Eval(e));
        }
        current = Target.Eval(e);
        if (Op == "&&") { if (!Interp.Truthy(current)) return current; return Store!(e, Val.Eval(e)); }
        return Store!(e, it.Binop(Op, current, Val.Eval(e)));
    }
    public override string? DefinedKind(Env e) => "assignment";
}

/// <summary>Multiple assignment: <c>a, (b, *c), d = value</c>.</summary>
public sealed class MultiAsgn : Node
{
    public readonly MlhsItem Lhs; public readonly Node Rhs; public readonly bool RhsIsList;
    public MultiAsgn(MlhsItem lhs, Node rhs, bool list) { Lhs = lhs; Rhs = rhs; RhsIsList = list; }
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        var v = Rhs.Eval(e);
        if (it.Signal != Sig.None) return v;
        var arr = RhsIsList ? (RArray)v! : it.ToAryForMasgn(v);
        Lhs.Assign(e, arr);
        return RhsIsList ? v : v;
    }
    public override string? DefinedKind(Env e) => "assignment";
}

public sealed class MlhsItem
{
    public List<(Func<Env, object?, object?>? Store, MlhsItem? Nested)> Pre = new();
    public (Func<Env, object?, object?>? Store, MlhsItem? Nested)? Splat; public bool HasSplat;
    public List<(Func<Env, object?, object?>? Store, MlhsItem? Nested)> Post = new();

    public void Assign(Env e, RArray arr)
    {
        var l = arr.L; var n = l.Count;
        var i = 0;
        foreach (var p in Pre) { Put(e, p, i < n ? l[i] : null); i++; }
        if (HasSplat)
        {
            var postN = Post.Count;
            var restEnd = Math.Max(i, n - postN);
            var rest = new List<object?>();
            for (var k = i; k < restEnd; k++) rest.Add(l[k]);
            if (Splat != null) Put(e, Splat.Value, new RArray(rest));
            i = restEnd;
            foreach (var p in Post) { Put(e, p, i < n ? l[i] : null); i++; }
        }
    }

    private static void Put(Env e, (Func<Env, object?, object?>? Store, MlhsItem? Nested) t, object? v)
    {
        if (t.Nested != null) t.Nested.Assign(e, e.C.It.ToAryForMasgn(v));
        else t.Store?.Invoke(e, v);
    }
}

// ---------------------------------------------------------------- definitions

public sealed class DefNode : Node
{
    public string Name = ""; public string? File; public ParamList Params = new(); public Node? Body; public int NumVars; public Node? Singleton;
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        var m = new UserMethod(this, e.C.Lex) { Name = Name };
        if (Singleton != null)
        {
            var target = Singleton.Eval(e);
            var sc = it.SingletonOf(target);
            m.Owner = sc; m.Vis = Visibility.Public;
            it.AddMethod(sc, Name, m);
            return RSymbol.Get(Name);
        }
        var cref = e.C.Cref;
        m.Owner = cref;
        m.Vis = e.C.DefVis;
        if (Name == "initialize" || Name == "initialize_copy" || Name == "respond_to_missing?") m.Vis = Visibility.Private;
        if (cref == it.ObjectClass && e.C.Self == it.MainObject && e.C.DefVis == Visibility.Private) m.Vis = Visibility.Public;
        it.AddMethod(cref, Name, m);
        if (e.C.ModuleFunction) { var copy = (UserMethod)m.CloneFor(Name, it.SingletonOf(cref), Visibility.Public); it.AddMethod(it.SingletonOf(cref), Name, copy); }
        it.MethodAdded(cref, Name);
        return RSymbol.Get(Name);
    }
}

public sealed class ClassNode : Node
{
    public Node? Scope; public string Name = ""; public Node? SuperExpr; public Node? Body; public int NumVars; public bool IsModule; public bool HasScope;
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        RClass container = Scope != null ? (RClass)Scope.Eval(e)! : e.C.Lex.Mod;
        RClass? existing = null;
        if (Scope != null) { if (container.Consts.TryGetValue(Name, out var x)) existing = x as RClass; }
        else
        {
            if (container.Consts.TryGetValue(Name, out var x1)) existing = x1 as RClass;
            else if (container == it.ObjectClass || true)
            {
                // reopening a class visible lexically/through ancestors (e.g. top-level `class Foo` inside a method-less scope)
                if (it.TryLookupConstNoObjectFallbackLexical(e.C.Lex, Name, out var y) && y is RClass yc && container == it.ObjectClass) existing = yc;
                else if (container == it.ObjectClass && it.ObjectClass.Consts.TryGetValue(Name, out var z)) existing = z as RClass;
            }
        }
        RClass cls;
        if (existing != null)
        {
            cls = existing;
            if (IsModule != cls.IsModule) throw it.TypeError($"{Name} is not a {(IsModule ? "module" : "class")}");
            if (!IsModule && SuperExpr != null)
            {
                var sup = SuperExpr.Eval(e) as RClass;
                if (sup != null && !it.LenientSuperclass && !ReferenceEquals(cls.Super != null ? it.RealSuper(cls) : null, sup))
                    throw it.TypeError("superclass mismatch for class " + Name);
            }
        }
        else
        {
            RClass? sup = null;
            if (!IsModule)
            {
                sup = SuperExpr != null ? SuperExpr.Eval(e) as RClass : it.ObjectClass;
                if (sup == null) throw it.TypeError("superclass must be a Class");
            }
            cls = it.DefineClassUnder(container, Name, sup, IsModule);
            if (!IsModule) it.Inherited(sup!, cls);
        }
        var ctx = new Ctx { It = it, Self = cls, Cref = cls, Lex = new LexScope(cls, e.C.Lex), DefVis = Visibility.Public };
        ctx.ReturnTarget = ctx;
        var env = new Env(NumVars, null, ctx);
        var r = Body?.Eval(env);
        it.Signal = Sig.None;
        return r;
    }
}

public sealed class SClassNode : Node
{
    public Node Target = null!; public Node? Body; public int NumVars;
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        var obj = Target.Eval(e);
        var sc = it.SingletonOf(obj);
        var ctx = new Ctx { It = it, Self = sc, Cref = sc, Lex = new LexScope(sc, e.C.Lex), DefVis = Visibility.Public };
        ctx.ReturnTarget = ctx;
        var env = new Env(NumVars, null, ctx);
        var r = Body?.Eval(env);
        it.Signal = Sig.None;
        return r;
    }
}

public sealed class AliasNode : Node
{
    public string New = "", Old = "", Kind = "method";
    public override object? Eval(Env e)
    {
        var it = e.C.It;
        if (Kind == "gvar") { it.AliasGlobal(New, Old); return null; }
        it.AliasMethod(e.C.Cref, New, Old);
        return null;
    }
}

public sealed class UndefNode : Node
{
    public string[] Names = Array.Empty<string>();
    public override object? Eval(Env e) { foreach (var n in Names) e.C.It.UndefMethod(e.C.Cref, n); return null; }
}

public sealed class CurrentMethodName : Node
{
    public override object? Eval(Env e) => e.C.MethodName == null ? null : RSymbol.Get(e.C.MethodName);
}

public sealed class BeginBlockEnd : Node
{
    public override object? Eval(Env e) => null;
}

/// <summary>`BEGIN`-less sugar: evaluates a node then discards.</summary>
public sealed class Flip : Node
{
    public override object? Eval(Env e) => null;
}

public sealed class StackGuardException : Exception { }

// ---------------------------------------------------------------- user methods

public sealed class UserMethod : RMethod
{
    public readonly DefNode Def; public readonly LexScope Lex;
    public UserMethod(DefNode d, LexScope lex) { Def = d; Lex = lex; Arity = d.Params.ArityValue(true); }
    public override object? Call(Interp it, object? self, object?[] args, RProc? blk)
    {
        it.EnterCall();
        var savedFile = it.File;
        if (Def.File != null) it.File = Def.File;
        var ctx = new Ctx { It = it, Self = self, Cref = Owner.IsSingleton && Owner.Attached is RClass ac ? ac : Owner, Lex = Lex, Method = this, MethodName = Name, MethodOwner = Owner, Args = args, Block = blk };
        ctx.ReturnTarget = ctx;
        if (Owner.IsSingleton && Owner.Attached is not RClass) ctx.Cref = Owner;
        var env = new Env(Def.NumVars, null, ctx);
        try
        {
            it.BindParams(Def.Params, env, args, true, Name, blk);
            var r = Def.Body?.Eval(env);
            if (it.Signal != Sig.None)
            {
                if (it.Signal == Sig.Return) { r = it.SigVal; it.SigVal = null; }
                else if (it.Signal == Sig.Break || it.Signal == Sig.Next) { r = it.SigVal; it.SigVal = null; }
                it.Signal = Sig.None;
            }
            return r;
        }
        catch (ReturnException re) when (ReferenceEquals(re.Target, ctx)) { return re.Value; }
        finally { it.File = savedFile; it.ExitCall(); }
    }
}
