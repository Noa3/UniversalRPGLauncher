using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace UniversalRPG.RubyVm;

public sealed class EnumData { public object? Recv; public string Meth = "each"; public object?[] Args = Array.Empty<object?>(); public List<object?>? Buf; public int Pos; public Func<Interp, Func<object?, bool>, object?>? Gen; public object? Extra; }
internal sealed class StopIterateSignal : Exception { }

public sealed partial class Interp
{
    public RClass EnumeratorClass = null!, LazyClass = null!, SetClass = null!;

    // ------------------------------------------------------------ iteration core
    /// <summary>Streams the elements of any enumerable; the callback returns false to stop.</summary>
    public void Iterate(object? self, Func<object?, bool> f)
    {
        switch (self)
        {
            case RArray a: for (var i = 0; i < a.L.Count; i++) { Tick(); if (!f(a.L[i])) return; } return;
            case RHash h: foreach (var p in h.Snapshot()) { Tick(); if (!f(new RArray(new List<object?> { p.Key, p.Value }))) return; } return;
            case RRange r: IterateRange(r, f); return;
            case RObject o when o.Data is EnumData ed:
                if (ed.Gen != null) { try { ed.Gen(this, f); } catch (StopIterateSignal) { } return; }
                break;
        }
        var blk = new RProc { IsLambda = false, NativeArity = -1, Native = (it, s, args, b) => { Tick(); if (!f(args.Length == 1 ? args[0] : new RArray(new List<object?>(args)))) throw new StopIterateSignal(); return null; } };
        try
        {
            if (self is RObject eo && eo.Data is EnumData e2) Send(e2.Recv, e2.Meth, e2.Args, blk);
            else Send(self, "each", Array.Empty<object?>(), blk);
        }
        catch (StopIterateSignal) { }
    }

    private void IterateRange(RRange r, Func<object?, bool> f)
    {
        if (r.Begin is long b)
        {
            if (r.End == null) { for (var i = b; ; i++) { Tick(); if (!f(i)) return; } }
            if (r.End is double dd && double.IsPositiveInfinity(dd)) { for (var i = b; ; i++) { Tick(); if (!f(i)) return; } }
            var e = r.End is long le ? le : r.End is double d2 ? (long)Math.Floor(d2) : (r.End is BigInteger ? long.MaxValue : throw TypeError("can't iterate from Integer"));
            if (r.Exclusive && !(r.End is double d3 && d3 != Math.Floor(d3))) e--;
            for (var i = b; i <= e; i++) { Tick(); if (!f(i)) return; }
            return;
        }
        if (r.Begin is RString s)
        {
            var end = ((RString)r.End!).Value; var cur = s.Value;
            if (cur.Length > end.Length) return;
            for (var n = 0; n < 1_000_000; n++)
            {
                Tick();
                if (cur == end) { if (!r.Exclusive) f(new RString(cur)); return; }
                if (!f(new RString(cur))) return;
                cur = Succ(cur); if (cur.Length > end.Length) return;
            }
            return;
        }
        if (r.Begin == null || r.Begin is double) throw TypeError($"can't iterate from {ClassOf(r.Begin).Name}");
        {
            var cur = r.Begin;
            for (var n = 0; n < 10_000_000; n++)
            {
                Tick();
                if (r.End != null) { var c = Cmp(cur, r.End); if (c > 0 || (c == 0 && r.Exclusive)) return; }
                if (!f(cur)) return;
                cur = Send(cur, "succ");
            }
        }
    }

    public List<object?> ToList(object? self)
    {
        if (self is RArray a) return a.L;
        var l = new List<object?>(); Iterate(self, x => { l.Add(x); return true; }); return l;
    }

    private object? Y1(RProc b, object? x) => CallProcFull(b, new[] { x }, null);
    private object? Y2(RProc b, object? x, object? y) => CallProcFull(b, new[] { x, y }, null);

    public int Cmp(object? a, object? b)
    {
        if (a is long x && b is long y) return x.CompareTo(y);
        if (a is RString s1 && b is RString s2) return Math.Sign(string.CompareOrdinal(s1.Value, s2.Value));
        if ((a is long || a is double) && (b is long || b is double)) return ToDouble(a).CompareTo(ToDouble(b));
        var r = Send(a, "<=>", b);
        if (r == null) throw ArgError($"comparison of {ClassOf(a).Name} with {(b == null || b is long || b is double ? Inspect(b) : ClassOf(b).Name)} failed");
        return r is long l ? Math.Sign(l) : (int)Math.Sign(ToDouble(r));
    }

    private List<object?> SortList(IEnumerable<object?> src, RProc? b)
    {
        var l = src.ToList();
        Comparison<object?> cmp = b == null ? (x, y) => Cmp(x, y) : (x, y) => { var r = Y2(b, x, y); if (r == null) throw ArgError($"comparison of {ClassOf(x).Name} with {ClassOf(y).Name} failed"); return r is long q ? Math.Sign(q) : Math.Sign(ToDouble(r)); };
        return MergeSort(l, cmp);
    }

    private static List<object?> MergeSort(List<object?> l, Comparison<object?> cmp)
    {
        if (l.Count < 2) return new List<object?>(l);
        var arr = l.ToArray(); var tmp = new object?[arr.Length];
        void Sort(int lo, int hi)
        {
            if (hi - lo < 2) return;
            var mid = (lo + hi) / 2; Sort(lo, mid); Sort(mid, hi);
            int i = lo, j = mid, k = lo;
            while (i < mid && j < hi) tmp[k++] = cmp(arr[j], arr[i]) < 0 ? arr[j++] : arr[i++];
            while (i < mid) tmp[k++] = arr[i++]; while (j < hi) tmp[k++] = arr[j++];
            Array.Copy(tmp, lo, arr, lo, hi - lo);
        }
        Sort(0, arr.Length); return arr.ToList();
    }

    public object MakeEnumerator(object? recv, string meth, object?[] args) => new RObject(EnumeratorClass) { Data = new EnumData { Recv = recv, Meth = meth, Args = args } };
    private object MakeGenEnum(Func<Interp, Func<object?, bool>, object?> gen) => new RObject(EnumeratorClass) { Data = new EnumData { Gen = gen } };

    private RArray A(IEnumerable<object?> e) => new RArray(e);
    private static RArray Pair(object? a, object? b) => new RArray(new List<object?> { a, b });

    private object? Sum(IEnumerable<object?> items, object? init, RProc? b)
    {
        var acc = init; var comp = 0.0; var useK = false;
        foreach (var x0 in items)
        {
            var x = b != null ? Y1(b, x0) : x0;
            if (acc is double ad && (x is double || x is long))
            {   // Kahan-Babuska like Ruby
                var xd = ToDouble(x); if (!useK) { comp = 0; useK = true; }
                var t = ad + xd; if (double.IsInfinity(t) || double.IsNaN(t)) { acc = t; continue; }
                if (Math.Abs(ad) >= Math.Abs(xd)) comp += (ad - t) + xd; else comp += (xd - t) + ad; acc = t; continue;
            }
            if (acc is long && x is double) { acc = (double)(long)acc; var xd = (double)x; acc = (double)acc + xd; continue; }
            if (useK && acc is double ak) { acc = ak + comp; useK = false; comp = 0; }
            acc = Binop("+", acc, x);
        }
        if (useK && acc is double af) acc = af + comp;
        return acc;
    }

    // ------------------------------------------------------------ Enumerable
    private void InitEnumerable()
    {
        var E = EnumerableModule;
        Def(E, "to_a", -1, (it, self, a, b) => it.A(it.ToList(self))); Alias(E, "entries", "to_a");
        Def(E, "each_entry", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "each_entry", a); it.Iterate(self, x => { it.Y1(b!, x); return true; }); return self; });
        Def(E, "map", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "map", a); var r = new List<object?>(); it.Iterate(self, x => { r.Add(it.Y1(b, x)); return true; }); return new RArray(r); }); Alias(E, "collect", "map");
        Def(E, "flat_map", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "flat_map", a); var r = new List<object?>(); it.Iterate(self, x => { var v = it.Y1(b, x); if (v is RArray va) r.AddRange(va.L); else r.Add(v); return true; }); return new RArray(r); }); Alias(E, "collect_concat", "flat_map");
        Def(E, "select", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "select", a); var r = new List<object?>(); it.Iterate(self, x => { if (Truthy(it.Y1(b, x))) r.Add(x); return true; }); return new RArray(r); }); Alias(E, "filter", "select"); Alias(E, "find_all", "select");
        Def(E, "grep", 1, (it, self, a, b) => { var r = new List<object?>(); it.Iterate(self, x => { if (it.CaseEq(a[0], x)) r.Add(b == null ? x : it.Y1(b, x)); return true; }); return new RArray(r); });
        Def(E, "grep_v", 1, (it, self, a, b) => { var r = new List<object?>(); it.Iterate(self, x => { if (!it.CaseEq(a[0], x)) r.Add(b == null ? x : it.Y1(b, x)); return true; }); return new RArray(r); });
        Def(E, "reject", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "reject", a); var r = new List<object?>(); it.Iterate(self, x => { if (!Truthy(it.Y1(b, x))) r.Add(x); return true; }); return new RArray(r); });
        Def(E, "filter_map", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "filter_map", a); var r = new List<object?>(); it.Iterate(self, x => { var v = it.Y1(b, x); if (Truthy(v)) r.Add(v); return true; }); return new RArray(r); });
        Def(E, "find", -1, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "find", a); object? res = null; var found = false; it.Iterate(self, x => { if (Truthy(it.Y1(b, x))) { res = x; found = true; return false; } return true; }); if (!found && a.Length > 0 && a[0] != null) return it.Send(a[0], "call"); return res; }); Alias(E, "detect", "find");
        Def(E, "find_index", -1, (it, self, a, b) => { long i = 0; object? res = null; it.Iterate(self, x => { if (a.Length > 0 ? it.Equal(x, a[0]) : Truthy(it.Y1(b!, x))) { res = i; return false; } i++; return true; }); return res; });
        Def(E, "each_with_index", -1, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "each_with_index", a); long i = 0; it.Iterate(self, x => { it.Y2(b, x, i++); return true; }); return self; });
        Def(E, "each_with_object", 1, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "each_with_object", a); it.Iterate(self, x => { it.Y2(b, x, a[0]); return true; }); return a[0]; });
        Def(E, "reverse_each", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "reverse_each", a); var l = it.ToList(self).ToList(); for (var i = l.Count - 1; i >= 0; i--) it.Y1(b, l[i]); return self; });
        Def(E, "inject", -1, (it, self, a, b) =>
        {
            object? acc = null; var has = false; string? op = null;
            if (a.Length == 2) { acc = a[0]; has = true; op = it.SymOrStr(a[1]); }
            else if (a.Length == 1 && b == null) op = it.SymOrStr(a[0]);
            else if (a.Length == 1) { acc = a[0]; has = true; }
            it.Iterate(self, x => { if (!has) { acc = x; has = true; } else acc = op != null ? it.Binop(op, acc, x) : it.Y2(b!, acc, x); return true; });
            return acc;
        }); Alias(E, "reduce", "inject");
        Def(E, "sum", -1, (it, self, a, b) => it.Sum(it.ToList(self), a.Length > 0 ? a[0] : 0L, b));
        Def(E, "count", -1, (it, self, a, b) => { long n = 0; it.Iterate(self, x => { if (a.Length > 0 ? it.Equal(x, a[0]) : b == null || Truthy(it.Y1(b, x))) n++; return true; }); return n; });
        Def(E, "include?", 1, (it, self, a, b) => { var f = false; it.Iterate(self, x => { if (it.Equal(x, a[0])) { f = true; return false; } return true; }); return Bool(f); }); Alias(E, "member?", "include?");
        Def(E, "any?", -1, (it, self, a, b) => { var f = false; it.Iterate(self, x => { if (a.Length > 0 ? Truthy(it.Send(a[0], "===", x)) : b != null ? Truthy(it.Y1(b, x)) : Truthy(x)) { f = true; return false; } return true; }); return Bool(f); });
        Def(E, "all?", -1, (it, self, a, b) => { var f = true; it.Iterate(self, x => { if (!(a.Length > 0 ? Truthy(it.Send(a[0], "===", x)) : b != null ? Truthy(it.Y1(b, x)) : Truthy(x))) { f = false; return false; } return true; }); return Bool(f); });
        Def(E, "none?", -1, (it, self, a, b) => { var f = true; it.Iterate(self, x => { if (a.Length > 0 ? Truthy(it.Send(a[0], "===", x)) : b != null ? Truthy(it.Y1(b, x)) : Truthy(x)) { f = false; return false; } return true; }); return Bool(f); });
        Def(E, "one?", -1, (it, self, a, b) => { var n = 0; it.Iterate(self, x => { if (a.Length > 0 ? Truthy(it.Send(a[0], "===", x)) : b != null ? Truthy(it.Y1(b, x)) : Truthy(x)) n++; return n < 2; }); return Bool(n == 1); });
        Def(E, "first", -1, (it, self, a, b) =>
        {
            if (a.Length == 0) { object? r = null; it.Iterate(self, x => { r = x; return false; }); return r; }
            var n = (int)it.ToInt(a[0]); if (n < 0) throw it.ArgError("negative array size"); var l = new List<object?>(); if (n == 0) return new RArray(l);
            it.Iterate(self, x => { l.Add(x); return l.Count < n; }); return new RArray(l);
        });
        Def(E, "take", 1, (it, self, a, b) => { var n = (int)it.ToInt(a[0]); if (n < 0) throw it.ArgError("attempt to take negative size"); var l = new List<object?>(); if (n == 0) return new RArray(l); it.Iterate(self, x => { l.Add(x); return l.Count < n; }); return new RArray(l); });
        Def(E, "take_while", 0, (it, self, a, b) => { var l = new List<object?>(); it.Iterate(self, x => { if (!Truthy(it.Y1(b!, x))) return false; l.Add(x); return true; }); return new RArray(l); });
        Def(E, "drop", 1, (it, self, a, b) => { var n = (int)it.ToInt(a[0]); if (n < 0) throw it.ArgError("attempt to drop negative size"); return it.A(it.ToList(self).Skip(n)); });
        Def(E, "drop_while", 0, (it, self, a, b) => { var l = it.ToList(self); var i = 0; while (i < l.Count && Truthy(it.Y1(b!, l[i]))) i++; return it.A(l.Skip(i)); });
        Def(E, "min", -1, (it, self, a, b) => it.MinMax(it.ToList(self), a, b, -1)); Def(E, "max", -1, (it, self, a, b) => it.MinMax(it.ToList(self), a, b, 1));
        Def(E, "minmax", 0, (it, self, a, b) => Pair(it.MinMax(it.ToList(self), Array.Empty<object?>(), b, -1), it.MinMax(it.ToList(self), Array.Empty<object?>(), b, 1)));
        Def(E, "min_by", -1, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "min_by", a); return it.MinMaxBy(it.ToList(self), a, b, -1); });
        Def(E, "max_by", -1, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "max_by", a); return it.MinMaxBy(it.ToList(self), a, b, 1); });
        Def(E, "sort", 0, (it, self, a, b) => it.A(it.SortList(it.ToList(self), b)));
        Def(E, "sort_by", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "sort_by", a); var keyed = it.ToList(self).Select(x => Pair(it.Y1(b, x), x)).ToList<object?>(); return it.A(MergeSort(keyed, (p, q) => it.Cmp(((RArray)p!).L[0], ((RArray)q!).L[0])).Select(p => ((RArray)p!).L[1])); });
        Def(E, "group_by", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "group_by", a); var h = new RHash(); it.Iterate(self, x => { var k = it.Y1(b, x); if (h.TryGet(k, out var v)) ((RArray)v!).L.Add(x); else h.Set(k, new RArray(new List<object?> { x })); return true; }); return h; });
        Def(E, "partition", 0, (it, self, a, b) => { var t = new List<object?>(); var f = new List<object?>(); it.Iterate(self, x => { (Truthy(it.Y1(b!, x)) ? t : f).Add(x); return true; }); return Pair(new RArray(t), new RArray(f)); });
        Def(E, "chunk_while", 0, (it, self, a, b) => it.A(it.Chunk(it.ToList(self), (x, y) => Truthy(it.Y2(b!, x, y)))));
        Def(E, "slice_when", 0, (it, self, a, b) => it.A(it.Chunk(it.ToList(self), (x, y) => !Truthy(it.Y2(b!, x, y)))));
        Def(E, "tally", 0, (it, self, a, b) => { var h = new RHash(); it.Iterate(self, x => { h.TryGet(x, out var v); h.Set(x, (v is long l ? l : 0) + 1); return true; }); return h; });
        Def(E, "uniq", 0, (it, self, a, b) => it.A(it.Uniq(it.ToList(self), b)));
        Def(E, "to_h", 0, (it, self, a, b) => { var h = new RHash(); it.Iterate(self, x => { var p = b != null ? it.Y1(b, x) : x; if (p is not RArray pa || pa.L.Count != 2) throw it.TypeError($"wrong element type {it.ClassOf(p).Name} (expected array)"); h.Set(pa.L[0], pa.L[1]); return true; }); return h; });
        Def(E, "to_set", 0, (it, self, a, b) => it.MakeSet(it.ToList(self)));
        Def(E, "each_slice", 1, (it, self, a, b) => { var n = (int)it.ToInt(a[0]); if (n <= 0) throw it.ArgError("invalid slice size"); var l = it.ToList(self); var chunks = new List<object?>(); for (var i = 0; i < l.Count; i += n) chunks.Add(it.A(l.Skip(i).Take(n))); if (b == null) return it.MakeEnumerator(new RArray(chunks), "each", a.Take(0).ToArray()); foreach (var c in chunks) it.Y1(b, c); return self; });
        Def(E, "each_cons", 1, (it, self, a, b) => { var n = (int)it.ToInt(a[0]); if (n <= 0) throw it.ArgError("invalid size"); var l = it.ToList(self); var chunks = new List<object?>(); for (var i = 0; i + n <= l.Count; i++) chunks.Add(it.A(l.Skip(i).Take(n))); if (b == null) return it.MakeEnumerator(new RArray(chunks), "each", Array.Empty<object?>()); foreach (var c in chunks) it.Y1(b, c); return self; });
        Def(E, "zip", -1, (it, self, a, b) => { var l = it.ToList(self); var others = a.Select(x => it.ToList(x)).ToList(); var r = new List<object?>(); for (var i = 0; i < l.Count; i++) { var row = new List<object?> { l[i] }; foreach (var o in others) row.Add(i < o.Count ? o[i] : null); r.Add(new RArray(row)); } if (b != null) { foreach (var x in r) it.Y1(b, x); return null; } return new RArray(r); });
        Def(E, "cycle", -1, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "cycle", a); var l = it.ToList(self).ToList(); if (l.Count == 0) return null; if (a.Length > 0 && a[0] != null) { var n = it.ToInt(a[0]); for (long k = 0; k < n; k++) foreach (var x in l) it.Y1(b, x); return null; } while (true) foreach (var x in l) { it.Tick(); it.Y1(b, x); } });
        Def(E, "lazy", 0, (it, self, a, b) => it.MakeLazy(self, new List<Func<object?, (bool keep, object? val, bool stop)>>()));
        Def(E, "each_index", 0, (it, self, a, b) => { long i = 0; it.Iterate(self, x => { it.Y1(b!, i++); return true; }); return self; });
        Def(E, "step", -1, (it, self, a, b) => self);

        // Enumerator
        var N = EnumeratorClass = NewBuiltinClass("Enumerator", ObjectClass); N.Includes.Add(E);
        LazyClass = NewBuiltinClass("Lazy", N); N.Consts["Lazy"] = LazyClass; N.Consts["Yielder"] = NewBuiltinClass("Yielder", ObjectClass);
        EnumData ED(object? s) => (EnumData)((RObject)s!).Data!;
        DefS(N, "new", -1, (it, self, a, b) => it.MakeGenEnum((i2, f) =>
        {
            var y = new RObject((RClass)N.Consts["Yielder"]!);
            y.Data = f;
            return i2.CallProcFull(b!, new object?[] { y }, null);
        }));
        var Yd = (RClass)N.Consts["Yielder"]!;
        Def(Yd, "<<", 1, (it, self, a, b) => { if (!((Func<object?, bool>)((RObject)self!).Data!)(a[0])) throw new StopIterateSignal(); return self; });
        Def(Yd, "yield", -1, (it, self, a, b) => { if (!((Func<object?, bool>)((RObject)self!).Data!)(a.Length == 1 ? a[0] : new RArray(new List<object?>(a)))) throw new StopIterateSignal(); return null; }); Alias(Yd, "call", "yield");
        Def(N, "each", -1, (it, self, a, b) => { if (b == null) return self; var d = ED(self); if (d.Gen != null) { try { d.Gen(it, x => { it.Y1(b, x); return true; }); } catch (StopIterateSignal) { } return self; } return it.Send(d.Recv, d.Meth, d.Args, b); });
        Def(N, "size", 0, (it, self, a, b) => { var d = ED(self); if (d.Gen != null) return null; if (d.Meth == "loop") return double.PositiveInfinity; if (d.Meth == "times") return d.Recv; try { return (long)it.ToList(self).Count; } catch (RubyError) { return null; } });
        Def(N, "with_index", -1, (it, self, a, b) => { var off = a.Length > 0 && a[0] != null ? it.ToInt(a[0]) : 0; if (b == null) return it.MakeEnumerator(self, "with_index", a); var d = ED(self); long i = off; var blk = new RProc { NativeArity = -1, Native = (i2, s2, args, b2) => { var x = args.Length == 1 ? args[0] : new RArray(new List<object?>(args)); return i2.Y2(b, x, i++); } }; if (d.Gen != null) { d.Gen(it, x => { blk.Native!(it, null, new[] { x }, null); return true; }); return self; } return it.Send(d.Recv, d.Meth, d.Args, blk); });
        Alias(N, "each_with_index", "with_index");
        Def(N, "with_object", 1, (it, self, a, b) => { var d = ED(self); var blk = new RProc { NativeArity = -1, Native = (i2, s2, args, b2) => i2.Y2(b!, args.Length == 1 ? args[0] : new RArray(new List<object?>(args)), a[0]) }; it.Send(d.Recv, d.Meth, d.Args, blk); return a[0]; });
        void Fill(EnumData d, Interp it) { if (d.Buf != null) return; var l = new List<object?>(); it.Iterate(it.WrapEnum(d), x => { l.Add(x); return l.Count < 100000; }); d.Buf = l; }
        Def(N, "next", 0, (it, self, a, b) => { var d = ED(self); Fill(d, it); if (d.Pos >= d.Buf!.Count) throw it.MakeError(it.StopIterationClass, "iteration reached an end"); return d.Buf[d.Pos++]; });
        Def(N, "peek", 0, (it, self, a, b) => { var d = ED(self); Fill(d, it); if (d.Pos >= d.Buf!.Count) throw it.MakeError(it.StopIterationClass, "iteration reached an end"); return d.Buf[d.Pos]; });
        Def(N, "rewind", 0, (it, self, a, b) => { var d = ED(self); d.Pos = 0; d.Buf = null; return self; });
        Def(N, "inspect", 0, (it, self, a, b) => { var d = ED(self); return new RString(d.Gen != null ? "#<Enumerator: #<Enumerator::Generator>:each>" : $"#<Enumerator: {it.Inspect(d.Recv)}:{d.Meth}{(d.Args.Length > 0 ? "(" + string.Join(", ", d.Args.Select(it.Inspect)) + ")" : "")}>"); });
        Alias(N, "to_s", "inspect");
        Def(N, "+", 1, (it, self, a, b) => { var x = it.ToList(self).Concat(it.ToList(a[0])).ToList(); return it.MakeEnumerator(new RArray(x), "each", Array.Empty<object?>()); });

        // Lazy
        LazyData LD(object? s) => (LazyData)((EnumData)((RObject)s!).Data!).Extra!;
        object Chain(object? s, Func<object?, (bool, object?, bool)> op) { var d = LD(s); var ops = new List<Func<object?, (bool, object?, bool)>>(d.Ops) { op }; return it0.MakeLazy(d.Src, ops); }
        Def(LazyClass, "map", 0, (it, self, a, b) => Chain(self, x => (true, it.Y1(b!, x), false))); Alias(LazyClass, "collect", "map");
        Def(LazyClass, "select", 0, (it, self, a, b) => Chain(self, x => (Truthy(it.Y1(b!, x)), x, false))); Alias(LazyClass, "filter", "select");
        Def(LazyClass, "reject", 0, (it, self, a, b) => Chain(self, x => (!Truthy(it.Y1(b!, x)), x, false)));
        Def(LazyClass, "take_while", 0, (it, self, a, b) => Chain(self, x => Truthy(it.Y1(b!, x)) ? (true, x, false) : (false, x, true)));
        Def(LazyClass, "take", 1, (it, self, a, b) => { var n = it.ToInt(a[0]); long c = 0; var d = LD(self); var ops = new List<Func<object?, (bool, object?, bool)>>(d.Ops) { x => { c++; return c > n ? (false, x, true) : (true, x, c >= n); } }; return it.MakeLazy(d.Src, ops, n == 0); });
        Def(LazyClass, "filter_map", 0, (it, self, a, b) => Chain(self, x => { var v = it.Y1(b!, x); return (Truthy(v), v, false); }));
        Def(LazyClass, "with_index", -1, (it, self, a, b) => { long i = a.Length > 0 && a[0] != null ? it.ToInt(a[0]) : 0; return Chain(self, x => (true, b == null ? Pair(x, i++) : it.Y2(b, x, i++), false)); });
        Def(LazyClass, "force", -1, (it, self, a, b) => it.A(it.ToList(self))); Alias(LazyClass, "to_a", "force");
        Def(LazyClass, "first", -1, (it, self, a, b) => { if (a.Length == 0) { object? r = null; it.Iterate(self, x => { r = x; return false; }); return r; } var n = (int)it.ToInt(a[0]); var l = new List<object?>(); if (n > 0) it.Iterate(self, x => { l.Add(x); return l.Count < n; }); return new RArray(l); });
        Def(LazyClass, "lazy", 0, (it, self, a, b) => self);
        Def(LazyClass, "eager", 0, (it, self, a, b) => it.A(it.ToList(self)));
        Def(LazyClass, "each", 0, (it, self, a, b) => { it.Iterate(self, x => { it.Y1(b!, x); return true; }); return self; });
    }
    public sealed class LazyData { public object? Src; public List<Func<object?, (bool keep, object? val, bool stop)>> Ops = new(); public bool Empty; }
    public object MakeLazy(object? src, List<Func<object?, (bool keep, object? val, bool stop)>> ops, bool empty = false)
    {
        var ld = new LazyData { Src = src, Ops = ops, Empty = empty };
        return new RObject(LazyClass) { Data = new EnumData { Gen = (it, f) => { if (ld.Empty) return null; it.Iterate(ld.Src, x => { var cur = x; foreach (var op in ld.Ops) { var (keep, val, stop) = op(cur); if (!keep) return !stop; cur = val; if (stop) { f(cur); return false; } } return f(cur); }); return null; }, Extra = ld } };
    }
    private object WrapEnum(EnumData d) => new RObject(EnumeratorClass) { Data = new EnumData { Recv = d.Recv, Meth = d.Meth, Args = d.Args, Gen = d.Gen } };

    private object? MinMax(List<object?> l, object?[] a, RProc? b, int dir)
    {
        Comparison<object?> cmp = b == null ? (x, y) => Cmp(x, y) : (x, y) => (int)Math.Sign(ToDouble(Y2(b, x, y)));
        if (a.Length > 0 && a[0] is long n) { var s = MergeSort(l, (x, y) => dir * -cmp(x, y) * -1 * -1); return new RArray(s.Take((int)n)); }
        if (l.Count == 0) return null;
        var best = l[0];
        for (var i = 1; i < l.Count; i++) { Tick(); var c = cmp(l[i], best); if (dir < 0 ? c < 0 : c > 0) best = l[i]; }
        return best;
    }
    private object? MinMaxBy(List<object?> l, object?[] a, RProc b, int dir)
    {
        if (a.Length > 0 && a[0] is long n) { var keyed = l.Select(x => Pair(Y1(b, x), x)).ToList<object?>(); var s = MergeSort(keyed, (p, q) => -dir * Cmp(((RArray)p!).L[0], ((RArray)q!).L[0]) * -1 * (dir < 0 ? 1 : -1) * (dir < 0 ? 1 : 1)); return new RArray(s.Take((int)n).Select(p => ((RArray)p!).L[1])); }
        if (l.Count == 0) return null;
        object? best = l[0], bk = Y1(b, l[0]);
        for (var i = 1; i < l.Count; i++) { var k = Y1(b, l[i]); var c = Cmp(k, bk); if (dir < 0 ? c < 0 : c > 0) { best = l[i]; bk = k; } }
        return best;
    }
    private List<object?> Chunk(List<object?> l, Func<object?, object?, bool> together)
    {
        var res = new List<object?>(); if (l.Count == 0) return res;
        var cur = new List<object?> { l[0] };
        for (var i = 1; i < l.Count; i++) { if (together(l[i - 1], l[i])) cur.Add(l[i]); else { res.Add(new RArray(cur)); cur = new List<object?> { l[i] }; } }
        res.Add(new RArray(cur)); return res;
    }
    private List<object?> Uniq(List<object?> l, RProc? b)
    {
        var seen = new RHash(); var r = new List<object?>();
        foreach (var x in l) { var k = b != null ? Y1(b, x) : x; if (!seen.TryGet(k, out _)) { seen.Set(k, True); r.Add(x); } }
        return r;
    }

    // ------------------------------------------------------------ Array
    private RArray Ra(object? o) => (RArray)o!;
    private object? Aref(RArray ar, object?[] a)
    {
        var l = ar.L;
        if (a.Length == 2) { var st = NormIdx(ToInt(a[0]), l.Count); var n = (int)ToInt(a[1]); if (st < 0 || st > l.Count || n < 0) return null; return new RArray(l.GetRange(st, Math.Min(n, l.Count - st))); }
        switch (a[0])
        {
            case long i: { var k = NormIdx(i, l.Count); return k >= 0 && k < l.Count ? l[k] : null; }
            case double d: { var k = NormIdx((long)d, l.Count); return k >= 0 && k < l.Count ? l[k] : null; }
            case RRange r: { if (!RangeBounds(r, l.Count, out var st, out var n)) return null; return new RArray(l.GetRange(st, n)); }
        }
        throw TypeError($"no implicit conversion of {ClassOf(a[0]).Name} into Integer");
    }

    private IEnumerable<object?> Flatten(IEnumerable<object?> src, int depth)
    {
        var res = new List<object?>(); FlattenInto(src, depth, res); return res;
    }
    private void FlattenInto(IEnumerable<object?> src, int depth, List<object?> res)
    {
        EnterCall();
        try
        {
            foreach (var x in src)
            {
                Tick();
                if (x is RArray ar && depth != 0) { if (_flattening.Contains(ar)) throw ArgError("tried to flatten recursive array"); _flattening.Add(ar); try { FlattenInto(ar.L, depth - 1, res); } finally { _flattening.Remove(ar); } }
                else res.Add(x);
            }
        }
        finally { ExitCall(); }
    }
    private readonly HashSet<RArray> _flattening = new(ReferenceEqualityComparer.Instance as IEqualityComparer<RArray>);

    private string JoinArr(RArray a, string sep, int depth = 0)
    {
        if (depth > 50) throw ArgError("recursive array join");
        var sb = new StringBuilder(); var first = true;
        foreach (var x in a.L) { if (!first) sb.Append(sep); first = false; sb.Append(x is RArray ia ? JoinArr(ia, sep, depth + 1) : ToStr(x)); }
        return sb.ToString();
    }

    private void InitArray()
    {
        var A_ = ArrayClass;
        DefS(A_, "new", -1, (it, self, a, b) =>
        {
            var r = new RArray();
            if (a.Length == 0) return r;
            if (a[0] is RArray src) return new RArray(src.L);
            var n0 = it.ToInt(a[0]); if (n0 < 0) throw it.ArgError("negative array size");
            if (n0 > 50_000_000) throw it.MakeError(it.NoMemoryErrorClass, "failed to allocate memory"); var n = (int)n0;
            if (n > 50_000_000) throw it.MakeError(it.NoMemoryErrorClass, "failed to allocate memory");
            for (var i = 0; i < n; i++) r.L.Add(b != null ? it.Y1(b, (long)i) : (a.Length > 1 ? a[1] : null));
            return r;
        });
        DefS(A_, "[]", -1, (it, self, a, b) => new RArray(new List<object?>(a)));
        DefS(A_, "try_convert", 1, (it, self, a, b) => a[0] as RArray);
        Def(A_, "[]", -1, (it, self, a, b) => it.Aref(it.Ra(self), a)); Alias(A_, "slice", "[]");
        Def(A_, "[]=", -1, (it, self, a, b) =>
        {
            it.CheckFrozen(self); var l = it.Ra(self).L; var val = a[^1];
            if (a.Length == 3 || a[0] is RRange)
            {
                int st, n;
                if (a.Length == 3) { st = NormIdx(it.ToInt(a[0]), l.Count); n = (int)it.ToInt(a[1]); if (st < 0) throw it.IndexError($"index {it.ToInt(a[0])} too small for array"); }
                else { var r = (RRange)a[0]!; st = r.Begin == null ? 0 : NormIdx(it.ToInt(r.Begin), l.Count); var e = r.End == null ? l.Count - 1 : NormIdx(it.ToInt(r.End), l.Count); if (r.Exclusive && r.End != null) e--; n = Math.Max(0, e - st + 1); if (st < 0) throw it.MakeError(it.RangeErrorClass, $"{it.Inspect(r)} out of range"); }
                while (l.Count < st) l.Add(null);
                n = Math.Min(n, l.Count - st); l.RemoveRange(st, n);
                if (val is RArray va) l.InsertRange(st, va.L.ToList()); else l.Insert(st, val);
                return val;
            }
            var il = it.ToInt(a[0]); if (il > 50_000_000) throw it.IndexError($"index {il} too big"); var i = NormIdx(il, l.Count);
            if (i < 0) throw it.IndexError($"index {it.ToInt(a[0])} too small for array; minimum: -{l.Count}");
            if (i > 50_000_000) throw it.MakeError(it.NoMemoryErrorClass, "failed to allocate memory");
            while (l.Count <= i) l.Add(null);
            l[i] = val; return val;
        });
        Def(A_, "at", 1, (it, self, a, b) => it.Aref(it.Ra(self), a));
        Def(A_, "dig", -1, (it, self, a, b) => { var v = it.Aref(it.Ra(self), new[] { a[0] }); return a.Length == 1 || v == null ? v : it.Send(v, "dig", a.Skip(1).ToArray()); });
        Def(A_, "fetch", -1, (it, self, a, b) => { var l = it.Ra(self).L; var i = it.ToInt(a[0]); var k = NormIdx(i, l.Count); if (k >= 0 && k < l.Count) return l[k]; if (b != null) return it.Y1(b, a[0]); if (a.Length > 1) return a[1]; throw it.IndexError($"index {i} outside of array bounds: {-l.Count}...{l.Count}"); });
        Def(A_, "values_at", -1, (it, self, a, b) => new RArray(a.Select(x => it.Aref(it.Ra(self), new[] { x }))));
        Def(A_, "first", -1, (it, self, a, b) => { var l = it.Ra(self).L; if (a.Length == 0) return l.Count > 0 ? l[0] : null; var n = (int)it.ToInt(a[0]); if (n < 0) throw it.ArgError("negative array size"); return new RArray(l.Take(n)); });
        Def(A_, "last", -1, (it, self, a, b) => { var l = it.Ra(self).L; if (a.Length == 0) return l.Count > 0 ? l[^1] : null; var n = (int)it.ToInt(a[0]); if (n < 0) throw it.ArgError("negative array size"); return new RArray(l.Skip(Math.Max(0, l.Count - n))); });
        Def(A_, "push", -1, (it, self, a, b) => { it.CheckFrozen(self); it.Ra(self).L.AddRange(a); return self; }); Alias(A_, "append", "push");
        Def(A_, "<<", 1, (it, self, a, b) => { it.CheckFrozen(self); it.Ra(self).L.Add(a[0]); return self; });
        Def(A_, "pop", -1, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; if (a.Length > 0) { var n = Math.Min((int)it.ToInt(a[0]), l.Count); var r = l.GetRange(l.Count - n, n); l.RemoveRange(l.Count - n, n); return new RArray(r); } if (l.Count == 0) return null; var x = l[^1]; l.RemoveAt(l.Count - 1); return x; });
        Def(A_, "shift", -1, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; if (a.Length > 0) { var n = Math.Min((int)it.ToInt(a[0]), l.Count); var r = l.GetRange(0, n); l.RemoveRange(0, n); return new RArray(r); } if (l.Count == 0) return null; var x = l[0]; l.RemoveAt(0); return x; });
        Def(A_, "unshift", -1, (it, self, a, b) => { it.CheckFrozen(self); it.Ra(self).L.InsertRange(0, a); return self; }); Alias(A_, "prepend", "unshift");
        Def(A_, "insert", -1, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var i = (int)it.ToInt(a[0]); if (i < 0) i += l.Count + 1; if (i < 0) throw it.IndexError("index out of array"); while (l.Count < i) l.Add(null); l.InsertRange(i, a.Skip(1)); return self; });
        Def(A_, "concat", -1, (it, self, a, b) => { it.CheckFrozen(self); foreach (var x in a) it.Ra(self).L.AddRange(it.ToAry(x).L.ToList()); return self; });
        Def(A_, "+", 1, (it, self, a, b) => { if (a[0] is not RArray o) throw it.TypeError($"no implicit conversion of {it.ClassOf(a[0]).Name} into Array"); return new RArray(it.Ra(self).L.Concat(o.L)); });
        Def(A_, "-", 1, (it, self, a, b) => { var o = new RHash(); foreach (var x in it.ToAry(a[0]).L) o.Set(x, True); return new RArray(it.Ra(self).L.Where(x => !o.TryGet(x, out _))); }); Alias(A_, "difference", "-");
        Def(A_, "*", 1, (it, self, a, b) => { if (a[0] is RString s) return new RString(it.JoinArr(it.Ra(self), s.Value)); var n = it.ToInt(a[0]); if (n < 0) throw it.ArgError("negative argument"); if (n * it.Ra(self).L.Count > 50_000_000) throw it.MakeError(it.NoMemoryErrorClass, "failed to allocate memory"); var r = new List<object?>(); for (long i = 0; i < n; i++) r.AddRange(it.Ra(self).L); return new RArray(r); });
        Def(A_, "&", 1, (it, self, a, b) => { var o = new RHash(); foreach (var x in it.ToAry(a[0]).L) o.Set(x, True); return new RArray(it.Uniq(it.Ra(self).L.Where(x => o.TryGet(x, out _)).ToList(), null)); }); Alias(A_, "intersection", "&");
        Def(A_, "|", 1, (it, self, a, b) => new RArray(it.Uniq(it.Ra(self).L.Concat(it.ToAry(a[0]).L).ToList(), null))); Alias(A_, "union", "|");
        Def(A_, "intersect?", 1, (it, self, a, b) => { var o = new RHash(); foreach (var x in it.ToAry(a[0]).L) o.Set(x, True); return Bool(it.Ra(self).L.Any(x => o.TryGet(x, out _))); });
        Def(A_, "<=>", 1, (it, self, a, b) => { if (a[0] is not RArray o) return null; var l = it.Ra(self).L; for (var i = 0; i < Math.Min(l.Count, o.L.Count); i++) { var c = it.Send(l[i], "<=>", o.L[i]); if (c is not long cl || cl != 0) return c; } return (long)l.Count.CompareTo(o.L.Count); });
        Def(A_, "==", 1, (it, self, a, b) => { if (ReferenceEquals(self, a[0])) return True; if (a[0] is not RArray o) return False; var l = it.Ra(self).L; if (l.Count != o.L.Count) return False; for (var i = 0; i < l.Count; i++) if (!it.Equal(l[i], o.L[i])) return False; return True; });
        Def(A_, "eql?", 1, (it, self, a, b) => Bool(a[0] is RArray o && it.KeyEql(self, o)));
        Def(A_, "hash", 0, (it, self, a, b) => (long)it.KeyHash(self));
        Def(A_, "length", 0, (it, self, a, b) => (long)it.Ra(self).L.Count); Alias(A_, "size", "length");
        Def(A_, "empty?", 0, (it, self, a, b) => Bool(it.Ra(self).L.Count == 0));
        Def(A_, "each", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "each", a); var l = it.Ra(self).L; for (var i = 0; i < l.Count; i++) { it.Tick(); it.Y1(b, l[i]); } return self; });
        Def(A_, "each_index", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "each_index", a); var l = it.Ra(self).L; for (var i = 0; i < l.Count; i++) { it.Tick(); it.Y1(b, (long)i); } return self; });
        Def(A_, "reverse_each", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "reverse_each", a); var l = it.Ra(self).L; for (var i = l.Count - 1; i >= 0; i--) { it.Tick(); if (i < l.Count) it.Y1(b, l[i]); } return self; });
        Def(A_, "map!", 0, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; for (var i = 0; i < l.Count; i++) l[i] = it.Y1(b!, l[i]); return self; }); Alias(A_, "collect!", "map!");
        Def(A_, "select!", 0, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var n = l.Count; var k = l.Where(x => Truthy(it.Y1(b!, x))).ToList(); l.Clear(); l.AddRange(k); return k.Count == n ? null : self; }); Alias(A_, "filter!", "select!");
        Def(A_, "keep_if", 0, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var k = l.Where(x => Truthy(it.Y1(b!, x))).ToList(); l.Clear(); l.AddRange(k); return self; });
        Def(A_, "reject!", 0, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var n = l.Count; var k = l.Where(x => !Truthy(it.Y1(b!, x))).ToList(); l.Clear(); l.AddRange(k); return k.Count == n ? null : self; });
        Def(A_, "delete_if", 0, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var k = l.Where(x => !Truthy(it.Y1(b!, x))).ToList(); l.Clear(); l.AddRange(k); return self; });
        Def(A_, "delete", 1, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; object? found = null; var any = false; for (var i = l.Count - 1; i >= 0; i--) if (it.Equal(l[i], a[0])) { found = l[i]; any = true; l.RemoveAt(i); } return any ? found : (b != null ? it.Y1(b, a[0]) : null); });
        Def(A_, "delete_at", 1, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var i = NormIdx(it.ToInt(a[0]), l.Count); if (i < 0 || i >= l.Count) return null; var x = l[i]; l.RemoveAt(i); return x; });
        Def(A_, "slice!", -1, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var r = it.Aref(it.Ra(self), a); if (a.Length == 1 && a[0] is long i) { var k = NormIdx(i, l.Count); if (k >= 0 && k < l.Count) l.RemoveAt(k); } else if (r is RArray ra) { int st; if (a.Length == 2) st = NormIdx(it.ToInt(a[0]), l.Count); else it.RangeBounds((RRange)a[0]!, l.Count, out st, out _); l.RemoveRange(st, ra.L.Count); } return r; });
        Def(A_, "compact", 0, (it, self, a, b) => new RArray(it.Ra(self).L.Where(x => x != null)));
        Def(A_, "compact!", 0, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var n = l.RemoveAll(x => x == null); return n == 0 ? null : self; });
        Def(A_, "flatten", -1, (it, self, a, b) => new RArray(it.Flatten(it.Ra(self).L, a.Length > 0 && a[0] != null ? (int)it.ToInt(a[0]) : -1).ToList()));
        Def(A_, "flatten!", -1, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var n = it.Flatten(l, a.Length > 0 && a[0] != null ? (int)it.ToInt(a[0]) : -1).ToList(); var ch = n.Count != l.Count || l.Any(x => x is RArray); l.Clear(); l.AddRange(n); return ch ? self : null; });
        Def(A_, "uniq!", 0, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var u = it.Uniq(l, b); var ch = u.Count != l.Count; l.Clear(); l.AddRange(u); return ch ? self : null; });
        Def(A_, "reverse", 0, (it, self, a, b) => { var r = it.Ra(self).L.ToList(); r.Reverse(); return new RArray(r); });
        Def(A_, "reverse!", 0, (it, self, a, b) => { it.CheckFrozen(self); it.Ra(self).L.Reverse(); return self; });
        Def(A_, "rotate", -1, (it, self, a, b) => { var l = it.Ra(self).L; if (l.Count == 0) return new RArray(); var n = (int)(((a.Length > 0 ? it.ToInt(a[0]) : 1) % l.Count + l.Count) % l.Count); return new RArray(l.Skip(n).Concat(l.Take(n))); });
        Def(A_, "rotate!", -1, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; if (l.Count == 0) return self; var n = (int)(((a.Length > 0 ? it.ToInt(a[0]) : 1) % l.Count + l.Count) % l.Count); var r = l.Skip(n).Concat(l.Take(n)).ToList(); l.Clear(); l.AddRange(r); return self; });
        Def(A_, "sort!", 0, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var s = it.SortList(l, b); l.Clear(); l.AddRange(s); return self; });
        Def(A_, "sort_by!", 0, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; var s = ((RArray)it.Send(self, "sort_by", Array.Empty<object?>(), b)).L.ToList(); l.Clear(); l.AddRange(s); return self; });
        Def(A_, "shuffle", -1, (it, self, a, b) => { var l = it.Ra(self).L.ToList(); for (var i = l.Count - 1; i > 0; i--) { var j = it._rng.Next(i + 1); (l[i], l[j]) = (l[j], l[i]); } return new RArray(l); });
        Def(A_, "shuffle!", -1, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; for (var i = l.Count - 1; i > 0; i--) { var j = it._rng.Next(i + 1); (l[i], l[j]) = (l[j], l[i]); } return self; });
        Def(A_, "sample", -1, (it, self, a, b) => { var l = it.Ra(self).L; if (a.Length > 0 && a[0] is long n) return new RArray(l.OrderBy(_ => it._rng.Next()).Take((int)n)); return l.Count == 0 ? null : l[it._rng.Next(l.Count)]; });
        Def(A_, "join", -1, (it, self, a, b) => new RString(it.JoinArr(it.Ra(self), a.Length > 0 && a[0] != null ? it.RStr(a[0]).Value : "")));
        Def(A_, "to_a", 0, (it, self, a, b) => self); Def(A_, "to_ary", 0, (it, self, a, b) => self); Def(A_, "entries", 0, (it, self, a, b) => new RArray(it.Ra(self).L));
        Def(A_, "index", -1, (it, self, a, b) => { var l = it.Ra(self).L; for (var i = 0; i < l.Count; i++) if (a.Length > 0 ? it.Equal(l[i], a[0]) : Truthy(it.Y1(b!, l[i]))) return (long)i; return null; }); Alias(A_, "find_index", "index");
        Def(A_, "rindex", -1, (it, self, a, b) => { var l = it.Ra(self).L; for (var i = l.Count - 1; i >= 0; i--) if (a.Length > 0 ? it.Equal(l[i], a[0]) : Truthy(it.Y1(b!, l[i]))) return (long)i; return null; });
        Def(A_, "include?", 1, (it, self, a, b) => { foreach (var x in it.Ra(self).L) if (it.Equal(x, a[0])) return True; return False; }); Alias(A_, "member?", "include?");
        Def(A_, "clear", 0, (it, self, a, b) => { it.CheckFrozen(self); it.Ra(self).L.Clear(); return self; });
        Def(A_, "replace", 1, (it, self, a, b) => { it.CheckFrozen(self); var n = it.ToAry(a[0]).L.ToList(); it.Ra(self).L.Clear(); it.Ra(self).L.AddRange(n); return self; }); Alias(A_, "initialize_copy", "replace");
        Def(A_, "fill", -1, (it, self, a, b) => { it.CheckFrozen(self); var l = it.Ra(self).L; if (b != null) { var st = a.Length > 0 ? (int)it.ToInt(a[0]) : 0; var n = a.Length > 1 ? (int)it.ToInt(a[1]) : l.Count - st; while (l.Count < st + n) l.Add(null); for (var i = st; i < st + n; i++) l[i] = it.Y1(b, (long)i); return self; } var v = a[0]; var s2 = a.Length > 1 ? (int)it.ToInt(a[1]) : 0; var n2 = a.Length > 2 ? (int)it.ToInt(a[2]) : l.Count - s2; while (l.Count < s2 + n2) l.Add(null); for (var i = s2; i < s2 + n2; i++) l[i] = v; return self; });
        Def(A_, "take", 1, (it, self, a, b) => { var n = (int)it.ToInt(a[0]); if (n < 0) throw it.ArgError("attempt to take negative size"); return new RArray(it.Ra(self).L.Take(n)); });
        Def(A_, "drop", 1, (it, self, a, b) => { var n = (int)it.ToInt(a[0]); if (n < 0) throw it.ArgError("attempt to drop negative size"); return new RArray(it.Ra(self).L.Skip(n)); });
        Def(A_, "assoc", 1, (it, self, a, b) => it.Ra(self).L.FirstOrDefault(x => x is RArray p && p.L.Count > 0 && it.Equal(p.L[0], a[0])));
        Def(A_, "rassoc", 1, (it, self, a, b) => it.Ra(self).L.FirstOrDefault(x => x is RArray p && p.L.Count > 1 && it.Equal(p.L[1], a[0])));
        Def(A_, "transpose", 0, (it, self, a, b) => { var l = it.Ra(self).L; if (l.Count == 0) return new RArray(); var w = it.ToAry(l[0]).L.Count; var r = new List<object?>(); for (var i = 0; i < w; i++) r.Add(new RArray(l.Select(row => { var rr = it.ToAry(row).L; if (rr.Count != w) throw it.IndexError($"element size differs ({rr.Count} should be {w})"); return rr[i]; }))); return new RArray(r); });
        Def(A_, "product", -1, (it, self, a, b) => { IEnumerable<List<object?>> acc = it.Ra(self).L.Select(x => new List<object?> { x }); foreach (var o in a) { var ol = it.ToAry(o).L; acc = acc.SelectMany(p => ol.Select(y => new List<object?>(p) { y })).ToList(); } return new RArray(acc.Select(p => (object?)new RArray(p))); });
        Def(A_, "combination", 1, (it, self, a, b) => { var l = it.Ra(self).L; var k = (int)it.ToInt(a[0]); var res = new List<object?>(); void Rec(int st, List<object?> cur) { if (cur.Count == k) { res.Add(new RArray(new List<object?>(cur))); return; } for (var i = st; i < l.Count; i++) { cur.Add(l[i]); Rec(i + 1, cur); cur.RemoveAt(cur.Count - 1); } } if (k >= 0 && k <= l.Count) Rec(0, new List<object?>()); if (b != null) { foreach (var x in res) it.Y1(b, x); return self; } return it.MakeEnumerator(new RArray(res), "each", Array.Empty<object?>()); });
        Def(A_, "permutation", -1, (it, self, a, b) => { var l = it.Ra(self).L; var k = a.Length > 0 ? (int)it.ToInt(a[0]) : l.Count; var res = new List<object?>(); var used = new bool[l.Count]; void Rec(List<object?> cur) { if (cur.Count == k) { res.Add(new RArray(new List<object?>(cur))); return; } for (var i = 0; i < l.Count; i++) { if (used[i]) continue; used[i] = true; cur.Add(l[i]); Rec(cur); cur.RemoveAt(cur.Count - 1); used[i] = false; } } if (k >= 0 && k <= l.Count) Rec(new List<object?>()); if (b != null) { foreach (var x in res) it.Y1(b, x); return self; } return it.MakeEnumerator(new RArray(res), "each", Array.Empty<object?>()); });
        Def(A_, "bsearch", 0, (it, self, a, b) => { var l = it.Ra(self).L; int lo = 0, hi = l.Count; while (lo < hi) { var mid = (lo + hi) / 2; var r = it.Y1(b!, l[mid]); if (r is true || (r is long z && z == 0)) { if (r is long) return l[mid]; hi = mid; } else if (r is long q && q < 0) hi = mid; else lo = mid + 1; } return lo < l.Count && Truthy(it.Y1(b!, l[lo])) ? l[lo] : null; });
        Def(A_, "pack", 1, (it, self, a, b) => it.Pack(it.Ra(self), it.RStr(a[0]).Value));
        Def(A_, "freeze", 0, (it, self, a, b) => { it.Ra(self).Frozen = true; return self; }); Def(A_, "frozen?", 0, (it, self, a, b) => Bool(it.Ra(self).Frozen));
        Def(A_, "sum", -1, (it, self, a, b) => it.Sum(it.Ra(self).L, a.Length > 0 ? a[0] : 0L, b));
        Def(A_, "min", -1, (it, self, a, b) => it.MinMax(it.Ra(self).L, a, b, -1)); Def(A_, "max", -1, (it, self, a, b) => it.MinMax(it.Ra(self).L, a, b, 1));
        Def(A_, "sort", 0, (it, self, a, b) => new RArray(it.SortList(it.Ra(self).L, b)));
        Def(A_, "filter_map", 0, (it, self, a, b) => { var r = new List<object?>(); foreach (var x in it.Ra(self).L.ToList()) { var v = it.Y1(b!, x); if (Truthy(v)) r.Add(v); } return new RArray(r); });
        Def(A_, "inspect", 0, (it, self, a, b) => new RString(it.Inspect(self))); Alias(A_, "to_s", "inspect");
        Def(A_, "to_h", 0, (it, self, a, b) => { var h = new RHash(); foreach (var x in it.Ra(self).L) { var p = b != null ? it.Y1(b, x) : x; if (p is not RArray pa || pa.L.Count != 2) throw it.TypeError($"wrong element type {it.ClassOf(p).Name} (expected array)"); h.Set(pa.L[0], pa.L[1]); } return h; });
        Def(A_, "map", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "map", a); var l = it.Ra(self).L; var r = new List<object?>(l.Count); for (var i = 0; i < l.Count; i++) { it.Tick(); r.Add(it.Y1(b, l[i])); } return new RArray(r); }); Alias(A_, "collect", "map");
        Def(A_, "select", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "select", a); var l = it.Ra(self).L; var r = new List<object?>(); for (var i = 0; i < l.Count; i++) { it.Tick(); if (Truthy(it.Y1(b, l[i]))) r.Add(l[i]); } return new RArray(r); }); Alias(A_, "filter", "select");
        Def(A_, "none?", -1, (it, self, a, b) => { foreach (var x in it.Ra(self).L.ToList()) if (a.Length > 0 ? Truthy(it.Send(a[0], "===", x)) : b != null ? Truthy(it.Y1(b, x)) : Truthy(x)) return False; return True; });
        Def(A_, "cycle", -1, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "cycle", a); var l = it.Ra(self).L; if (l.Count == 0) return null; if (a.Length > 0 && a[0] != null) { var n = it.ToInt(a[0]); for (long k = 0; k < n; k++) foreach (var x in l.ToList()) it.Y1(b, x); return null; } while (true) foreach (var x in l.ToList()) { it.Tick(); it.Y1(b, x); } });
    }

    private object? Pack(RArray arr, string fmt)
    {
        var bytes = new List<byte>(); var idx = 0;
        for (var i = 0; i < fmt.Length; i++)
        {
            var c = fmt[i]; if (char.IsWhiteSpace(c)) continue;
            var count = 1; var star = false;
            if (i + 1 < fmt.Length && fmt[i + 1] == '*') { star = true; i++; } else { var st = i + 1; var j = st; while (j < fmt.Length && char.IsDigit(fmt[j])) j++; if (j > st) { count = int.Parse(fmt.AsSpan(st, j - st)); i = j - 1; } }
            switch (c)
            {
                case 'C': case 'c': { var n = star ? arr.L.Count - idx : count; for (var k = 0; k < n; k++) bytes.Add((byte)ToInt(arr.L[idx++])); break; }
                case 'U': { var n = star ? arr.L.Count - idx : count; for (var k = 0; k < n; k++) bytes.AddRange(Encoding.UTF8.GetBytes(char.ConvertFromUtf32((int)ToInt(arr.L[idx++])))); break; }
                case 'a': case 'A': { var s = RStr(arr.L[idx++]); var raw = s.ToBytes(); var n = star ? raw.Length : count; for (var k = 0; k < n; k++) bytes.Add(k < raw.Length ? raw[k] : (byte)(c == 'A' ? ' ' : 0)); break; }
                case 'N': case 'n': case 'V': case 'v': case 'L': case 'l': case 'S': case 's':
                {
                    var size = c is 'N' or 'V' or 'L' or 'l' ? 4 : 2; var be = c is 'N' or 'n'; var n = star ? arr.L.Count - idx : count;
                    for (var k = 0; k < n; k++) { var v = ToInt(arr.L[idx++]); for (var q = 0; q < size; q++) { var sh = be ? (size - 1 - q) * 8 : q * 8; bytes.Add((byte)((v >> sh) & 0xFF)); } }
                    break;
                }
                case 'm': { var s = RStr(arr.L[idx++]); var b64 = Convert.ToBase64String(s.ToBytes()); bytes.AddRange(Encoding.ASCII.GetBytes(b64)); break; }
                default: throw ArgError($"unsupported pack directive '{c}'");
            }
        }
        return RString.FromBytes(bytes.ToArray(), true);
    }

    // ------------------------------------------------------------ Hash
    private RHash Rh(object? o) => (RHash)o!;
    private object? HashGet(RHash h, object? k)
    {
        if (h.TryGet(k, out var v)) return v;
        if (h.DefaultProc != null) return CallProcFull(h.DefaultProc, new[] { (object?)h, k }, null);
        return h.Default;
    }
    private RHash NewLike(RHash h) { var n = new RHash { CompareById = h.CompareById }; return n; }

    private void InitHash()
    {
        var H = HashClass;
        DefS(H, "new", -1, (it, self, a, b) => { var h = new RHash(); if (b != null) h.DefaultProc = b; else if (a.Length > 0 && !(a[0] is RHash kw && a.Length == 1 && kw.Count > 0 && kw.TryGet(RSymbol.Get("capacity"), out _))) h.Default = a[0]; return h; });
        DefS(H, "[]", -1, (it, self, a, b) => { var h = new RHash(); if (a.Length == 1 && a[0] is RHash src) { foreach (var p in src.Pairs()) h.Set(p.Key, p.Value); } else if (a.Length == 1 && a[0] is RArray ar) { foreach (var p in ar.L) { var pa = (RArray)p!; h.Set(pa.L[0], pa.L.Count > 1 ? pa.L[1] : null); } } else { if (a.Length % 2 != 0) throw it.ArgError("odd number of arguments for Hash"); for (var i = 0; i < a.Length; i += 2) h.Set(a[i], a[i + 1]); } return h; });
        Def(H, "[]", 1, (it, self, a, b) => it.HashGet(it.Rh(self), a[0]));
        Def(H, "[]=", 2, (it, self, a, b) => { it.CheckFrozen(self); it.Rh(self).Set(a[0], a[1]); return a[1]; }); Alias(H, "store", "[]=");
        Def(H, "fetch", -1, (it, self, a, b) => { if (it.Rh(self).TryGet(a[0], out var v)) return v; if (b != null) return it.Y1(b, a[0]); if (a.Length > 1) return a[1]; throw it.MakeError(it.KeyErrorClass, $"key not found: {it.Inspect(a[0])}", new[] { self, a[0] }); });
        Def(H, "dig", -1, (it, self, a, b) => { var v = it.HashGet(it.Rh(self), a[0]); return a.Length == 1 || v == null ? v : it.Send(v, "dig", a.Skip(1).ToArray()); });
        Def(H, "key?", 1, (it, self, a, b) => Bool(it.Rh(self).TryGet(a[0], out _))); Alias(H, "has_key?", "key?"); Alias(H, "include?", "key?"); Alias(H, "member?", "key?");
        Def(H, "value?", 1, (it, self, a, b) => Bool(it.Rh(self).Pairs().Any(p => it.Equal(p.Value, a[0])))); Alias(H, "has_value?", "value?");
        Def(H, "key", 1, (it, self, a, b) => { foreach (var p in it.Rh(self).Pairs()) if (it.Equal(p.Value, a[0])) return p.Key; return null; });
        Def(H, "keys", 0, (it, self, a, b) => new RArray(it.Rh(self).Pairs().Select(p => p.Key)));
        Def(H, "values", 0, (it, self, a, b) => new RArray(it.Rh(self).Pairs().Select(p => p.Value)));
        Def(H, "values_at", -1, (it, self, a, b) => new RArray(a.Select(k => it.HashGet(it.Rh(self), k))));
        Def(H, "fetch_values", -1, (it, self, a, b) => new RArray(a.Select(k => it.Send(self, "fetch", new[] { k }, b))));
        Def(H, "length", 0, (it, self, a, b) => (long)it.Rh(self).Count); Alias(H, "size", "length"); Alias(H, "count_all", "length");
        Def(H, "count", -1, (it, self, a, b) => { if (b == null && a.Length == 0) return (long)it.Rh(self).Count; long n = 0; foreach (var p in it.Rh(self).Snapshot()) if (a.Length > 0 ? it.Equal(Pair(p.Key, p.Value), a[0]) : Truthy(it.Y1(b!, Pair(p.Key, p.Value)))) n++; return n; });
        Def(H, "empty?", 0, (it, self, a, b) => Bool(it.Rh(self).Count == 0));
        Def(H, "delete", 1, (it, self, a, b) => { it.CheckFrozen(self); if (it.Rh(self).Remove(a[0], out var old)) return old; return b != null ? it.Y1(b, a[0]) : null; });
        Def(H, "each", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "each", a); foreach (var p in it.Rh(self).Snapshot()) { it.Tick(); it.Y1(b, Pair(p.Key, p.Value)); } return self; }); Alias(H, "each_pair", "each");
        Def(H, "each_key", 0, (it, self, a, b) => { foreach (var p in it.Rh(self).Snapshot()) it.Y1(b!, p.Key); return self; });
        Def(H, "each_value", 0, (it, self, a, b) => { foreach (var p in it.Rh(self).Snapshot()) it.Y1(b!, p.Value); return self; });
        Def(H, "select", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "select", a); var r = it.NewLike(it.Rh(self)); foreach (var p in it.Rh(self).Snapshot()) if (Truthy(it.Y2(b, p.Key, p.Value))) r.Set(p.Key, p.Value); return r; }); Alias(H, "filter", "select");
        Def(H, "reject", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "reject", a); var r = it.NewLike(it.Rh(self)); foreach (var p in it.Rh(self).Snapshot()) if (!Truthy(it.Y2(b, p.Key, p.Value))) r.Set(p.Key, p.Value); return r; });
        Def(H, "select!", 0, (it, self, a, b) => { it.CheckFrozen(self); var h = it.Rh(self); var ch = false; foreach (var p in h.Snapshot()) if (!Truthy(it.Y2(b!, p.Key, p.Value))) { h.Remove(p.Key, out _); ch = true; } return ch ? self : null; }); Alias(H, "filter!", "select!");
        Def(H, "keep_if", 0, (it, self, a, b) => { it.CheckFrozen(self); var h = it.Rh(self); foreach (var p in h.Snapshot()) if (!Truthy(it.Y2(b!, p.Key, p.Value))) h.Remove(p.Key, out _); return self; });
        Def(H, "reject!", 0, (it, self, a, b) => { it.CheckFrozen(self); var h = it.Rh(self); var ch = false; foreach (var p in h.Snapshot()) if (Truthy(it.Y2(b!, p.Key, p.Value))) { h.Remove(p.Key, out _); ch = true; } return ch ? self : null; });
        Def(H, "delete_if", 0, (it, self, a, b) => { it.CheckFrozen(self); var h = it.Rh(self); foreach (var p in h.Snapshot()) if (Truthy(it.Y2(b!, p.Key, p.Value))) h.Remove(p.Key, out _); return self; });
        Def(H, "partition", 0, (it, self, a, b) => { var t = new List<object?>(); var f = new List<object?>(); foreach (var p in it.Rh(self).Snapshot()) (Truthy(it.Y2(b!, p.Key, p.Value)) ? t : f).Add(Pair(p.Key, p.Value)); return Pair(new RArray(t), new RArray(f)); });
        Def(H, "min_by", -1, (it, self, a, b) => it.MinMaxBy(it.ToList(self), a, b!, -1)); Def(H, "max_by", -1, (it, self, a, b) => it.MinMaxBy(it.ToList(self), a, b!, 1));
        Def(H, "sum", -1, (it, self, a, b) => it.Sum(it.ToList(self), a.Length > 0 ? a[0] : 0L, b));
        Def(H, "to_a", 0, (it, self, a, b) => new RArray(it.Rh(self).Pairs().Select(p => (object?)Pair(p.Key, p.Value))));
        Def(H, "to_h", 0, (it, self, a, b) => { if (b == null) return self; var r = new RHash(); foreach (var p in it.Rh(self).Snapshot()) { var v = it.Y2(b, p.Key, p.Value); var pa = (RArray)v!; r.Set(pa.L[0], pa.L[1]); } return r; });
        Def(H, "to_hash", 0, (it, self, a, b) => self);
        Def(H, "merge", -1, (it, self, a, b) => { var r = it.Rh(self).Dup(); foreach (var o in a) foreach (var p in it.Rh(o).Pairs()) { if (b != null && r.TryGet(p.Key, out var old)) r.Set(p.Key, it.CallProcFull(b, new[] { p.Key, old, p.Value }, null)); else r.Set(p.Key, p.Value); } return r; });
        Def(H, "merge!", -1, (it, self, a, b) => { it.CheckFrozen(self); var r = it.Rh(self); foreach (var o in a) foreach (var p in it.Rh(o).Snapshot()) { if (b != null && r.TryGet(p.Key, out var old)) r.Set(p.Key, it.CallProcFull(b, new[] { p.Key, old, p.Value }, null)); else r.Set(p.Key, p.Value); } return self; }); Alias(H, "update", "merge!");
        Def(H, "replace", 1, (it, self, a, b) => { it.CheckFrozen(self); var r = it.Rh(self); var s = it.Rh(a[0]).Snapshot(); r.Clear(); foreach (var p in s) r.Set(p.Key, p.Value); return self; }); Alias(H, "initialize_copy", "replace");
        Def(H, "clear", 0, (it, self, a, b) => { it.CheckFrozen(self); it.Rh(self).Clear(); return self; });
        Def(H, "invert", 0, (it, self, a, b) => { var r = new RHash(); foreach (var p in it.Rh(self).Pairs()) r.Set(p.Value, p.Key); return r; });
        Def(H, "default", -1, (it, self, a, b) => it.Rh(self).Default); Def(H, "default=", 1, (it, self, a, b) => { it.CheckFrozen(self); it.Rh(self).Default = a[0]; return a[0]; });
        Def(H, "default_proc", 0, (it, self, a, b) => it.Rh(self).DefaultProc);
        Def(H, "transform_values", 0, (it, self, a, b) => { var r = new RHash(); foreach (var p in it.Rh(self).Snapshot()) r.Set(p.Key, it.Y1(b!, p.Value)); return r; });
        Def(H, "transform_values!", 0, (it, self, a, b) => { it.CheckFrozen(self); var h = it.Rh(self); foreach (var p in h.Snapshot()) h.Set(p.Key, it.Y1(b!, p.Value)); return self; });
        Def(H, "transform_keys", -1, (it, self, a, b) => { var r = new RHash(); foreach (var p in it.Rh(self).Snapshot()) r.Set(a.Length > 0 && a[0] is RHash m && m.TryGet(p.Key, out var nk) ? nk : it.Y1(b!, p.Key), p.Value); return r; });
        Def(H, "transform_keys!", -1, (it, self, a, b) => { it.CheckFrozen(self); var h = it.Rh(self); var s = h.Snapshot(); h.Clear(); foreach (var p in s) h.Set(it.Y1(b!, p.Key), p.Value); return self; });
        Def(H, "compact", 0, (it, self, a, b) => { var r = new RHash(); foreach (var p in it.Rh(self).Pairs()) if (p.Value != null) r.Set(p.Key, p.Value); return r; });
        Def(H, "slice", -1, (it, self, a, b) => { var r = new RHash(); foreach (var k in a) if (it.Rh(self).TryGet(k, out var v)) r.Set(k, v); return r; });
        Def(H, "except", -1, (it, self, a, b) => { var r = it.Rh(self).Dup(); r.Default = null; r.DefaultProc = null; foreach (var k in a) r.Remove(k, out _); return r; });
        Def(H, "filter_map", 0, (it, self, a, b) => { var r = new List<object?>(); foreach (var p in it.Rh(self).Snapshot()) { var v = it.Y2(b!, p.Key, p.Value); if (Truthy(v)) r.Add(v); } return new RArray(r); });
        Def(H, "any?", -1, (it, self, a, b) => { if (b == null) return Bool(it.Rh(self).Count > 0); foreach (var p in it.Rh(self).Snapshot()) if (Truthy(it.Y2(b, p.Key, p.Value))) return True; return False; });
        Def(H, "all?", -1, (it, self, a, b) => { foreach (var p in it.Rh(self).Snapshot()) if (!Truthy(it.Y2(b!, p.Key, p.Value))) return False; return True; });
        Def(H, "find", 0, (it, self, a, b) => { foreach (var p in it.Rh(self).Snapshot()) if (Truthy(it.Y2(b!, p.Key, p.Value))) return Pair(p.Key, p.Value); return null; }); Alias(H, "detect", "find");
        Def(H, "sort_by", 0, (it, self, a, b) => { var keyed = it.Rh(self).Snapshot().Select(p => (object?)Pair(it.Y2(b!, p.Key, p.Value), Pair(p.Key, p.Value))).ToList(); return it.A(MergeSort(keyed, (p, q) => it.Cmp(((RArray)p!).L[0], ((RArray)q!).L[0])).Select(p => ((RArray)p!).L[1])); });
        Def(H, "map", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "map", a); var r = new List<object?>(); foreach (var p in it.Rh(self).Snapshot()) { it.Tick(); r.Add(it.Y1(b, Pair(p.Key, p.Value))); } return new RArray(r); }); Alias(H, "collect", "map");
        Def(H, "first", -1, (it, self, a, b) => { var l = it.Rh(self).Pairs().Select(p => (object?)Pair(p.Key, p.Value)); if (a.Length == 0) return l.FirstOrDefault(); return new RArray(l.Take((int)it.ToInt(a[0]))); });
        Def(H, "==", 1, (it, self, a, b) => { if (a[0] is not RHash o) return False; var h = it.Rh(self); if (h.Count != o.Count) return False; foreach (var p in h.Pairs()) { if (!o.TryGet(p.Key, out var v) || !it.Equal(p.Value, v)) return False; } return True; });
        Def(H, "eql?", 1, (it, self, a, b) => it.Send(self, "==", a[0]));
        Def(H, "hash", 0, (it, self, a, b) => (long)it.KeyHash(self));
        Def(H, "inspect", 0, (it, self, a, b) => new RString(it.Inspect(self))); Alias(H, "to_s", "inspect");
        Def(H, "freeze", 0, (it, self, a, b) => { it.Rh(self).Frozen = true; return self; }); Def(H, "frozen?", 0, (it, self, a, b) => Bool(it.Rh(self).Frozen));
        Def(H, "compare_by_identity", 0, (it, self, a, b) => { it.Rh(self).CompareById = true; it.Rh(self).Rehash(); return self; });
        Def(H, "rehash", 0, (it, self, a, b) => { it.Rh(self).Rehash(); return self; });
        Def(H, "shift", 0, (it, self, a, b) => { var h = it.Rh(self); var f = h.Pairs().FirstOrDefault(); if (h.Count == 0) return null; h.Remove(f.Key, out _); return Pair(f.Key, f.Value); });
        Def(H, "group_by", 0, (it, self, a, b) => { var r = new RHash(); foreach (var p in it.Rh(self).Snapshot()) { var k = it.Y2(b!, p.Key, p.Value); if (r.TryGet(k, out var v)) ((RArray)v!).L.Add(Pair(p.Key, p.Value)); else r.Set(k, new RArray(new List<object?> { Pair(p.Key, p.Value) })); } return r; });
        Def(H, "assoc", 1, (it, self, a, b) => it.Rh(self).TryGet(a[0], out var v) ? Pair(a[0], v) : null);
    }

    // ------------------------------------------------------------ Range
    private void InitRange()
    {
        var R = RangeClass;
        RRange Rr(object? o) => (RRange)o!;
        DefS(R, "new", -1, (it, self, a, b) => { if (a[0] != null && a[1] != null && it.Send(a[0], "<=>", a[1]) == null) throw it.ArgError("bad value for range"); return new RRange(a[0], a[1], a.Length > 2 && Truthy(a[2])); });
        Def(R, "begin", 0, (it, self, a, b) => Rr(self).Begin); Def(R, "end", 0, (it, self, a, b) => Rr(self).End);
        Def(R, "first", -1, (it, self, a, b) => { if (a.Length == 0) { if (Rr(self).Begin == null) throw it.MakeError(it.RangeErrorClass, "cannot get the first element of beginless range"); return Rr(self).Begin; } var n = (int)it.ToInt(a[0]); var l = new List<object?>(); if (n > 0) it.Iterate(self, x => { l.Add(x); return l.Count < n; }); return new RArray(l); });
        Def(R, "last", -1, (it, self, a, b) => { if (a.Length == 0) return Rr(self).End; var l = it.ToList(self); var n = (int)it.ToInt(a[0]); return new RArray(l.Skip(Math.Max(0, l.Count - n))); });
        Def(R, "min", -1, (it, self, a, b) => { var r = Rr(self); if (b != null || a.Length > 0) return it.MinMax(it.ToList(self), a, b, -1); if (r.End != null && r.Begin != null && it.Cmp(r.Begin, r.End) > 0) return null; return r.Begin; });
        Def(R, "max", -1, (it, self, a, b) => { var r = Rr(self); if (b != null || a.Length > 0) return it.MinMax(it.ToList(self), a, b, 1); if (r.Begin != null && it.Cmp(r.Begin, r.End) > 0) return null; if (r.Exclusive) { if (r.End is long e) return r.Begin is long bl && bl >= e ? null : (object)(e - 1); throw it.TypeError("cannot exclude non Integer end value"); } return r.End; });
        Def(R, "minmax", 0, (it, self, a, b) => Pair(it.Send(self, "min"), it.Send(self, "max")));
        Def(R, "exclude_end?", 0, (it, self, a, b) => Bool(Rr(self).Exclusive));
        Def(R, "each", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "each", a); it.IterateRange(Rr(self), x => { it.Y1(b, x); return true; }); return self; });
        Def(R, "reverse_each", 0, (it, self, a, b) => { var r = Rr(self); if (r.Begin is long bl && r.End is long el) { var e = r.Exclusive ? el - 1 : el; for (var i = e; i >= bl; i--) { it.Tick(); it.Y1(b!, i); } return self; } var l = it.ToList(self); for (var i = l.Count - 1; i >= 0; i--) it.Y1(b!, l[i]); return self; });
        Def(R, "size", 0, (it, self, a, b) => { var r = Rr(self); if (r.Begin is long bl) { if (r.End == null || r.End is double { } dd && double.IsPositiveInfinity(dd)) return double.PositiveInfinity; var e = r.End is long le ? le : (long)Math.Floor(it.ToDouble(r.End)); if (r.Exclusive && !(r.End is double d2 && d2 != Math.Floor(d2))) e--; return Math.Max(0L, e - bl + 1); } if (r.Begin is double) throw it.TypeError("can't iterate from Float"); return null; });
        Def(R, "count", -1, (it, self, a, b) => { if (a.Length == 0 && b == null && Rr(self).Begin is long) return it.Send(self, "size"); long n = 0; it.Iterate(self, x => { if (a.Length > 0 ? it.Equal(x, a[0]) : b == null || Truthy(it.Y1(b, x))) n++; return true; }); return n; });
        Def(R, "length", 0, (it, self, a, b) => it.Send(self, "size"));
        Func<RRange, object?, bool> cover = (r, v) =>
        {
            if (r.Begin != null) { var c = it0.Send(r.Begin, "<=>", v); if (c == null || (long)c > 0) return false; }
            if (r.End != null) { var c = it0.Send(v, "<=>", r.End); if (c == null) return false; var ci = (long)c; if (r.Exclusive ? ci >= 0 : ci > 0) return false; }
            return true;
        };
        Def(R, "include?", 1, (it, self, a, b) => Bool(cover(Rr(self), a[0]))); Alias(R, "member?", "include?"); Alias(R, "===", "include?");
        Def(R, "cover?", 1, (it, self, a, b) => { if (a[0] is RRange o) return Bool(o.Begin != null && cover(Rr(self), o.Begin) && (o.End == null ? Rr(self).End == null : cover(Rr(self), o.End) || (o.Exclusive && it.Equal(o.End, Rr(self).End)))); return Bool(cover(Rr(self), a[0])); });
        Def(R, "to_a", 0, (it, self, a, b) => { if (Rr(self).End == null) throw it.MakeError(it.RangeErrorClass, "cannot convert endless range to an array"); return new RArray(it.ToList(self).ToList()); }); Alias(R, "to_ary_", "to_a");
        Def(R, "sum", -1, (it, self, a, b) => { var r = Rr(self); if (b == null && r.Begin is long bl && r.End is long el && a.Length == 0) { var e = r.Exclusive ? el - 1 : el; if (e < bl) return 0L; return Normalize((BigInteger)(bl + e) * (e - bl + 1) / 2); } return it.Sum(it.ToList(self), a.Length > 0 ? a[0] : 0L, b); });
        Def(R, "step", -1, (it, self, a, b) =>
        {
            var r = Rr(self); var st = a.Length > 0 ? a[0] : 1L;
            if (it.ToDouble(st) == 0) throw it.ArgError("step can't be 0");
            if (b == null) { var l = new List<object?>(); it.StepRange(r, st, x => { l.Add(x); return true; }); return it.MakeEnumerator(new RArray(l), "each", Array.Empty<object?>()); }
            it.StepRange(r, st, x => { it.Y1(b, x); return true; }); return self;
        });
        Alias(R, "%", "step");
        Def(R, "==", 1, (it, self, a, b) => Bool(a[0] is RRange o && it.Equal(Rr(self).Begin, o.Begin) && it.Equal(Rr(self).End, o.End) && o.Exclusive == Rr(self).Exclusive)); Alias(R, "eql?", "==");
        Def(R, "hash", 0, (it, self, a, b) => (long)it.KeyHash(self));
        Def(R, "to_s", 0, (it, self, a, b) => new RString(it.ToStr(Rr(self).Begin) + (Rr(self).Exclusive ? "..." : "..") + it.ToStr(Rr(self).End)));
        Def(R, "inspect", 0, (it, self, a, b) => new RString((Rr(self).Begin == null ? "" : it.Inspect(Rr(self).Begin)) + (Rr(self).Exclusive ? "..." : "..") + (Rr(self).End == null ? "" : it.Inspect(Rr(self).End))));
        Def(R, "dup", 0, (it, self, a, b) => self);
        Def(R, "frozen?", 0, (it, self, a, b) => True);
    }

    private void StepRange(RRange r, object? step, Func<object?, bool> f)
    {
        if (r.Begin is long b && step is long s)
        {
            if (r.End == null) { for (var i = b; ; i += s) { Tick(); if (!f(i)) return; } }
            var e = r.End is long le ? le : (long)Math.Floor(ToDouble(r.End));
            if (s > 0) { for (var i = b; r.Exclusive ? i < e : i <= e; i += s) { Tick(); if (!f(i)) return; } }
            else { for (var i = b; r.Exclusive ? i > e : i >= e; i += s) { Tick(); if (!f(i)) return; } }
            return;
        }
        var bd = ToDouble(r.Begin); var sd = ToDouble(step); var ed = r.End == null ? double.PositiveInfinity : ToDouble(r.End);
        var n = (long)Math.Floor((ed - bd) / sd + 1e-9);
        for (long k = 0; k <= n; k++) { Tick(); var v = bd + k * sd; if (r.Exclusive && v >= ed) break; if (!f(v)) return; }
    }

    // ------------------------------------------------------------ Set
    public object MakeSet(IEnumerable<object?> items)
    {
        var h = new RHash(); foreach (var x in items) h.Set(x, True);
        return new RObject(SetClass) { Data = h };
    }
    private RHash SH(object? s) => (RHash)((RObject)s!).Data!;
    internal void InitSet()
    {
        var S = SetClass = NewBuiltinClass("Set", ObjectClass); S.Includes.Add(EnumerableModule);
        DefS(S, "new", -1, (it, self, a, b) => { var s = (RObject)it.MakeSet(a.Length > 0 && a[0] != null ? it.ToList(a[0]).Select(x => b != null ? it.Y1(b, x) : x).ToList() : new List<object?>()); s.Class = (RClass)self!; return s; });
        DefS(S, "[]", -1, (it, self, a, b) => it.MakeSet(a));
        Def(S, "add", 1, (it, self, a, b) => { it.CheckFrozen(self); it.SH(self).Set(a[0], True); return self; }); Alias(S, "<<", "add");
        Def(S, "add?", 1, (it, self, a, b) => { if (it.SH(self).TryGet(a[0], out _)) return null; it.SH(self).Set(a[0], True); return self; });
        Def(S, "delete", 1, (it, self, a, b) => { it.SH(self).Remove(a[0], out _); return self; });
        Def(S, "include?", 1, (it, self, a, b) => Bool(it.SH(self).TryGet(a[0], out _))); Alias(S, "member?", "include?"); Alias(S, "===", "include?"); Alias(S, "contain?", "include?");
        Def(S, "size", 0, (it, self, a, b) => (long)it.SH(self).Count); Alias(S, "length", "size"); Alias(S, "count_all", "size");
        Def(S, "empty?", 0, (it, self, a, b) => Bool(it.SH(self).Count == 0));
        Def(S, "each", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "each", a); foreach (var p in it.SH(self).Snapshot()) it.Y1(b, p.Key); return self; });
        Def(S, "to_a", 0, (it, self, a, b) => new RArray(it.SH(self).Pairs().Select(p => p.Key)));
        Def(S, "to_set", 0, (it, self, a, b) => self);
        Def(S, "dup", 0, (it, self, a, b) => it.MakeSet(it.SH(self).Pairs().Select(p => p.Key)));
        Def(S, "|", 1, (it, self, a, b) => it.MakeSet(it.SH(self).Pairs().Select(p => p.Key).Concat(it.ToList(a[0])))); Alias(S, "union", "|"); Alias(S, "+", "|");
        Def(S, "&", 1, (it, self, a, b) => { var o = it.ToList(a[0]); return it.MakeSet(o.Where(x => it.SH(self).TryGet(x, out _))); }); Alias(S, "intersection", "&");
        Def(S, "-", 1, (it, self, a, b) => { var o = new RHash(); foreach (var x in it.ToList(a[0])) o.Set(x, True); return it.MakeSet(it.SH(self).Pairs().Select(p => p.Key).Where(x => !o.TryGet(x, out _))); }); Alias(S, "difference", "-");
        Def(S, "^", 1, (it, self, a, b) => { var o = it.ToList(a[0]); var h = it.SH(self); var r = new List<object?>(); foreach (var x in o) if (!h.TryGet(x, out _)) r.Add(x); var oh = new RHash(); foreach (var x in o) oh.Set(x, True); foreach (var p in h.Pairs()) if (!oh.TryGet(p.Key, out _)) r.Add(p.Key); return it.MakeSet(r); });
        Def(S, "subset?", 1, (it, self, a, b) => Bool(it.SH(self).Pairs().All(p => it.SH(a[0]).TryGet(p.Key, out _)))); Alias(S, "<=", "subset?");
        Def(S, "superset?", 1, (it, self, a, b) => Bool(it.SH(a[0]).Pairs().All(p => it.SH(self).TryGet(p.Key, out _)))); Alias(S, ">=", "superset?");
        Def(S, "disjoint?", 1, (it, self, a, b) => Bool(!it.ToList(a[0]).Any(x => it.SH(self).TryGet(x, out _))));
        Def(S, "intersect?", 1, (it, self, a, b) => Bool(it.ToList(a[0]).Any(x => it.SH(self).TryGet(x, out _))));
        Def(S, "merge", -1, (it, self, a, b) => { foreach (var o in a) foreach (var x in it.ToList(o)) it.SH(self).Set(x, True); return self; });
        Def(S, "clear", 0, (it, self, a, b) => { it.SH(self).Clear(); return self; });
        Def(S, "==", 1, (it, self, a, b) => Bool(a[0] is RObject o && o.Data is RHash oh && oh.Count == it.SH(self).Count && it.SH(self).Pairs().All(p => oh.TryGet(p.Key, out _))));
        Def(S, "hash", 0, (it, self, a, b) => (long)it.SH(self).Count);
        Def(S, "inspect", 0, (it, self, a, b) => new RString("#<Set: {" + string.Join(", ", it.SH(self).Pairs().Select(p => it.Inspect(p.Key))) + "}>")); Alias(S, "to_s", "inspect");
        Def(S, "freeze", 0, (it, self, a, b) => { ((RObject)self!).Frozen = true; return self; });
        Def(S, "delete_if", 0, (it, self, a, b) => { foreach (var p in it.SH(self).Snapshot()) if (Truthy(it.Y1(b!, p.Key))) it.SH(self).Remove(p.Key, out _); return self; });
        Def(S, "select!", 0, (it, self, a, b) => { foreach (var p in it.SH(self).Snapshot()) if (!Truthy(it.Y1(b!, p.Key))) it.SH(self).Remove(p.Key, out _); return self; }); Alias(S, "keep_if", "select!");
    }
}

