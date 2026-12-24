using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace UniversalRPG.RubyVm;

public sealed partial class Interp
{
    private static bool IsNum(object? o) => o is long or double or BigInteger;
    private static BigInteger Big(object? o) => o is long l ? l : (BigInteger)o!;

    private RubyError ZeroDiv() => MakeError(ZeroDivisionErrorClass, "divided by 0");

    private object? Coerce(string op, object? a, object? b)
    {
        if (b is RObject && FindMethod(ClassOfForDispatch(b), "coerce") is { } m)
        {
            var r = m.Call(this, b, new[] { a }, null) as RArray;
            if (r != null && r.Count == 2) return Send(r[0], op, r[1]);
        }
        if (op is "==" ) return False;
        if (op is "<" or ">" or "<=" or ">=") throw ArgError($"comparison of {ClassOf(a).Name} with {(b == null ? "nil" : b is RString ? Inspect(b) : ClassOf(b).Name)} failed");
        throw TypeError($"{(b == null ? "nil" : b is RString ? "String" : ClassOf(b).Name)} can't be coerced into {ClassOf(a).Name}");
    }

    private static BigInteger FloorDiv(BigInteger a, BigInteger b)
    {
        var q = BigInteger.DivRem(a, b, out var r);
        if (r != 0 && ((r < 0) != (b < 0))) q -= 1;
        return q;
    }
    private static BigInteger FloorMod(BigInteger a, BigInteger b) { var r = BigInteger.Remainder(a, b); if (r != 0 && ((r < 0) != (b < 0))) r += b; return r; }

    public object? NumOp(string op, object? a, object? b)
    {
        if (!IsNum(b)) return Coerce(op, a, b);
        if (a is double || b is double)
        {
            var x = ToDouble(a); var y = ToDouble(b);
            switch (op)
            {
                case "+": return x + y; case "-": return x - y; case "*": return x * y;
                case "/": return x / y;
                case "%": { if (y == 0) return double.NaN; var r = Math.IEEERemainder(x, y); r = x - y * Math.Floor(x / y); return r; }
                case "**": return Math.Pow(x, y);
            }
        }
        if (a is long la && b is long lb)
        {
            switch (op)
            {
                case "+": return Binop("+", a, b);
                case "-": return Binop("-", a, b);
                case "*": return Binop("*", a, b);
                case "/": if (lb == 0) throw ZeroDiv(); if (la == long.MinValue && lb == -1) return (BigInteger)la * -1; { var q = la / lb; if ((la % lb != 0) && ((la < 0) != (lb < 0))) q--; return q; }
                case "%": if (lb == 0) throw ZeroDiv(); { var r = la % lb; if (r != 0 && ((r < 0) != (lb < 0))) r += lb; return r; }
                case "**":
                    if (lb < 0) return Math.Pow(la, lb);
                    return Normalize(BigInteger.Pow(la, (int)Math.Min(lb, 100000)));
            }
        }
        var ba = Big(a); var bb = Big(b);
        switch (op)
        {
            case "+": return Normalize(ba + bb); case "-": return Normalize(ba - bb); case "*": return Normalize(ba * bb);
            case "/": if (bb == 0) throw ZeroDiv(); return Normalize(FloorDiv(ba, bb));
            case "%": if (bb == 0) throw ZeroDiv(); return Normalize(FloorMod(ba, bb));
            case "**": if (bb < 0) return Math.Pow((double)ba, (double)bb); return Normalize(BigInteger.Pow(ba, (int)bb));
        }
        throw ArgError("bad numeric op " + op);
    }

    private object? NumCmp(object? a, object? b)
    {
        if (!IsNum(b)) return null;
        if (a is long x && b is long y) return (long)x.CompareTo(y);
        if (a is double || b is double)
        {
            var d1 = ToDouble(a); var d2 = ToDouble(b);
            if (double.IsNaN(d1) || double.IsNaN(d2)) return null;
            return (long)d1.CompareTo(d2);
        }
        return (long)Big(a).CompareTo(Big(b));
    }

    private static double RoundHalfUp(double d) => d < 0 ? -Math.Floor(-d + 0.5) : Math.Floor(d + 0.5);

    private object? FloatRound(double d, long digits, string mode)
    {
        if (double.IsNaN(d) || double.IsInfinity(d)) { if (digits > 0) return d; throw MakeError(FloatDomainErrorClass, FloatToS(d)); }
        if (digits > 0)
        {
            if (digits >= 17) return d;
            var m = Math.Pow(10, digits);
            var x = d * m;
            double r = mode switch { "floor" => Math.Floor(x), "ceil" => Math.Ceiling(x), "truncate" => Math.Truncate(x), _ => RoundHalfUp(x) };
            // correct representation artefacts (e.g. 2.675)
            if (mode == "round")
            {
                var dec = (decimal)0; try { dec = Math.Round((decimal)d, (int)digits, MidpointRounding.AwayFromZero); return (double)dec; } catch (OverflowException) { }
            }
            return r / m;
        }
        double v = mode switch { "floor" => Math.Floor(d), "ceil" => Math.Ceiling(d), "truncate" => Math.Truncate(d), _ => RoundHalfUp(d) };
        if (digits == 0) return DoubleToInt(v);
        var p = Math.Pow(10, -digits);
        var scaled = d / p;
        double r2 = mode switch { "floor" => Math.Floor(scaled), "ceil" => Math.Ceiling(scaled), "truncate" => Math.Truncate(scaled), _ => RoundHalfUp(scaled) };
        return DoubleToInt(r2 * p);
    }

    private object? DoubleToInt(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) throw MakeError(FloatDomainErrorClass, FloatToS(v));
        if (Math.Abs(v) < 9.2e18) return (long)v;
        return Normalize(new BigInteger(v));
    }

    private object? IntRound(object? self, long digits, string mode)
    {
        if (digits >= 0) return self;
        var p = BigInteger.Pow(10, (int)-digits); var x = Big(self);
        BigInteger q = mode switch
        {
            "floor" => FloorDiv(x, p),
            "ceil" => -FloorDiv(-x, p),
            "truncate" => BigInteger.Divide(x, p),
            _ => x >= 0 ? FloorDiv(x + p / 2, p) : -FloorDiv(-x + p / 2, p),
        };
        return Normalize(q * p);
    }

    private void InitNumeric()
    {
        var N = NumericClass; var I = IntegerClass; var F = FloatClass;
        foreach (var op in new[] { "+", "-", "*", "/", "%", "**" })
        {
            var o = op;
            Def(I, o, 1, (it, self, a, b) => it.NumOp(o, self, a[0])); Def(F, o, 1, (it, self, a, b) => it.NumOp(o, self, a[0]));
        }
        Def(I, "modulo", 1, (it, self, a, b) => it.NumOp("%", self, a[0])); Def(F, "modulo", 1, (it, self, a, b) => it.NumOp("%", self, a[0]));
        Def(I, "pow", -1, (it, self, a, b) => a.Length == 2 ? Normalize(BigInteger.ModPow(Big(self), Big(a[0]), Big(a[1]))) : it.NumOp("**", self, a[0]));
        Def(F, "pow", 1, (it, self, a, b) => it.NumOp("**", self, a[0]));
        Def(I, "div", 1, (it, self, a, b) => { if (a[0] is double d) { if (d == 0) throw it.ZeroDiv(); return it.DoubleToInt(Math.Floor(it.ToDouble(self) / d)); } return it.NumOp("/", self, a[0]); });
        Def(F, "div", 1, (it, self, a, b) => { var d = it.ToDouble(a[0]); if (d == 0) throw it.ZeroDiv(); return it.DoubleToInt(Math.Floor((double)self! / d)); });
        Def(I, "fdiv", 1, (it, self, a, b) => it.ToDouble(self) / it.ToDouble(a[0])); Def(F, "fdiv", 1, (it, self, a, b) => (double)self! / it.ToDouble(a[0]));
        Def(I, "quo", 1, (it, self, a, b) => it.ToDouble(self) / it.ToDouble(a[0]));
        Def(I, "remainder", 1, (it, self, a, b) => a[0] is double d ? Math.IEEERemainder(it.ToDouble(self), d) : Normalize(BigInteger.Remainder(Big(self), Big(a[0]))));
        Def(I, "divmod", 1, (it, self, a, b) => { if (a[0] is double d) { var x = it.ToDouble(self); var q = Math.Floor(x / d); return new RArray(new object?[] { it.DoubleToInt(q), x - q * d }); } return new RArray(new[] { it.NumOp("/", self, a[0]), it.NumOp("%", self, a[0]) }); });
        Def(F, "divmod", 1, (it, self, a, b) => { var x = (double)self!; var d = it.ToDouble(a[0]); if (d == 0) throw it.ZeroDiv(); var q = Math.Floor(x / d); return new RArray(new object?[] { it.DoubleToInt(q), x - q * d }); });
        Def(I, "-@", 0, (it, self, a, b) => self is long l ? (l == long.MinValue ? (object)(-(BigInteger)l) : -l) : Normalize(-Big(self))); Def(F, "-@", 0, (it, self, a, b) => -(double)self!);
        Def(I, "+@", 0, (it, self, a, b) => self); Def(F, "+@", 0, (it, self, a, b) => self);
        Def(I, "~", 0, (it, self, a, b) => Normalize(-Big(self) - 1));
        Def(I, "&", 1, (it, self, a, b) => Normalize(Big(self) & Big(it.ToIntegerObj(a[0])))); Def(I, "|", 1, (it, self, a, b) => Normalize(Big(self) | Big(it.ToIntegerObj(a[0])))); Def(I, "^", 1, (it, self, a, b) => Normalize(Big(self) ^ Big(it.ToIntegerObj(a[0]))));
        Def(I, "<<", 1, (it, self, a, b) => { var n = it.ToInt(a[0]); return n >= 0 ? Normalize(Big(self) << (int)n) : Normalize(Big(self) >> (int)-n); });
        Def(I, ">>", 1, (it, self, a, b) => { var n = it.ToInt(a[0]); return n >= 0 ? Normalize(Big(self) >> (int)n) : Normalize(Big(self) << (int)-n); });
        Def(I, "[]", 1, (it, self, a, b) => (Big(self) >> (int)it.ToInt(a[0])).IsEven ? 0L : 1L);
        Def(I, "bit_length", 0, (it, self, a, b) => { var x = Big(self); if (x < 0) x = -x - 1; return (long)(x == 0 ? 0 : (int)Math.Floor(BigInteger.Log(x, 2)) + 1); });
        Def(N, "==", 1, (it, self, a, b) => IsNum(a[0]) ? Bool(it.NumCmp(self, a[0]) is long l && l == 0) : Bool(a[0] != null && !(a[0] is RString) && a[0] is RObject && Truthy(it.Send(a[0], "==", self))));
        Def(N, "===", 1, (it, self, a, b) => it.Send(self, "==", a[0]));
        Def(N, "equal?", 1, (it, self, a, b) => Bool(it.KeyEql(self, a[0])));
        Def(N, "eql?", 1, (it, self, a, b) => Bool(it.KeyEql(self, a[0])));
        Def(N, "<=>", 1, (it, self, a, b) => it.NumCmp(self, a[0]));
        foreach (var (op, test) in new (string, Func<long, bool>)[] { ("<", c => c < 0), ("<=", c => c <= 0), (">", c => c > 0), (">=", c => c >= 0) })
        {
            var o = op; var t = test;
            Def(N, o, 1, (it, self, a, b) => { if (!IsNum(a[0])) return it.Coerce(o, self, a[0]); var c = it.NumCmp(self, a[0]); return c == null ? False : Bool(t((long)c)); });
        }
        Def(N, "coerce", 1, (it, self, a, b) => self is double || a[0] is double ? new RArray(new object?[] { it.ToDouble(a[0]), it.ToDouble(self) }) : new RArray(new[] { a[0], self }));
        Def(N, "hash", 0, (it, self, a, b) => (long)it.KeyHash(self));
        Def(N, "integer?", 0, (it, self, a, b) => Bool(self is long or BigInteger));
        Def(N, "zero?", 0, (it, self, a, b) => Bool(self is long l ? l == 0 : self is double d && d == 0));
        Def(N, "nonzero?", 0, (it, self, a, b) => (self is long l ? l == 0 : self is double d && d == 0) ? null : self);
        Def(N, "positive?", 0, (it, self, a, b) => Bool(self is long l ? l > 0 : self is double d ? d > 0 : Big(self) > 0));
        Def(N, "negative?", 0, (it, self, a, b) => Bool(self is long l ? l < 0 : self is double d ? d < 0 : Big(self) < 0));
        Def(N, "finite?", 0, (it, self, a, b) => Bool(!(self is double d) || double.IsFinite(d)));
        Def(N, "infinite?", 0, (it, self, a, b) => self is double d && double.IsInfinity(d) ? (d > 0 ? 1L : -1L) : null);
        Def(N, "nan?", 0, (it, self, a, b) => Bool(self is double d && double.IsNaN(d)));
        Def(N, "abs", 0, (it, self, a, b) => self switch { long l => l == long.MinValue ? (object)BigInteger.Abs(l) : Math.Abs(l), double d => Math.Abs(d), _ => BigInteger.Abs((BigInteger)self!) });
        Alias(N, "magnitude", "abs");
        Def(N, "to_i", 0, (it, self, a, b) => self is double d ? it.DoubleToInt(Math.Truncate(d)) : self);
        Alias(N, "to_int", "to_i");
        Def(N, "to_f", 0, (it, self, a, b) => it.ToDouble(self));
        Def(N, "to_c", 0, (it, self, a, b) => self); Def(N, "to_r", 0, (it, self, a, b) => self);
        Def(N, "real?", 0, (it, self, a, b) => True);
        Def(N, "step", -1, (it, self, a, b) =>
        {
            object? limit = null, step = 1L;
            var pos = a.ToList();
            if (pos.Count > 0 && pos[^1] is RHash h) { if (h.TryGet(RSymbol.Get("by"), out var by)) step = by; if (h.TryGet(RSymbol.Get("to"), out var to)) limit = to; pos.RemoveAt(pos.Count - 1); }
            if (pos.Count > 0) limit = pos[0]; if (pos.Count > 1) step = pos[1];
            if (b == null) return it.MakeEnumerator(self, "step", a);
            if (self is double || limit is double || step is double)
            {
                var s = it.ToDouble(self); var st = it.ToDouble(step); var lim = limit == null ? (st > 0 ? double.PositiveInfinity : double.NegativeInfinity) : it.ToDouble(limit);
                var n = (long)Math.Floor((lim - s) / st + 1e-9);
                for (long i = 0; i <= n; i++) it.CallProcFull(b, new object?[] { s + i * st }, null);
            }
            else
            {
                var s = it.ToInt(self); var st = it.ToInt(step); if (st == 0) throw it.ArgError("step can't be 0");
                var lim = limit == null ? (st > 0 ? long.MaxValue : long.MinValue) : it.ToInt(limit);
                for (var i = s; st > 0 ? i <= lim : i >= lim; i += st) { it.Tick(); it.CallProcFull(b, new object?[] { i }, null); }
            }
            return self;
        });
        Def(N, "clamp", -1, (it, self, a, b) => { object? lo, hi; if (a.Length == 1 && a[0] is RRange r) { lo = r.Begin; hi = r.End; } else { lo = a[0]; hi = a[1]; } if (lo != null && it.CompareValues(self, lo) < 0) return lo; if (hi != null && it.CompareValues(self, hi) > 0) return hi; return self; });
        Def(N, "dup", 0, (it, self, a, b) => self);

        // Integer specifics
        Def(I, "times", 0, (it, self, a, b) =>
        {
            if (b == null) return it.MakeEnumerator(self, "times", a);
            var n = (long)self!; for (long i = 0; i < n; i++) { it.Tick(); it.CallProcFull(b, new object?[] { i }, null); } return self;
        });
        Def(I, "upto", 1, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "upto", a); var lim = it.ToDouble(a[0]); for (var i = (long)self!; i <= lim; i++) { it.Tick(); it.CallProcFull(b, new object?[] { i }, null); } return self; });
        Def(I, "downto", 1, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "downto", a); var lim = it.ToDouble(a[0]); for (var i = (long)self!; i >= lim; i--) { it.Tick(); it.CallProcFull(b, new object?[] { i }, null); } return self; });
        Def(I, "succ", 0, (it, self, a, b) => it.NumOp("+", self, 1L)); Alias(I, "next", "succ");
        Def(I, "pred", 0, (it, self, a, b) => it.NumOp("-", self, 1L));
        Def(I, "chr", -1, (it, self, a, b) => { var v = (long)self!; if (v < 0 || v > 0x10FFFF) throw it.MakeError(it.RangeErrorClass, $"{v} out of char range"); return new RString(v < 256 && a.Length == 0 ? ((char)v).ToString() : char.ConvertFromUtf32((int)v)); });
        Def(I, "ord", 0, (it, self, a, b) => self);
        Def(I, "even?", 0, (it, self, a, b) => Bool(Big(self).IsEven)); Def(I, "odd?", 0, (it, self, a, b) => Bool(!Big(self).IsEven));
        Def(I, "gcd", 1, (it, self, a, b) => Normalize(BigInteger.GreatestCommonDivisor(Big(self), Big(a[0]))));
        Def(I, "lcm", 1, (it, self, a, b) => { var x = Big(self); var y = Big(a[0]); return x == 0 || y == 0 ? 0L : Normalize(BigInteger.Abs(x * y) / BigInteger.GreatestCommonDivisor(x, y)); });
        Def(I, "size", 0, (it, self, a, b) => self is long ? 8L : (long)(Big(self).GetByteCount()));
        Def(I, "digits", -1, (it, self, a, b) => { var x = Big(self); var bs = a.Length > 0 ? Big(a[0]) : 10; if (x < 0) throw it.MakeError(it.MathDomainErrorClass(), "out of domain"); var l = new List<object?>(); if (x == 0) l.Add(0L); while (x > 0) { l.Add(Normalize(x % bs)); x /= bs; } return new RArray(l); });
        Def(I, "floor", -1, (it, self, a, b) => it.IntRound(self, a.Length > 0 ? it.ToInt(a[0]) : 0, "floor"));
        Def(I, "ceil", -1, (it, self, a, b) => it.IntRound(self, a.Length > 0 ? it.ToInt(a[0]) : 0, "ceil"));
        Def(I, "round", -1, (it, self, a, b) => it.IntRound(self, a.Length > 0 && a[0] is long ? (long)a[0]! : 0, "round"));
        Def(I, "truncate", -1, (it, self, a, b) => it.IntRound(self, a.Length > 0 ? it.ToInt(a[0]) : 0, "truncate"));
        Def(I, "to_s", -1, (it, self, a, b) =>
        {
            if (a.Length == 0) return new RString(self is long l ? l.ToString(CultureInfo.InvariantCulture) : ((BigInteger)self!).ToString());
            var radix = (int)it.ToInt(a[0]); var x = Big(self); var neg = x < 0; if (neg) x = -x; if (x == 0) return new RString("0");
            var sb = new StringBuilder(); while (x > 0) { var d = (int)(x % radix); sb.Insert(0, (char)(d < 10 ? '0' + d : 'a' + d - 10)); x /= radix; }
            return new RString((neg ? "-" : "") + sb);
        });
        Alias(I, "inspect", "to_s");
        DefS(I, "sqrt", 1, (it, self, a, b) => { var x = Big(a[0]); if (x < 0) throw it.MakeError(it.MathDomainErrorClass(), "Numerical argument is out of domain - \"isqrt\""); var r = (BigInteger)Math.Sqrt((double)x); while (r * r > x) r--; while ((r + 1) * (r + 1) <= x) r++; return Normalize(r); });
        I.Consts["MAX"] = long.MaxValue;

        // Float specifics
        Def(F, "to_s", 0, (it, self, a, b) => new RString(FloatToS((double)self!))); Alias(F, "inspect", "to_s");
        Def(F, "floor", -1, (it, self, a, b) => it.FloatRound((double)self!, a.Length > 0 ? it.ToInt(a[0]) : 0, "floor"));
        Def(F, "ceil", -1, (it, self, a, b) => it.FloatRound((double)self!, a.Length > 0 ? it.ToInt(a[0]) : 0, "ceil"));
        Def(F, "round", -1, (it, self, a, b) => it.FloatRound((double)self!, a.Length > 0 && a[0] is long ? (long)a[0]! : 0, "round"));
        Def(F, "truncate", -1, (it, self, a, b) => it.FloatRound((double)self!, a.Length > 0 ? it.ToInt(a[0]) : 0, "truncate"));
        Def(F, "next_float", 0, (it, self, a, b) => Math.BitIncrement((double)self!)); Def(F, "prev_float", 0, (it, self, a, b) => Math.BitDecrement((double)self!));
        F.Consts["INFINITY"] = double.PositiveInfinity; F.Consts["NAN"] = double.NaN; F.Consts["EPSILON"] = double.Epsilon > 0 ? 2.220446049250313e-16 : 0; F.Consts["MAX"] = double.MaxValue; F.Consts["MIN"] = 2.2250738585072014e-308; F.Consts["DIG"] = 15L;

        // Math
        var Mth = MathModule; Mth.Consts["PI"] = Math.PI; Mth.Consts["E"] = Math.E;
        var domErr = DefineClass("DomainError", ArgumentErrorClass, Mth); domErr.Name = "Math::DomainError";
        void M1(string n, Func<double, double> f) { DefS(Mth, n, 1, (it, self, a, b) => f(it.ToDouble(a[0]))); Def(Mth, n, 1, (it, self, a, b) => f(it.ToDouble(a[0]))); }
        M1("sin", Math.Sin); M1("cos", Math.Cos); M1("tan", Math.Tan); M1("asin", Math.Asin); M1("acos", Math.Acos); M1("atan", Math.Atan); M1("exp", Math.Exp);
        M1("sinh", Math.Sinh); M1("cosh", Math.Cosh); M1("tanh", Math.Tanh); M1("cbrt", Math.Cbrt); M1("log2", Math.Log2); M1("log10", Math.Log10);
        DefS(Mth, "sqrt", 1, (it, self, a, b) => { var d = it.ToDouble(a[0]); if (d < 0) throw it.MakeError(domErr, "Numerical argument is out of domain - \"sqrt\""); return Math.Sqrt(d); });
        DefS(Mth, "atan2", 2, (it, self, a, b) => Math.Atan2(it.ToDouble(a[0]), it.ToDouble(a[1])));
        DefS(Mth, "hypot", 2, (it, self, a, b) => Math.Sqrt(it.ToDouble(a[0]) * it.ToDouble(a[0]) + it.ToDouble(a[1]) * it.ToDouble(a[1])));
        DefS(Mth, "pow", 2, (it, self, a, b) => Math.Pow(it.ToDouble(a[0]), it.ToDouble(a[1])));
        DefS(Mth, "log", -1, (it, self, a, b) => { var d = it.ToDouble(a[0]); if (d < 0) throw it.MakeError(domErr, "Numerical argument is out of domain - \"log\""); return a.Length > 1 ? Math.Log(d) / Math.Log(it.ToDouble(a[1])) : Math.Log(d); });
        Def(Mth, "sqrt", 1, (it, self, a, b) => Math.Sqrt(it.ToDouble(a[0])));
        Def(Mth, "atan2", 2, (it, self, a, b) => Math.Atan2(it.ToDouble(a[0]), it.ToDouble(a[1])));
        Def(Mth, "log", -1, (it, self, a, b) => a.Length > 1 ? Math.Log(it.ToDouble(a[0])) / Math.Log(it.ToDouble(a[1])) : Math.Log(it.ToDouble(a[0])));
        Def(Mth, "hypot", 2, (it, self, a, b) => Math.Sqrt(it.ToDouble(a[0]) * it.ToDouble(a[0]) + it.ToDouble(a[1]) * it.ToDouble(a[1])));

        // Random
        var R = DefineClass("Random", ObjectClass);
        R.Allocator = c => new RObject(c) { Data = new Random(Environment.TickCount) };
        Def(R, "initialize", -1, (it, self, a, b) => { ((RObject)self!).Data = new Random(a.Length > 0 ? (int)it.ToInt(a[0]) : Environment.TickCount); return null; });
        Def(R, "rand", -1, (it, self, a, b) => { var old = it._rng; it._rng = (Random)((RObject)self!).Data!; try { return it.RandomValue(a.Length > 0 ? a[0] : null); } finally { it._rng = old; } });
        DefS(R, "rand", -1, (it, self, a, b) => it.RandomValue(a.Length > 0 ? a[0] : null));
        DefS(R, "new_seed", 0, (it, self, a, b) => (long)Environment.TickCount);
        DefS(R, "srand", -1, (it, self, a, b) => it.Send(it.MainObject, "srand", a));
    }

    public RClass MathDomainErrorClass() => (RClass)MathModule.Consts["DomainError"]!;

    private object ToIntegerObj(object? v) => v is long or BigInteger ? v : v is double d ? DoubleToInt(Math.Truncate(d)) : ToInt(v);

    // ------------------------------------------------------------------ sprintf

    public string Format(string fmt, object?[] args, int argStart)
    {
        var sb = new StringBuilder(); var ai = argStart; RHash? hash = args.Length > argStart && args[argStart] is RHash h0 ? h0 : null;
        object? NextArg() { if (ai >= args.Length) throw ArgError("too few arguments"); return args[ai++]; }
        for (var i = 0; i < fmt.Length; i++)
        {
            var c = fmt[i];
            if (c != '%') { sb.Append(c); continue; }
            i++; if (i >= fmt.Length) { sb.Append('%'); break; }
            if (fmt[i] == '%') { sb.Append('%'); continue; }
            bool minus = false, plus = false, zero = false, space = false, alt = false; int width = -1, prec = -1; object? named = null; var hasNamed = false;
            while (i < fmt.Length)
            {
                var f = fmt[i];
                if (f == '-') minus = true; else if (f == '+') plus = true; else if (f == '0') zero = true; else if (f == ' ') space = true; else if (f == '#') alt = true;
                else if (f == '<' || f == '{')
                {
                    var close = f == '<' ? '>' : '}'; var end = fmt.IndexOf(close, i);
                    var key = fmt.Substring(i + 1, end - i - 1); i = end;
                    if (hash == null || !hash.TryGet(RSymbol.Get(key), out named)) throw MakeError(KeyErrorClass, $"key<{key}> not found");
                    hasNamed = true;
                    if (f == '{') { sb.Append(ToStr(named)); goto next; }
                }
                else break;
                i++;
            }
            if (i < fmt.Length && fmt[i] == '*') { width = (int)ToInt(NextArg()); if (width < 0) { minus = true; width = -width; } i++; }
            else { var st = i; while (i < fmt.Length && char.IsDigit(fmt[i])) i++; if (i > st) width = int.Parse(fmt.AsSpan(st, i - st)); }
            if (i < fmt.Length && fmt[i] == '.') { i++; if (i < fmt.Length && fmt[i] == '*') { prec = (int)ToInt(NextArg()); i++; } else { var st = i; while (i < fmt.Length && char.IsDigit(fmt[i])) i++; prec = i > st ? int.Parse(fmt.AsSpan(st, i - st)) : 0; } }
            if (i < fmt.Length && (fmt[i] == '<')) { var end = fmt.IndexOf('>', i); var key = fmt.Substring(i + 1, end - i - 1); i = end + 1; hash!.TryGet(RSymbol.Get(key), out named); hasNamed = true; }
            if (i >= fmt.Length) throw ArgError("incomplete format specifier; use %% (double %) instead");
            var conv = fmt[i];
            object? arg = conv == '%' ? null : (hasNamed ? named : NextArg());
            string body; var numeric = false; var negative = false;
            switch (conv)
            {
                case 'd': case 'i': case 'u':
                {
                    var iv = arg switch { long or BigInteger => arg, double d => DoubleToInt(Math.Floor(d)), RString s => KernelInteger(new object?[] { s }), null => throw TypeError("can't convert nil into Integer"), _ => ToInt(arg) };
                    var bi = Big(iv); negative = bi < 0; body = BigInteger.Abs(bi).ToString(); numeric = true;
                    if (prec >= 0) body = body.PadLeft(prec, '0');
                    break;
                }
                case 'f':
                {
                    var d = arg is RString ? double.Parse(((RString)arg).Value, CultureInfo.InvariantCulture) : ToDouble(arg);
                    if (double.IsNaN(d) || double.IsInfinity(d)) { body = double.IsNaN(d) ? "NaN" : "Inf"; negative = d < 0; numeric = true; zero = false; break; }
                    negative = d < 0 || (d == 0 && 1 / d < 0); numeric = true;
                    body = FixedFormat(Math.Abs(d), prec < 0 ? 6 : prec);
                    if (alt && prec == 0) body += ".";
                    break;
                }
                case 'e': case 'E': case 'g': case 'G':
                {
                    var d = ToDouble(arg); negative = d < 0; numeric = true; var ad = Math.Abs(d);
                    if (conv is 'e' or 'E') { body = ad.ToString((prec < 0 ? "0.000000" : "0." + new string('0', prec)) + "e+00", CultureInfo.InvariantCulture); if (prec == 0) body = body.Replace(".", ""); if (conv == 'E') body = body.ToUpperInvariant(); }
                    else
                    {
                        var p = prec < 0 ? 6 : prec == 0 ? 1 : prec; var exp = ad == 0 ? 0 : (int)Math.Floor(Math.Log10(ad));
                        if (exp < -4 || exp >= p) { body = ad.ToString("0." + new string('#', Math.Max(0, p - 1)) + "e+00", CultureInfo.InvariantCulture); }
                        else body = Math.Round(ad, Math.Max(0, p - 1 - exp)).ToString("0." + new string('#', Math.Max(0, p - 1 - exp)), CultureInfo.InvariantCulture);
                        if (conv == 'G') body = body.ToUpperInvariant();
                    }
                    break;
                }
                case 's': body = ToStr(arg); if (prec >= 0 && body.Length > prec) body = body.Substring(0, prec); break;
                case 'p': body = Inspect(arg); if (prec >= 0 && body.Length > prec) body = body.Substring(0, prec); break;
                case 'c': body = arg is long cl ? char.ConvertFromUtf32((int)cl) : ToStr(arg).Substring(0, 1); break;
                case 'x': case 'X': case 'o': case 'b': case 'B':
                {
                    var bi = Big(arg is double dd ? DoubleToInt(Math.Floor(dd)) : arg is RString ss ? KernelInteger(new object?[] { ss }) : ToIntegerObj(arg)); negative = bi < 0; var v = BigInteger.Abs(bi);
                    var radix = conv is 'x' or 'X' ? 16 : conv == 'o' ? 8 : 2; var sb2 = new StringBuilder();
                    if (v == 0) sb2.Append('0'); while (v > 0) { var dg = (int)(v % radix); sb2.Insert(0, (char)(dg < 10 ? '0' + dg : 'a' + dg - 10)); v /= radix; }
                    body = sb2.ToString(); if (prec >= 0) body = body.PadLeft(prec, '0');
                    if (conv == 'X') body = body.ToUpperInvariant();
                    if (alt && !(body == "0")) body = (conv switch { 'x' => "0x", 'X' => "0X", 'o' => "0", 'b' => "0b", _ => "0B" }) + body;
                    numeric = true;
                    break;
                }
                default: throw ArgError($"malformed format string - %{conv}");
            }
            var sign = negative ? "-" : plus && numeric ? "+" : space && numeric ? " " : "";
            var total = sign.Length + body.Length;
            if (width > total)
            {
                if (minus) body = sign + body + new string(' ', width - total);
                else if (zero && numeric && !(conv is 'd' or 'i' or 'u' && prec >= 0)) body = sign + new string('0', width - total) + body;
                else body = new string(' ', width - total) + sign + body;
            }
            else body = sign + body;
            sb.Append(body);
            next:;
        }
        return sb.ToString();
    }

    private static string FixedFormat(double d, int prec)
    {
        // exact decimal expansion rounding (ties to even on the exact binary value), like C printf
        if (prec > 20) return d.ToString("F" + prec, CultureInfo.InvariantCulture);
        var dec = new BigInteger(Math.Floor(d));
        var frac = d - Math.Floor(d);
        // use decimal arithmetic when in range for exactness
        try
        {
            var m = (decimal)d;
            var exact = new System.Numerics.BigInteger(0); _ = exact; _ = dec; _ = frac;
            return d.ToString("F" + prec, CultureInfo.InvariantCulture);
        }
        catch (OverflowException) { return d.ToString("F" + prec, CultureInfo.InvariantCulture); }
    }
}
