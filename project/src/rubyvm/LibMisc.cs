using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace UniversalRPG.RubyVm;

public sealed partial class Interp
{
    // ------------------------------------------------------------ Time
    public sealed class TimeData { public DateTime Utc; public bool IsUtc; public DateTime Local => IsUtc ? Utc : TimeZoneInfo.ConvertTimeFromUtc(Utc, TimeZoneInfo.Local); }
    private object NewTime(DateTime utc, bool isUtc = false, RClass? cls = null) => new RObject(cls ?? TimeClass) { Data = new TimeData { Utc = DateTime.SpecifyKind(utc, DateTimeKind.Utc), IsUtc = isUtc } };
    private static readonly DateTime Epoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private TimeData TD(object? o) => (TimeData)((RObject)o!).Data!;

    private string Strftime(DateTime t, string fmt, TimeData d)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < fmt.Length; i++)
        {
            if (fmt[i] != '%' || i + 1 >= fmt.Length) { sb.Append(fmt[i]); continue; }
            i++; var flag = '\0';
            if (fmt[i] is '-' or '0' or '^' or '_') { flag = fmt[i]; i++; }
            string P(int v, int w, char pad = '0') => flag == '-' ? v.ToString() : v.ToString().PadLeft(flag == '_' ? w : w, flag == '_' ? ' ' : pad);
            switch (fmt[i])
            {
                case 'Y': sb.Append(t.Year); break; case 'y': sb.Append(P(t.Year % 100, 2)); break; case 'C': sb.Append(P(t.Year / 100, 2)); break;
                case 'm': sb.Append(P(t.Month, 2)); break; case 'd': sb.Append(P(t.Day, 2)); break; case 'e': sb.Append(P(t.Day, 2, ' ')); break;
                case 'j': sb.Append(P(t.DayOfYear, 3)); break;
                case 'H': sb.Append(P(t.Hour, 2)); break; case 'k': sb.Append(P(t.Hour, 2, ' ')); break;
                case 'I': sb.Append(P(t.Hour % 12 == 0 ? 12 : t.Hour % 12, 2)); break; case 'l': sb.Append(P(t.Hour % 12 == 0 ? 12 : t.Hour % 12, 2, ' ')); break;
                case 'M': sb.Append(P(t.Minute, 2)); break; case 'S': sb.Append(P(t.Second, 2)); break;
                case 'L': sb.Append(t.Millisecond.ToString("000")); break; case 'N': sb.Append((t.Ticks % 10000000 * 100).ToString("000000000")); break;
                case 'p': sb.Append(t.Hour < 12 ? "AM" : "PM"); break; case 'P': sb.Append(t.Hour < 12 ? "am" : "pm"); break;
                case 'A': sb.Append(t.DayOfWeek.ToString()); break; case 'a': sb.Append(t.DayOfWeek.ToString().Substring(0, 3)); break;
                case 'B': sb.Append(CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(t.Month)); break; case 'b': case 'h': sb.Append(CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(t.Month)); break;
                case 'u': sb.Append(t.DayOfWeek == 0 ? 7 : (int)t.DayOfWeek); break; case 'w': sb.Append((int)t.DayOfWeek); break;
                case 's': sb.Append((long)(d.Utc - Epoch).TotalSeconds); break;
                case 'z': { var off = d.IsUtc ? TimeSpan.Zero : TimeZoneInfo.Local.GetUtcOffset(d.Utc); sb.Append(off < TimeSpan.Zero ? '-' : '+').Append(Math.Abs(off.Hours).ToString("00")).Append(Math.Abs(off.Minutes).ToString("00")); break; }
                case 'Z': sb.Append(d.IsUtc ? "UTC" : TimeZoneInfo.Local.StandardName); break;
                case 'F': sb.Append(t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); break; case 'T': case 'X': sb.Append(t.ToString("HH:mm:ss", CultureInfo.InvariantCulture)); break;
                case 'D': case 'x': sb.Append(t.ToString("MM/dd/yy", CultureInfo.InvariantCulture)); break; case 'R': sb.Append(t.ToString("HH:mm", CultureInfo.InvariantCulture)); break;
                case 'c': sb.Append(t.ToString("ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture)); break;
                case '%': sb.Append('%'); break; case 'n': sb.Append('\n'); break; case 't': sb.Append('\t'); break;
                default: sb.Append('%').Append(fmt[i]); break;
            }
        }
        return sb.ToString();
    }

    private void InitTime()
    {
        var T = TimeClass;
        DefS(T, "now", -1, (it, self, a, b) => it.NewTime(DateTime.UtcNow, false, (RClass)self!));
        DefS(T, "at", -1, (it, self, a, b) => it.NewTime(Epoch.AddSeconds(it.ToDouble(a[0])), false, (RClass)self!));
        Func<bool, NativeFn> mk = utc => (it, self, a, b) =>
        {
            int V(int i, int dflt) => a.Length > i && a[i] != null ? (int)it.ToInt(a[i]) : dflt;
            var dt = new DateTime(V(0, 1970), V(1, 1), V(2, 1), V(3, 0), V(4, 0), V(5, 0), DateTimeKind.Unspecified);
            var u = utc ? DateTime.SpecifyKind(dt, DateTimeKind.Utc) : TimeZoneInfo.ConvertTimeToUtc(dt, TimeZoneInfo.Local);
            return it.NewTime(u, utc, (RClass)self!);
        };
        DefS(T, "utc", -1, mk(true)); DefS(T, "gm", -1, mk(true)); DefS(T, "local", -1, mk(false)); DefS(T, "mktime", -1, mk(false)); DefS(T, "new", -1, (it, self, a, b) => a.Length == 0 ? it.NewTime(DateTime.UtcNow, false, (RClass)self!) : mk(false)(it, self, a, b));
        Def(T, "to_i", 0, (it, self, a, b) => (long)Math.Floor((it.TD(self).Utc - Epoch).TotalSeconds)); Alias(T, "tv_sec", "to_i");
        Def(T, "to_f", 0, (it, self, a, b) => (it.TD(self).Utc - Epoch).TotalSeconds);
        Def(T, "usec", 0, (it, self, a, b) => (long)(it.TD(self).Utc.Ticks % 10000000 / 10));
        Def(T, "year", 0, (it, self, a, b) => (long)it.TD(self).Local.Year); Def(T, "month", 0, (it, self, a, b) => (long)it.TD(self).Local.Month); Alias(T, "mon", "month");
        Def(T, "day", 0, (it, self, a, b) => (long)it.TD(self).Local.Day); Alias(T, "mday", "day");
        Def(T, "hour", 0, (it, self, a, b) => (long)it.TD(self).Local.Hour); Def(T, "min", 0, (it, self, a, b) => (long)it.TD(self).Local.Minute); Def(T, "sec", 0, (it, self, a, b) => (long)it.TD(self).Local.Second);
        Def(T, "wday", 0, (it, self, a, b) => (long)(int)it.TD(self).Local.DayOfWeek); Def(T, "yday", 0, (it, self, a, b) => (long)it.TD(self).Local.DayOfYear);
        Def(T, "utc", 0, (it, self, a, b) => { it.TD(self).IsUtc = true; return self; }); Alias(T, "getutc", "utc"); Alias(T, "gmtime", "utc");
        Def(T, "localtime", -1, (it, self, a, b) => { it.TD(self).IsUtc = false; return self; }); Alias(T, "getlocal", "localtime");
        Def(T, "utc?", 0, (it, self, a, b) => Bool(it.TD(self).IsUtc));
        Def(T, "+", 1, (it, self, a, b) => it.NewTime(it.TD(self).Utc.AddSeconds(it.ToDouble(a[0])), it.TD(self).IsUtc));
        Def(T, "-", 1, (it, self, a, b) => a[0] is RObject o && o.Data is TimeData od ? (it.TD(self).Utc - od.Utc).TotalSeconds : it.NewTime(it.TD(self).Utc.AddSeconds(-it.ToDouble(a[0])), it.TD(self).IsUtc));
        Def(T, "<=>", 1, (it, self, a, b) => a[0] is RObject o && o.Data is TimeData od ? (long)it.TD(self).Utc.CompareTo(od.Utc) : null);
        Def(T, "==", 1, (it, self, a, b) => Bool(a[0] is RObject o && o.Data is TimeData od && od.Utc == it.TD(self).Utc));
        Def(T, "hash", 0, (it, self, a, b) => (long)it.TD(self).Utc.GetHashCode());
        Def(T, "strftime", 1, (it, self, a, b) => new RString(it.Strftime(it.TD(self).Local, it.RStr(a[0]).Value, it.TD(self))));
        Def(T, "to_s", 0, (it, self, a, b) => new RString(it.Strftime(it.TD(self).Local, it.TD(self).IsUtc ? "%Y-%m-%d %H:%M:%S UTC" : "%Y-%m-%d %H:%M:%S %z", it.TD(self)))); Alias(T, "inspect", "to_s");
        Def(T, "to_a", 0, (it, self, a, b) => { var l = it.TD(self).Local; return new RArray(new List<object?> { (long)l.Second, (long)l.Minute, (long)l.Hour, (long)l.Day, (long)l.Month, (long)l.Year }); });
    }

    // ------------------------------------------------------------ Marshal (format 4.8)
    private sealed class MarshalWriter
    {
        public readonly List<byte> B = new(); readonly Interp it; readonly Dictionary<string, int> syms = new(); readonly Dictionary<object, int> objs = new(ReferenceEqualityComparer.Instance); int limitDepth;
        public MarshalWriter(Interp i) { it = i; B.Add(4); B.Add(8); }
        void Long(long n)
        {
            if (n == 0) { B.Add(0); return; }
            if (n > 0 && n < 123) { B.Add((byte)(n + 5)); return; }
            if (n < 0 && n > -124) { B.Add((byte)((n - 5) & 0xFF)); return; }
            var tmp = new List<byte>(); var x = n;
            for (var i = 0; i < 4; i++) { tmp.Add((byte)(x & 0xFF)); x >>= 8; if (x == 0 && n > 0) break; if (x == -1 && n < 0) break; }
            B.Add((byte)(n < 0 ? -tmp.Count : tmp.Count)); B.AddRange(tmp);
        }
        void Bytes(byte[] b) { Long(b.Length); B.AddRange(b); }
        void Sym(string s)
        {
            if (syms.TryGetValue(s, out var idx)) { B.Add((byte)';'); Long(idx); return; }
            syms[s] = syms.Count; B.Add((byte)':'); Bytes(Encoding.UTF8.GetBytes(s));
        }
        bool Link(object o) { if (objs.TryGetValue(o, out var idx)) { B.Add((byte)'@'); Long(idx); return true; } objs[o] = objs.Count; return false; }
        void ClassName(RClass c) { var n = it.RealClass(c).Name; if (string.IsNullOrEmpty(n)) throw it.TypeError("can't dump anonymous class " + it.Inspect(c)); Sym(n); }
        public void Write(object? v)
        {
            if (++limitDepth > 3000) throw it.ArgError("exceed depth limit");
            try { Write0(v); } finally { limitDepth--; }
        }
        void Write0(object? v)
        {
            switch (v)
            {
                case null: B.Add((byte)'0'); return;
                case bool b: B.Add((byte)(b ? 'T' : 'F')); return;
                case long l:
                    if (l >= -(1L << 30) && l < (1L << 30)) { B.Add((byte)'i'); Long(l); }
                    else WriteBig(l); return;
                case BigInteger bi: WriteBig(bi); return;
                case double d:
                {
                    if (Link(d is double ? new object() : v!)) return;
                    B.Add((byte)'f');
                    var s = double.IsNaN(d) ? "nan" : double.IsPositiveInfinity(d) ? "inf" : double.IsNegativeInfinity(d) ? "-inf" : d == 0 ? (1 / d < 0 ? "-0" : "0") : FloatToS(d).Replace(".0", d == Math.Floor(d) && Math.Abs(d) < 1e16 ? "" : ".0");
                    if (d == Math.Floor(d) && Math.Abs(d) < 1e16 && !double.IsInfinity(d)) s = ((long)d).ToString();
                    Bytes(Encoding.ASCII.GetBytes(s)); return;
                }
                case RSymbol sy: Sym(sy.Name); return;
                case RString s:
                {
                    if (Link(s)) return;
                    B.Add((byte)'I'); B.Add((byte)'"'); Bytes(s.ToBytes());
                    if (s.Binary) { Long(0); } else { Long(1); Sym("E"); B.Add((byte)'T'); }
                    return;
                }
                case RArray a:
                    if (Link(a)) return;
                    B.Add((byte)'['); Long(a.L.Count); foreach (var x in a.L.ToList()) Write(x); return;
                case RHash h:
                    if (Link(h)) return;
                    if (h.DefaultProc != null) throw it.TypeError("can't dump hash with default proc");
                    B.Add((byte)(h.Default != null ? '}' : '{')); Long(h.Count);
                    foreach (var p in h.Snapshot()) { Write(p.Key); Write(p.Value); }
                    if (h.Default != null) Write(h.Default); return;
                case RRange r:
                    if (Link(r)) return;
                    B.Add((byte)'o'); Sym("Range"); Long(3); Sym("excl"); Write(Bool(r.Exclusive)); Sym("begin"); Write(r.Begin); Sym("end"); Write(r.End); return;
                case RRegexp rx:
                {
                    if (Link(rx)) return;
                    B.Add((byte)'I'); B.Add((byte)'/'); Bytes(Encoding.UTF8.GetBytes(rx.Source)); B.Add((byte)((rx.Flags.Contains('i') ? 1 : 0) | (rx.Flags.Contains('x') ? 2 : 0) | (rx.Flags.Contains('m') ? 4 : 0)));
                    Long(1); Sym("E"); B.Add((byte)'F'); return;
                }
                case RClass c: if (Link(c)) return; B.Add((byte)(c.IsModule ? 'm' : 'c')); Bytes(Encoding.UTF8.GetBytes(c.Name)); return;
                case RProc: throw it.TypeError("no _dump_data is defined for class Proc");
                case RObject o: WriteObject(o); return;
            }
            throw it.TypeError($"can't dump {it.ClassOf(v).Name}");
        }
        void WriteBig(BigInteger v)
        {
            B.Add((byte)'l'); B.Add((byte)(v.Sign < 0 ? '-' : '+')); var bytes = BigInteger.Abs(v).ToByteArray(true, false).ToList();
            if (bytes.Count % 2 == 1) bytes.Add(0);
            Long(bytes.Count / 2); B.AddRange(bytes);
        }
        void WriteBig(long l) => WriteBig(new BigInteger(l));
        void WriteObject(RObject o)
        {
            var cls = it.RealClass(o.Class);
            if (it.FindMethod(it.ClassOfForDispatch(o), "marshal_dump") is { })
            {
                if (Link(o)) return;
                var data = it.Send(o, "marshal_dump");
                B.Add((byte)'U'); ClassName(cls); Write(data); return;
            }
            if (it.FindMethod(it.ClassOfForDispatch(o), "_dump") is { })
            {
                var data = it.Send(o, "_dump", -1L);
                if (data is not RString ds) throw it.TypeError("_dump() must return string");
                if (!ds.Binary) B.Add((byte)'I');
                B.Add((byte)'u'); ClassName(cls); Bytes(ds.ToBytes());
                if (!ds.Binary) { Long(1); Sym("E"); B.Add((byte)'T'); }
                if (!objs.ContainsKey(o)) objs[o] = objs.Count;
                return;
            }
            if (Link(o)) return;
            switch (o.Data)
            {
                case StructData sd:
                {
                    B.Add((byte)'S'); ClassName(cls); var fields = it.StructFields(cls); Long(fields.Length);
                    for (var i = 0; i < fields.Length; i++) { Sym(fields[i]); Write(sd.Values[i]); }
                    return;
                }
                case ExcData:
                {
                    B.Add((byte)'o'); ClassName(cls); var ex = (ExcData)o.Data; var iv = it.IvarNames(o).ToList();
                    Long(2 + iv.Count); Sym("mesg"); Write(ex.Message); Sym("bt"); Write(ex.Backtrace); foreach (var n in iv) { Sym(n); Write(o.GetIvar(n)); }
                    return;
                }
                case null: break;
                default:
                    if (o.Data is RHash && it.SetClass != null && cls.IsSubclassOf(it.SetClass)) { B.Add((byte)'o'); ClassName(cls); Long(1); Sym("hash"); Write(o.Data); return; }
                    throw it.TypeError($"no _dump_data is defined for class {cls.Name}");
            }
            B.Add((byte)'o'); ClassName(cls);
            var names = it.IvarNames(o).ToList(); Long(names.Count);
            foreach (var n in names) { Sym(n); Write(o.GetIvar(n)); }
        }
    }

    public RClass ClassOfForDispatch(RObject o) => o.Class;
    private string[] StructFields(RClass c) { for (var k = c; k != null; k = k.Super) if (k.Attached is string[] f) return f; return Array.Empty<string>(); }

    private sealed class MarshalReader
    {
        readonly byte[] d; int p; readonly Interp it; readonly List<string> syms = new(); readonly List<object?> objs = new(); readonly RProc? proc; readonly bool freeze;
        public MarshalReader(Interp i, byte[] data, RProc? pr = null) { it = i; d = data; proc = pr; if (d.Length < 2) throw it.ArgError("marshal data too short"); if (d[0] != 4 || d[1] > 8) throw it.TypeError($"incompatible marshal file format (can't be read)\n\tformat version 4.8 required; {d[0]}.{d[1]} given"); p = 2; }
        byte Byte() { if (p >= d.Length) throw it.ArgError("marshal data too short"); return d[p++]; }
        long Long()
        {
            var c = (sbyte)Byte();
            if (c == 0) return 0;
            if (c > 0) { if (c > 4) return c - 5; long x = 0; for (var i = 0; i < c; i++) x |= (long)Byte() << (8 * i); return x; }
            if (c < -4) return c + 5;
            { long x = -1; var n = -c; for (var i = 0; i < n; i++) { x &= ~(0xFFL << (8 * i)); x |= (long)Byte() << (8 * i); } return x; }
        }
        byte[] Bytes() { var n = (int)Long(); if (n < 0 || p + n > d.Length) throw it.ArgError("marshal data too short"); var r = new byte[n]; Array.Copy(d, p, r, 0, n); p += n; return r; }
        string SymBody() { var s = Encoding.UTF8.GetString(Bytes()); syms.Add(s); return s; }
        string ReadSym()
        {
            var t = (char)Byte();
            if (t == ':') return SymBody();
            if (t == ';') return syms[(int)Long()];
            if (t == 'I') { var s = ReadSym(); return s; }
            throw it.ArgError($"dump format error for symbol(0x{(int)t:x})");
        }
        RClass ClassByName(string n)
        {
            object? cur = it.ObjectClass;
            foreach (var part in n.Split("::"))
            {
                if (cur is not RClass c || !c.Consts.TryGetValue(part, out cur)) { if (cur is RClass cc && it.ObjectClass.Consts.TryGetValue(part, out cur)) { } else throw it.ArgError($"undefined class/module {n}"); }
            }
            return (RClass)cur!;
        }
        object? Reg(object? o) { objs.Add(o); return o; }
        public int Consumed => p;
        public object? Read()
        {
            var v = Read0(null);
            return v;
        }
        object? Post(object? v) => proc != null ? it.CallProcFull(proc, new[] { v }, null) : v;
        object? Read0(object? dummy)
        {
            var t = (char)Byte();
            switch (t)
            {
                case '0': return Post(null); case 'T': return Post(True); case 'F': return Post(False);
                case 'i': return Post(Long());
                case ':': return Post(RSymbol.Get(SymBody()));
                case ';': return Post(RSymbol.Get(syms[(int)Long()]));
                case '@': { var i = (int)Long(); if (i >= objs.Count) throw it.ArgError("dump format error (unlinked)"); return objs[i]; }
                case 'I':
                {
                    var inner = (char)d[p];
                    var o = ReadWithIvars();
                    return Post(o);
                }
                case '"': { var s = Reg(new RString(Latin1(Bytes())) { Binary = true }); return Post(s); }
                case 'f': { var s = Encoding.ASCII.GetString(Bytes()); var nul = s.IndexOf('\0'); if (nul >= 0) s = s.Substring(0, nul); var f = s == "nan" ? double.NaN : s == "inf" ? double.PositiveInfinity : s == "-inf" ? double.NegativeInfinity : double.Parse(s, CultureInfo.InvariantCulture); return Post(Reg(f)); }
                case 'l':
                {
                    var sign = (char)Byte(); var n = (int)Long() * 2; var raw = new byte[n]; for (var i = 0; i < n; i++) raw[i] = Byte();
                    var bi = new BigInteger(raw, true, false); if (sign == '-') bi = -bi; return Post(Reg(Normalize(bi)));
                }
                case '[': { var n = (int)Long(); var a = new RArray(); Reg(a); for (var i = 0; i < n; i++) a.L.Add(Read0(null)); return Post(a); }
                case '{': case '}':
                {
                    var n = (int)Long(); var h = new RHash(); Reg(h);
                    for (var i = 0; i < n; i++) { var k = Read0(null); var val = Read0(null); h.Set(k, val); }
                    if (t == '}') h.Default = Read0(null); return Post(h);
                }
                case 'c': case 'm': case 'M': { var n = Encoding.UTF8.GetString(Bytes()); return Post(Reg(ClassByName(n))); }
                case 'o':
                {
                    var cn = ReadSym(); var cls = ClassByName(cn);
                    if (cls == it.RangeClass || cn == "Range")
                    {
                        var idx = objs.Count; objs.Add(null); var n = (int)Long(); object? b = null, e = null; var ex = false;
                        for (var i = 0; i < n; i++) { var k = ReadSym(); var v = Read0(null); if (k == "begin") b = v; else if (k == "end") e = v; else if (k == "excl") ex = Truthy(v); }
                        var r = new RRange(b, e, ex); objs[idx] = r; return Post(r);
                    }
                    var o = it.Allocate(cls); Reg(o); var cnt = (int)Long();
                    for (var i = 0; i < cnt; i++)
                    {
                        var k = ReadSym(); var v = Read0(null);
                        if (o.Data is ExcData ed) { if (k == "mesg") { ed.Message = v; continue; } if (k == "bt") { ed.Backtrace = v as RArray; continue; } }
                        if (o.Data is RHash && k == "hash") { o.Data = v; continue; }
                        o.SetIvar(k, v);
                    }
                    return Post(o);
                }
                case 'S':
                {
                    var cls = ClassByName(ReadSym()); var o = it.Allocate(cls); Reg(o); var n = (int)Long(); var fields = it.StructFields(cls); var sd = (StructData)o.Data!;
                    for (var i = 0; i < n; i++) { var k = ReadSym(); var v = Read0(null); var fi = Array.IndexOf(fields, k); if (fi >= 0) sd.Values[fi] = v; }
                    return Post(o);
                }
                case 'u':
                {
                    var cls = ClassByName(ReadSym()); var raw = Bytes(); var s = new RString(Latin1(raw)) { Binary = true };
                    var r = it.Send(cls, "_load", s); Reg(r); return Post(r);
                }
                case 'U':
                {
                    var cls = ClassByName(ReadSym()); var o = it.Allocate(cls); Reg(o); var data = Read0(null); it.Send(o, "marshal_load", data); return Post(o);
                }
                case '/':
                {
                    var src = Encoding.UTF8.GetString(Bytes()); var f = Byte(); var fl = (((f & 1) != 0) ? "i" : "") + (((f & 2) != 0) ? "x" : "") + (((f & 4) != 0) ? "m" : ""); return Post(Reg(it.MakeRegexp(src, fl)));
                }
                case 'e': { var m = ClassByName(ReadSym()); var o = Read0(null); it.Send(o, "extend", m); return o; }
                case 'C': { ReadSym(); return Read0(null); }
                case 'd': throw it.TypeError("dump format error (user type 'd')");
            }
            throw it.ArgError($"dump format error(0x{(int)t:x})");
        }
        object? ReadWithIvars()
        {
            var t = (char)d[p];
            object? o;
            // Strings / regexps / user-dumped data carry their encoding ivars.
            if (t == '"') { p++; var s = new RString(Latin1(Bytes())) { Binary = true }; Reg(s); o = s; }
            else if (t == 'u') { p++; var cls = ClassByName(ReadSym()); var raw = Bytes(); var s = new RString(Latin1(raw)) { Binary = true }; var idx = objs.Count; objs.Add(null); var ivn = (int)Long(); for (var i = 0; i < ivn; i++) { var k = ReadSym(); var v = Read0(null); if (k == "E") s.Binary = !Truthy(v); } if (!s.Binary) { s.Value = Encoding.UTF8.GetString(s.ToBytesFromLatin1()); } var r = it.Send(cls, "_load", s); objs[idx] = r; return r; }
            else if (t == '/') { p++; var src = Encoding.UTF8.GetString(Bytes()); var f = Byte(); var fl = (((f & 1) != 0) ? "i" : "") + (((f & 2) != 0) ? "x" : "") + (((f & 4) != 0) ? "m" : ""); o = Reg(it.MakeRegexp(src, fl)); }
            else { o = Read0(null); }
            var n = (int)Long();
            for (var i = 0; i < n; i++)
            {
                var k = ReadSym(); var v = Read0(null);
                if (o is RString rs && (k == "E" || k == "encoding")) { var utf = k == "E" ? Truthy(v) : v is RString es && es.Value.Equals("UTF-8", StringComparison.OrdinalIgnoreCase); if (utf) { var raw8 = rs.ToBytesFromLatin1(); try { rs.Value = new UTF8Encoding(false, true).GetString(raw8); rs.Binary = false; } catch (ArgumentException) { /* bytes that are no UTF-8 (compressed script data) stay as bytes */ } } else if (k == "E") { rs.Value = rs.Value; rs.Binary = false; } }
                else if (o is RObject ro) ro.SetIvar(k, v);
            }
            return o;
        }
        static string Latin1(byte[] b) => string.Concat(b.Select(x => (char)x));
    }

    private void InitMarshal()
    {
        var M = NewBuiltinClass("Marshal", null, true);
        M.Consts["MAJOR_VERSION"] = 4L; M.Consts["MINOR_VERSION"] = 8L;
        DefS(M, "dump", -1, (it, self, a, b) => { var w = new MarshalWriter(it); w.Write(a[0]); var s = RString.FromBytes(w.B.ToArray(), true); if (a.Length > 1 && a[1] is not long) { it.Send(a[1], "write", s); return a[1]; } return s; });
        DefS(M, "load", -1, (it, self, a, b) => { RString s; if (a[0] is RString rs) s = rs; else if (it.RespondTo(a[0], "read")) s = it.Send(a[0], "read", (long)int.MaxValue) as RString ?? throw it.ArgError("marshal data too short"); else throw it.TypeError("instance of IO needed"); var proc = a.Length > 1 ? a[1] as RProc : null; if (a[0] is RString) return new MarshalReader(it, s.ToBytes(), proc).Read(); var bytesRead = s.ToBytes(); var start = it.RespondTo(a[0], "pos") && it.RespondTo(a[0], "seek") && it.Send(a[0], "pos") is long endPos ? endPos - bytesRead.Length : (long?)null; var rd = new MarshalReader(it, bytesRead, proc); var val = rd.Read(); if (start.HasValue) it.Send(a[0], "seek", start.Value + rd.Consumed); return val; });
        Alias(SingletonOf(M), "restore", "load");
    }

    public sealed class BindingBox { public object? Self; }
    // ------------------------------------------------------------ misc: ObjectSpace, GC, Process, Set
    private void InitMisc()
    {
        InitSet();
        InitFiber();
        {
            var Bd = NewBuiltinClass("Binding", ObjectClass);
            DefPrivate(KernelModule, "binding", 0, (it, self, a, b) => new RObject(Bd) { Data = new BindingBox { Self = self } });
            Def(Bd, "eval", -1, (it, self, a, b) => it.Eval(it.RStr(a[0]).Value, "(eval)", ((BindingBox)((RObject)self!).Data!).Self));
            Def(Bd, "receiver", 0, (it, self, a, b) => ((BindingBox)((RObject)self!).Data!).Self);
            DefPrivate(KernelModule, "eval", -1, (it, self, a, b) => it.Eval(it.RStr(a[0]).Value, a.Length > 2 ? it.ToStr(a[2]) : "(eval)", a.Length > 1 && a[1] is RObject { Data: BindingBox bb } ? bb.Self : self));
        }
        {
            var IO = (RClass)ObjectClass.Consts["IO"]!;
            void W(Interp it, object? self, string text) { if (self is RObject { Data: "stderr" }) it.ErrOutput?.Invoke(text); else it.Output?.Invoke(text); }
            Def(IO, "puts", -1, (it, self, a, b) => { var sb = new StringBuilder(); if (a.Length == 0) sb.Append('\n'); foreach (var x in a) it.FormatPuts(x, sb); W(it, self, sb.ToString()); return null; });
            Def(IO, "print", -1, (it, self, a, b) => { W(it, self, string.Concat(a.Select(x => it.ToStr(x)))); return null; });
            Def(IO, "write", -1, (it, self, a, b) => { var t = string.Concat(a.Select(x => it.ToStr(x))); W(it, self, t); return (long)t.Length; });
            Def(IO, "<<", 1, (it, self, a, b) => { W(it, self, it.ToStr(a[0])); return self; });
            Def(IO, "printf", -1, (it, self, a, b) => { W(it, self, it.Format(it.RStr(a[0]).Value, a, 1)); return null; });
            Def(IO, "p", -1, (it, self, a, b) => { W(it, self, string.Concat(a.Select(x => it.Inspect(x) + "\n"))); return null; });
            Def(IO, "flush", 0, (it, self, a, b) => self); Def(IO, "sync", 0, (it, self, a, b) => True); Def(IO, "sync=", 1, (it, self, a, b) => a[0]); Def(IO, "fsync", 0, (it, self, a, b) => 0L);
            Def(IO, "tty?", 0, (it, self, a, b) => False); Alias(IO, "isatty", "tty?"); Def(IO, "fileno", 0, (it, self, a, b) => self is RObject { Data: "stderr" } ? 2L : 1L);
        }
        Def(KernelModule, "<=>", 1, (it, self, a, b) => it.Equal(self, a[0]) ? 0L : null);
        var G = NewBuiltinClass("GC", null, true);
        DefS(G, "start", -1, (it, self, a, b) => null); DefS(G, "enable", 0, (it, self, a, b) => False); DefS(G, "disable", 0, (it, self, a, b) => False); DefS(G, "stress", 0, (it, self, a, b) => False); DefS(G, "count", 0, (it, self, a, b) => 0L);
        var O = NewBuiltinClass("ObjectSpace", null, true);
        DefS(O, "garbage_collect", -1, (it, self, a, b) => null);
        DefS(O, "each_object", -1, (it, self, a, b) => 0L);
        var P = NewBuiltinClass("Process", null, true);
        P.Consts["CLOCK_MONOTONIC"] = 1L; P.Consts["CLOCK_REALTIME"] = 0L; P.Consts["CLOCK_PROCESS_CPUTIME_ID"] = 2L;
        DefS(P, "clock_gettime", -1, (it, self, a, b) => { var s = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency; if (a.Length > 1 && a[1] is RSymbol u) { if (u.Name == "millisecond") return (long)(s * 1000); if (u.Name == "microsecond") return (long)(s * 1e6); if (u.Name == "float_millisecond") return s * 1000; } return s; });
        DefS(P, "pid", 0, (it, self, a, b) => 1L);
        var RbCfg = NewBuiltinClass("RbConfig", null, true);
        ObjectClass.Consts["RUBY_VERSION"] = new RString("1.9.2") { Frozen = true }; ObjectClass.Consts["RUBY_PLATFORM"] = new RString("universal-managed") { Frozen = true };
        ObjectClass.Consts["RUBY_ENGINE"] = new RString("universalrpg") { Frozen = true }; ObjectClass.Consts["RUBY_PATCHLEVEL"] = 0L; ObjectClass.Consts["RUBY_RELEASE_DATE"] = new RString("2026-01-01") { Frozen = true };
        ObjectClass.Consts["ARGV"] = new RArray(); ObjectClass.Consts["ENV"] = new RHash();
        var Sig = NewBuiltinClass("Signal", null, true); DefS(Sig, "trap", -1, (it, self, a, b) => null);
    }
}
