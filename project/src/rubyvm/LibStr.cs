using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace UniversalRPG.RubyVm;

public sealed partial class Interp
{
    // ------------------------------------------------------------------ Regexp support

    public RRegexp MakeRegexp(string source, string flags)
    {
        var opts = RegexOptions.Multiline | RegexOptions.CultureInvariant;
        if (flags.Contains('i')) opts |= RegexOptions.IgnoreCase;
        if (flags.Contains('m')) opts |= RegexOptions.Singleline;
        if (flags.Contains('x')) opts |= RegexOptions.IgnorePatternWhitespace;
        try
        {
            return new RRegexp { Source = source, Flags = new string(flags.Where(c => "imx".IndexOf(c) >= 0).ToArray()), Rx = new Regex(TranslateRegex(source), opts, TimeSpan.FromSeconds(2)) };
        }
        catch (ArgumentException e) { throw MakeError(RegexpErrorClass, e.Message + ": /" + source + "/"); }
    }

    private static string TranslateRegex(string s)
    {
        var sb = new StringBuilder(); var inClass = 0;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '\\' && i + 1 < s.Length)
            {
                var n = s[++i];
                switch (n)
                {
                    case 'h': sb.Append(inClass > 0 ? "0-9a-fA-F" : "[0-9a-fA-F]"); break;
                    case 'H': sb.Append("[^0-9a-fA-F]"); break;
                    case 'Z': sb.Append(@"(?=\n?\z)"); break;
                    case 'z': sb.Append(@"\z"); break;
                    case 'A': sb.Append(@"\A"); break;
                    case 'R': sb.Append(@"(?:\r\n|\n|\r)"); break;
                    case 'k': sb.Append(@"\k"); break;
                    case 'e': sb.Append(@"\x1b"); break;
                    default: sb.Append('\\').Append(n); break;
                }
                continue;
            }
            if (c == '[')
            {
                if (i + 1 < s.Length && s[i + 1] == ':' && inClass > 0)
                {
                    var end = s.IndexOf(":]", i + 2, StringComparison.Ordinal);
                    if (end > 0)
                    {
                        var name = s.Substring(i + 2, end - i - 2); var neg = name.StartsWith('^'); if (neg) name = name.Substring(1);
                        var cls = name switch { "alpha" => @"\p{L}", "digit" => @"0-9", "alnum" => @"\p{L}\p{N}", "upper" => @"\p{Lu}", "lower" => @"\p{Ll}", "space" => @"\s", "punct" => @"\p{P}\p{S}", "xdigit" => "0-9a-fA-F", "word" => @"\w", "blank" => @" \t", "cntrl" => @"\p{Cc}", "print" => @"\P{C}", "graph" => @"\p{L}\p{N}\p{P}\p{S}", _ => @"\w" };
                        sb.Append(cls); i = end + 1; continue;
                    }
                }
                inClass++; sb.Append(c);
                if (i + 1 < s.Length && s[i + 1] == '^') { sb.Append('^'); i++; }
                if (i + 1 < s.Length && s[i + 1] == ']') { sb.Append("\\]"); i++; }
                continue;
            }
            if (c == ']' && inClass > 0) { inClass--; sb.Append(c); continue; }
            if (c == '(' && i + 2 < s.Length && s[i + 1] == '?' && s[i + 2] == '<' && i + 3 < s.Length && s[i + 3] != '=' && s[i + 3] != '!') { sb.Append("(?<"); i += 2; continue; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    private RRegexp ToRegex(object? v, bool escapeStrings = true)
    {
        if (v is RRegexp r) return r;
        if (v is RString s) return MakeRegexp(escapeStrings ? Regex.Escape(s.Value).Replace("\\ ", " ") : s.Value, "");
        throw TypeError($"wrong argument type {ClassOf(v).Name} (expected Regexp)");
    }

    private RObject MakeMatch(Match m, string input, RRegexp rx) => new RObject(MatchDataClass) { Data = new MatchInfo { M = m, Input = input, Rx = rx } };
    public sealed class MatchInfo { public Match M = null!; public string Input = ""; public RRegexp Rx = null!; }

    private object? MatchGroup(int n)
    {
        if (LastMatch?.Data is not MatchInfo mi || !mi.M.Success || n >= mi.M.Groups.Count) return null;
        var g = mi.M.Groups[n]; return g.Success ? new RString(g.Value) : null;
    }

    private object? DoMatch(RRegexp rx, string s, int start = 0)
    {
        if (start < 0 || start > s.Length) { LastMatch = null; return null; }
        var m = rx.Rx.Match(s, start);
        if (!m.Success) { LastMatch = null; return null; }
        LastMatch = MakeMatch(m, s, rx); return LastMatch;
    }

    private void InitRegexp()
    {
        var R = RegexpClass;
        DefS(R, "new", -1, (it, self, a, b) =>
        {
            if (a[0] is RRegexp rr) return rr;
            var fl = "";
            if (a.Length > 1) { if (a[1] is long o) { if ((o & 1) != 0) fl += "i"; if ((o & 2) != 0) fl += "x"; if ((o & 4) != 0) fl += "m"; } else if (Truthy(a[1])) fl = "i"; }
            return it.MakeRegexp(it.RStr(a[0]).Value, fl);
        });
        Alias(SingletonOf(R), "compile", "new");
        DefS(R, "escape", 1, (it, self, a, b) => new RString(Regex.Escape(it.SymOrStr(a[0])).Replace("\\ ", "\\ ").Replace("]", "\\]").Replace("}", "\\}")));
        Alias(SingletonOf(R), "quote", "escape");
        DefS(R, "union", -1, (it, self, a, b) => { var items = a.Length == 1 && a[0] is RArray ar ? ar.L.ToArray() : a; return it.MakeRegexp(string.Join("|", items.Select(x => x is RRegexp r ? r.Source : Regex.Escape(it.ToStr(x)))), ""); });
        DefS(R, "last_match", -1, (it, self, a, b) => a.Length == 0 ? it.LastMatch : it.MatchGroup((int)it.ToInt(a[0])));
        R.Consts["IGNORECASE"] = 1L; R.Consts["EXTENDED"] = 2L; R.Consts["MULTILINE"] = 4L;
        Def(R, "match", -1, (it, self, a, b) => a[0] == null ? (it.LastMatch = null) : it.DoMatch((RRegexp)self!, it.SymOrStr(a[0]), a.Length > 1 ? (int)it.ToInt(a[1]) : 0));
        Def(R, "match?", -1, (it, self, a, b) => Bool(a[0] != null && ((RRegexp)self!).Rx.IsMatch(it.SymOrStr(a[0]))));
        Def(R, "=~", 1, (it, self, a, b) => { if (a[0] == null) { it.LastMatch = null; return null; } var m = it.DoMatch((RRegexp)self!, it.SymOrStr(a[0])); return m == null ? null : (long)((MatchInfo)((RObject)m).Data!).M.Index; });
        Def(R, "===", 1, (it, self, a, b) => { if (a[0] is not (RString or RSymbol)) return False; return Bool(it.DoMatch((RRegexp)self!, it.SymOrStr(a[0])) != null); });
        Def(R, "source", 0, (it, self, a, b) => new RString(((RRegexp)self!).Source));
        Def(R, "to_s", 0, (it, self, a, b) => new RString(((RRegexp)self!).ToSource()));
        Def(R, "inspect", 0, (it, self, a, b) => new RString("/" + ((RRegexp)self!).Source + "/" + ((RRegexp)self!).Flags));
        Def(R, "options", 0, (it, self, a, b) => { var f = ((RRegexp)self!).Flags; return (long)((f.Contains('i') ? 1 : 0) | (f.Contains('x') ? 2 : 0) | (f.Contains('m') ? 4 : 0)); });
        Def(R, "casefold?", 0, (it, self, a, b) => Bool(((RRegexp)self!).Flags.Contains('i')));
        Def(R, "names", 0, (it, self, a, b) => new RArray(((RRegexp)self!).Rx.GetGroupNames().Where(n => !int.TryParse(n, out _)).Select(n => (object?)new RString(n))));
        Def(R, "==", 1, (it, self, a, b) => Bool(a[0] is RRegexp o && o.Source == ((RRegexp)self!).Source && o.Flags == ((RRegexp)self!).Flags));
        Def(R, "hash", 0, (it, self, a, b) => (long)((RRegexp)self!).Source.GetHashCode());
        Def(R, "freeze", 0, (it, self, a, b) => self);

        var M = MatchDataClass;
        MatchInfo MI(object? s) => (MatchInfo)((RObject)s!).Data!;
        object? G(Group g) => g.Success ? new RString(g.Value) : null;
        Def(M, "[]", -1, (it, self, a, b) =>
        {
            var m = MI(self).M;
            if (a[0] is long n) { if (n < 0) n += m.Groups.Count; return n >= 0 && n < m.Groups.Count ? G(m.Groups[(int)n]) : null; }
            var name = it.SymOrStr(a[0]); var g = m.Groups[name]; if (!g.Success && !MI(self).Rx.Rx.GetGroupNames().Contains(name)) throw it.IndexError($"undefined group name reference: {name}");
            return G(g);
        });
        Def(M, "to_a", 0, (it, self, a, b) => new RArray(MI(self).M.Groups.Cast<Group>().Select(g => G(g))));
        Def(M, "captures", 0, (it, self, a, b) => new RArray(MI(self).M.Groups.Cast<Group>().Skip(1).Select(g => G(g))));
        Def(M, "named_captures", 0, (it, self, a, b) => { var h = new RHash(); foreach (var n in MI(self).Rx.Rx.GetGroupNames()) if (!int.TryParse(n, out _)) h.Set(new RString(n), G(MI(self).M.Groups[n])); return h; });
        Def(M, "names", 0, (it, self, a, b) => new RArray(MI(self).Rx.Rx.GetGroupNames().Where(n => !int.TryParse(n, out _)).Select(n => (object?)new RString(n))));
        Def(M, "pre_match", 0, (it, self, a, b) => new RString(MI(self).Input.Substring(0, MI(self).M.Index)));
        Def(M, "post_match", 0, (it, self, a, b) => new RString(MI(self).Input.Substring(MI(self).M.Index + MI(self).M.Length)));
        Def(M, "to_s", 0, (it, self, a, b) => new RString(MI(self).M.Value));
        Def(M, "begin", 1, (it, self, a, b) => { var g = MI(self).M.Groups[(int)it.ToInt(a[0])]; return g.Success ? (long)g.Index : null; });
        Def(M, "end", 1, (it, self, a, b) => { var g = MI(self).M.Groups[(int)it.ToInt(a[0])]; return g.Success ? (long)(g.Index + g.Length) : null; });
        Def(M, "offset", 1, (it, self, a, b) => { var g = MI(self).M.Groups[(int)it.ToInt(a[0])]; return new RArray(new object?[] { (long)g.Index, (long)(g.Index + g.Length) }); });
        Def(M, "size", 0, (it, self, a, b) => (long)MI(self).M.Groups.Count); Alias(M, "length", "size");
        Def(M, "string", 0, (it, self, a, b) => new RString(MI(self).Input));
        Def(M, "regexp", 0, (it, self, a, b) => MI(self).Rx);
        Def(M, "values_at", -1, (it, self, a, b) => new RArray(a.Select(x => G(MI(self).M.Groups[(int)it.ToInt(x)]))));
        Def(M, "inspect", 0, (it, self, a, b) => new RString("#<MatchData " + it.Inspect(new RString(MI(self).M.Value)) + ">"));
    }

    // ------------------------------------------------------------------ String helpers

    public string InspectString(string s, bool binary = false)
    {
        var sb = new StringBuilder("\"");
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                case '\r': sb.Append("\\r"); break;
                case '\u001b': sb.Append("\\e"); break;
                case '\a': sb.Append("\\a"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\v': sb.Append("\\v"); break;
                case '#': if (i + 1 < s.Length && (s[i + 1] is '{' or '$' or '@')) sb.Append("\\#"); else sb.Append('#'); break;
                default:
                    if (c < 32 || c == 127 || (binary && c > 126)) sb.Append("\\x").Append(((int)c).ToString("X2"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    private static string InspectSymbol(string n)
    {
        if (n.Length == 0) return ":\"\"";
        if (Regex.IsMatch(n, @"^([A-Za-z_][A-Za-z0-9_]*[?!=]?|\[\]=?|<=>|===?|=~|!=|!~|[+\-*/%<>~!^&|]|\*\*|<<|>>|<=|>=|\+@|-@|@@?[A-Za-z_][A-Za-z0-9_]*|\$[A-Za-z_][A-Za-z0-9_]*)$")) return ":" + n;
        return ":\"" + n.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    private static int NormIdx(long i, int len) => (int)(i < 0 ? i + len : i);

    private object? StrAref(RString s, object?[] a)
    {
        var v = s.Value;
        if (a.Length == 2 && a[0] is not RRegexp)
        {
            var st = NormIdx(ToInt(a[0]), v.Length); var ln = (int)ToInt(a[1]);
            if (st < 0 || st > v.Length || ln < 0) return null;
            return new RString(v.Substring(st, Math.Min(ln, v.Length - st)));
        }
        switch (a[0])
        {
            case long l: { var i = NormIdx(l, v.Length); return i < 0 || i >= v.Length ? null : new RString(v[i].ToString()); }
            case double d: { var i = NormIdx((long)d, v.Length); return i < 0 || i >= v.Length ? null : new RString(v[i].ToString()); }
            case RRange r:
            {
                if (!RangeBounds(r, v.Length, out var st, out var ln)) return null;
                return new RString(v.Substring(st, ln));
            }
            case RString sub: return v.Contains(sub.Value) ? new RString(sub.Value) : null;
            case RRegexp rx:
            {
                var m = DoMatch(rx, v); if (m == null) return null;
                var grp = a.Length > 1 ? a[1] : 0L;
                var mi = (MatchInfo)((RObject)m).Data!;
                var g = grp is long gi ? mi.M.Groups[(int)gi] : mi.M.Groups[SymOrStr(grp)];
                return g.Success ? new RString(g.Value) : null;
            }
        }
        throw TypeError($"no implicit conversion of {ClassOf(a[0]).Name} into Integer");
    }

    public bool RangeBounds(RRange r, int len, out int start, out int count)
    {
        var b = r.Begin == null ? 0 : NormIdx(ToInt(r.Begin), len);
        var e = r.End == null ? len - 1 : NormIdx(ToInt(r.End), len);
        if (r.Exclusive && r.End != null) e--;
        start = b; count = 0;
        if (b < 0 || b > len) return false;
        if (e >= len) e = len - 1;
        count = Math.Max(0, e - b + 1); return true;
    }

    private string ExpandRepl(string repl, Match m)
    {
        if (repl.IndexOf('\\') < 0) return repl;
        var sb = new StringBuilder();
        for (var i = 0; i < repl.Length; i++)
        {
            if (repl[i] == '\\' && i + 1 < repl.Length)
            {
                var n = repl[++i];
                if (char.IsDigit(n)) { var g = m.Groups[n - '0']; sb.Append(g.Success ? g.Value : ""); }
                else if (n == '&') sb.Append(m.Value);
                else if (n == '`') sb.Append("");
                else if (n == 'k' && i + 1 < repl.Length && repl[i + 1] == '<') { var end = repl.IndexOf('>', i); sb.Append(m.Groups[repl.Substring(i + 2, end - i - 2)].Value); i = end; }
                else if (n == '\\') sb.Append('\\');
                else sb.Append('\\').Append(n);
            }
            else sb.Append(repl[i]);
        }
        return sb.ToString();
    }

    private string SubImpl(string s, object?[] a, RProc? blk, bool global)
    {
        var rx = ToRegex(a[0]);
        var count = 0;
        var result = new StringBuilder(); var pos = 0;
        var matches = global ? rx.Rx.Matches(s).Cast<Match>().ToList() : rx.Rx.Match(s) is { Success: true } m1 ? new List<Match> { m1 } : new List<Match>();
        foreach (var m in matches)
        {
            result.Append(s, pos, m.Index - pos);
            if (a.Length > 1)
            {
                if (a[1] is RHash h) { h.TryGet(new RString(m.Value), out var hv); result.Append(ToStr(hv)); }
                else result.Append(ExpandRepl(RStr(a[1]).Value, m));
            }
            else if (blk != null)
            {
                LastMatch = MakeMatch(m, s, rx);
                result.Append(ToStr(CallProcFull(blk, new object?[] { new RString(m.Value) }, null)));
            }
            pos = m.Index + m.Length; count++;
        }
        result.Append(s, pos, s.Length - pos);
        if (matches.Count > 0) LastMatch = MakeMatch(matches[^1], s, rx); else LastMatch = null;
        _lastSubCount = count;
        return result.ToString();
    }
    private int _lastSubCount;

    private static string TrExpand(string spec)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < spec.Length; i++)
        {
            if (spec[i] == '\\' && i + 1 < spec.Length) { sb.Append(spec[++i]); continue; }
            if (i + 2 < spec.Length && spec[i + 1] == '-') { for (var c = spec[i]; c <= spec[i + 2]; c++) sb.Append(c); i += 2; }
            else sb.Append(spec[i]);
        }
        return sb.ToString();
    }

    private string TrImpl(string s, string from, string to, bool squeeze)
    {
        var neg = from.Length > 1 && from[0] == '^'; if (neg) from = from.Substring(1);
        var f = TrExpand(from); var t = TrExpand(to);
        var sb = new StringBuilder(); char last = '\0'; var lastWasTr = false;
        foreach (var c in s)
        {
            int idx = f.IndexOf(c); var hit = neg ? idx < 0 : idx >= 0;
            if (!hit) { sb.Append(c); lastWasTr = false; continue; }
            if (t.Length == 0) { continue; }
            char r = neg ? t[^1] : (idx < t.Length ? t[idx] : t[^1]);
            if (squeeze && lastWasTr && last == r) continue;
            sb.Append(r); last = r; lastWasTr = true;
        }
        return sb.ToString();
    }

    private static bool InCharSet(char c, string[] specs)
    {
        foreach (var spec in specs)
        {
            var neg = spec.Length > 1 && spec[0] == '^'; var set = TrExpand(neg ? spec.Substring(1) : spec);
            if ((set.IndexOf(c) >= 0) == neg) return false;
        }
        return true;
    }

    private static string Succ(string s)
    {
        if (s.Length == 0) return "";
        var chars = s.ToCharArray(); var i = chars.Length - 1;
        var hasAlnum = chars.Any(char.IsLetterOrDigit);
        if (!hasAlnum) { chars[i]++; return new string(chars); }
        while (i >= 0)
        {
            var c = chars[i];
            if (!char.IsLetterOrDigit(c) || c > 127) { i--; continue; }
            if (c == 'z') { chars[i] = 'a'; }
            else if (c == 'Z') { chars[i] = 'A'; }
            else if (c == '9') { chars[i] = '0'; }
            else { chars[i]++; return new string(chars); }
            var j = i - 1; while (j >= 0 && !(char.IsLetterOrDigit(chars[j]) && chars[j] < 128)) j--;
            if (j < 0) { var ins = c == 'z' ? 'a' : c == 'Z' ? 'A' : '1'; return new string(chars, 0, i) + ins + new string(chars, i, chars.Length - i); }
            i = j;
        }
        return new string(chars);
    }

    private IEnumerable<string> SplitImpl(string s, object? pat, int limit)
    {
        var parts = new List<string>();
        if (pat == null || (pat is RString ps && ps.Value == " "))
        {
            var t = s.TrimStart(' ', '\t', '\n', '\r', '\f', '\v');
            if (t.Length == 0) return parts;
            var rx = new Regex(@"[ \t\n\r\f\v]+");
            if (limit > 0) parts.AddRange(rx.Split(t, limit)); else parts.AddRange(rx.Split(t));
            if (limit == 0) while (parts.Count > 0 && parts[^1].Length == 0) parts.RemoveAt(parts.Count - 1);
            return parts;
        }
        if (pat is RString sep)
        {
            if (sep.Value.Length == 0) { parts.AddRange(s.Select(c => c.ToString())); }
            else
            {
                var pos = 0;
                while (true)
                {
                    if (limit > 0 && parts.Count == limit - 1) { parts.Add(s.Substring(pos)); break; }
                    var i = s.IndexOf(sep.Value, pos, StringComparison.Ordinal);
                    if (i < 0) { parts.Add(s.Substring(pos)); break; }
                    parts.Add(s.Substring(pos, i - pos)); pos = i + sep.Value.Length;
                }
            }
        }
        else
        {
            var rx = ToRegex(pat); var pos = 0;
            if (s.Length == 0) return parts;
            foreach (Match m in rx.Rx.Matches(s))
            {
                if (limit > 0 && parts.Count == limit - 1) break;
                if (m.Length == 0) { if (m.Index >= s.Length) break; if (m.Index == 0 && pos == 0) { continue; } if (m.Index == pos) { continue; } }
                if (m.Length == 0) { parts.Add(s.Substring(pos, m.Index - pos)); pos = m.Index; }
                else { parts.Add(s.Substring(pos, m.Index - pos)); pos = m.Index + m.Length; }
                for (var g = 1; g < m.Groups.Count; g++) if (m.Groups[g].Success) parts.Add(m.Groups[g].Value);
            }
            parts.Add(s.Substring(pos));
        }
        if (limit == 0) while (parts.Count > 0 && parts[^1].Length == 0) parts.RemoveAt(parts.Count - 1);
        return parts;
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant();
    private static string SwapCase(string s) => new string(s.Select(c => char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c)).ToArray());

    private object? Bang(RString s, string result)
    {
        CheckFrozen(s);
        if (result == s.Value) return null;
        s.Value = result; return s;
    }

    private void InitString()
    {
        var S = StringClass;
        S.Allocator = c => new RObject(c);
        DefS(S, "new", -1, (it, self, a, b) => { var s = a.Length > 0 && a[0] is RString r ? new RString(r.Value) : new RString(""); return s; });
        Def(S, "initialize", -1, (it, self, a, b) => null);
        RString Rs(object? o) => (RString)o!;
        Def(S, "to_s", 0, (it, self, a, b) => self); Def(S, "to_str", 0, (it, self, a, b) => self);
        Def(S, "inspect", 0, (it, self, a, b) => new RString(it.InspectString(Rs(self).Value, Rs(self).Binary)));
        Def(S, "dump", 0, (it, self, a, b) => new RString(it.InspectString(Rs(self).Value, true)));
        Def(S, "to_sym", 0, (it, self, a, b) => RSymbol.Get(Rs(self).Value)); Alias(S, "intern", "to_sym");
        Def(S, "length", 0, (it, self, a, b) => (long)Rs(self).Length); Alias(S, "size", "length");
        Def(S, "bytesize", 0, (it, self, a, b) => (long)Rs(self).ToBytes().Length);
        Def(S, "bytes", 0, (it, self, a, b) => new RArray(Rs(self).ToBytes().Select(x => (object?)(long)x)));
        Def(S, "each_byte", 0, (it, self, a, b) => { foreach (var x in Rs(self).ToBytes()) it.CallProcFull(b!, new object?[] { (long)x }, null); return self; });
        Def(S, "getbyte", 1, (it, self, a, b) => { var by = Rs(self).ToBytes(); var i = NormIdx(it.ToInt(a[0]), by.Length); return i >= 0 && i < by.Length ? (long)by[i] : null; });
        Def(S, "chars", 0, (it, self, a, b) => new RArray(Rs(self).Value.Select(c => (object?)new RString(c.ToString()))));
        Def(S, "each_char", 0, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "each_char", a); foreach (var c in Rs(self).Value) it.CallProcFull(b, new object?[] { new RString(c.ToString()) }, null); return self; });
        Def(S, "lines", -1, (it, self, a, b) => new RArray(Regex.Split(Rs(self).Value, "(?<=\n)").Where(x => x.Length > 0).Select(x => (object?)new RString(x))));
        Def(S, "each_line", -1, (it, self, a, b) => { if (b == null) return it.MakeEnumerator(self, "each_line", a); foreach (var x in Regex.Split(Rs(self).Value, "(?<=\n)").Where(x => x.Length > 0)) it.CallProcFull(b, new object?[] { new RString(x) }, null); return self; });
        Def(S, "+", 1, (it, self, a, b) => a[0] is RString o ? new RString(Rs(self).Value + o.Value) : new RString(Rs(self).Value + it.RStr(a[0]).Value));
        Def(S, "*", 1, (it, self, a, b) => { var n = it.ToInt(a[0]); if (n < 0) throw it.ArgError("negative argument"); if (n * Rs(self).Length > RString.MaxChars) throw it.MakeError(it.NoMemoryErrorClass, "failed to allocate memory"); return new RString(new StringBuilder().Insert(0, Rs(self).Value, (int)n).ToString()); });
        Def(S, "%", 1, (it, self, a, b) => new RString(it.Format(Rs(self).Value, a[0] is RArray ar ? ar.L.ToArray() : new[] { a[0] }, 0)));
        Def(S, "<<", 1, (it, self, a, b) => { it.CheckFrozen(self); Rs(self).Append(a[0] is long l ? char.ConvertFromUtf32((int)l) : it.RStr(a[0]).Value); return self; });
        Def(S, "concat", -1, (it, self, a, b) => { it.CheckFrozen(self); foreach (var x in a) Rs(self).Append(it.RStr(x).Value); return self; });
        Def(S, "prepend", -1, (it, self, a, b) => { it.CheckFrozen(self); Rs(self).Value = string.Concat(a.Select(x => it.RStr(x).Value)) + Rs(self).Value; return self; });
        Def(S, "replace", 1, (it, self, a, b) => { it.CheckFrozen(self); Rs(self).Value = it.RStr(a[0]).Value; return self; });
        Def(S, "clear", 0, (it, self, a, b) => { it.CheckFrozen(self); Rs(self).Value = ""; return self; });
        Def(S, "==", 1, (it, self, a, b) => Bool(a[0] is RString o && o.Value == Rs(self).Value)); Alias(S, "===", "=="); Alias(S, "eql?", "==");
        Def(S, "equal?", 1, (it, self, a, b) => Bool(ReferenceEquals(self, a[0])));
        Def(S, "<=>", 1, (it, self, a, b) => a[0] is RString o ? (long)Math.Sign(string.CompareOrdinal(Rs(self).Value, o.Value)) : null);
        Def(S, "hash", 0, (it, self, a, b) => (long)Rs(self).Value.GetHashCode());
        Def(S, "=~", 1, (it, self, a, b) => { if (a[0] is RString) throw it.TypeError("wrong argument type String (expected Regexp)"); var m = it.DoMatch(it.ToRegex(a[0]), Rs(self).Value); return m == null ? null : (long)((MatchInfo)((RObject)m).Data!).M.Index; });
        Def(S, "match", -1, (it, self, a, b) => it.DoMatch(it.ToRegex(a[0], false), Rs(self).Value, a.Length > 1 ? (int)it.ToInt(a[1]) : 0));
        Def(S, "match?", -1, (it, self, a, b) => Bool(it.ToRegex(a[0], false).Rx.IsMatch(Rs(self).Value)));
        Def(S, "[]", -1, (it, self, a, b) => it.StrAref(Rs(self), a)); Alias(S, "slice", "[]");
        Def(S, "[]=", -1, (it, self, a, b) =>
        {
            it.CheckFrozen(self); var s = Rs(self); var v = s.Value; var val = it.RStr(a[^1]).Value;
            int st, ln;
            if (a.Length == 3) { st = NormIdx(it.ToInt(a[0]), v.Length); ln = (int)it.ToInt(a[1]); }
            else if (a[0] is long l) { st = NormIdx(l, v.Length); ln = 1; if (st < 0 || st >= v.Length) throw it.IndexError($"index {l} out of string"); }
            else if (a[0] is RRange r) { if (!it.RangeBounds(r, v.Length, out st, out ln)) throw it.MakeError(it.RangeErrorClass, $"{it.Inspect(r)} out of range"); }
            else if (a[0] is RString sub) { st = v.IndexOf(sub.Value, StringComparison.Ordinal); if (st < 0) throw it.IndexError("string not matched"); ln = sub.Value.Length; }
            else if (a[0] is RRegexp rx) { var m = rx.Rx.Match(v); if (!m.Success) throw it.IndexError("regexp not matched"); st = m.Index; ln = m.Length; }
            else throw it.TypeError("bad index");
            ln = Math.Min(ln, v.Length - st);
            s.Value = v.Substring(0, st) + val + v.Substring(st + ln); return a[^1];
        });
        Def(S, "slice!", -1, (it, self, a, b) => { it.CheckFrozen(self); var r = it.StrAref(Rs(self), a); if (r is RString rs) { var v = Rs(self).Value; int i; if (a[0] is long l && a.Length == 1) i = NormIdx(l, v.Length); else if (a[0] is RRange rg) { it.RangeBounds(rg, v.Length, out i, out _); } else if (a.Length == 2 && a[0] is long l2) i = NormIdx(l2, v.Length); else i = v.IndexOf(rs.Value, StringComparison.Ordinal); Rs(self).Value = v.Remove(i, rs.Value.Length); } return r; });
        Def(S, "insert", 2, (it, self, a, b) => { it.CheckFrozen(self); var v = Rs(self).Value; var i = (int)it.ToInt(a[0]); if (i < 0) i += v.Length + 1; Rs(self).Value = v.Insert(i, it.RStr(a[1]).Value); return self; });
        Def(S, "empty?", 0, (it, self, a, b) => Bool(Rs(self).Length == 0));
        Def(S, "upcase", -1, (it, self, a, b) => new RString(Rs(self).Value.ToUpperInvariant())); Def(S, "downcase", -1, (it, self, a, b) => new RString(Rs(self).Value.ToLowerInvariant()));
        Def(S, "capitalize", -1, (it, self, a, b) => new RString(Capitalize(Rs(self).Value))); Def(S, "swapcase", -1, (it, self, a, b) => new RString(SwapCase(Rs(self).Value)));
        Def(S, "upcase!", -1, (it, self, a, b) => it.Bang(Rs(self), Rs(self).Value.ToUpperInvariant())); Def(S, "downcase!", -1, (it, self, a, b) => it.Bang(Rs(self), Rs(self).Value.ToLowerInvariant()));
        Def(S, "capitalize!", -1, (it, self, a, b) => it.Bang(Rs(self), Capitalize(Rs(self).Value))); Def(S, "swapcase!", -1, (it, self, a, b) => it.Bang(Rs(self), SwapCase(Rs(self).Value)));
        const string Ws = " \t\n\v\f\r\0";
        Def(S, "strip", 0, (it, self, a, b) => new RString(Rs(self).Value.Trim(Ws.ToCharArray()))); Def(S, "lstrip", 0, (it, self, a, b) => new RString(Rs(self).Value.TrimStart(Ws.ToCharArray()))); Def(S, "rstrip", 0, (it, self, a, b) => new RString(Rs(self).Value.TrimEnd(Ws.ToCharArray())));
        Def(S, "strip!", 0, (it, self, a, b) => it.Bang(Rs(self), Rs(self).Value.Trim(Ws.ToCharArray()))); Def(S, "lstrip!", 0, (it, self, a, b) => it.Bang(Rs(self), Rs(self).Value.TrimStart(Ws.ToCharArray()))); Def(S, "rstrip!", 0, (it, self, a, b) => it.Bang(Rs(self), Rs(self).Value.TrimEnd(Ws.ToCharArray())));
        string Chomp(string v, object?[] a) { if (a.Length > 0 && a[0] is RString suf) return v.EndsWith(suf.Value, StringComparison.Ordinal) ? v.Substring(0, v.Length - suf.Value.Length) : v; if (v.EndsWith("\r\n")) return v.Substring(0, v.Length - 2); if (v.EndsWith("\n") || v.EndsWith("\r")) return v.Substring(0, v.Length - 1); return v; }
        Def(S, "chomp", -1, (it, self, a, b) => new RString(Chomp(Rs(self).Value, a))); Def(S, "chomp!", -1, (it, self, a, b) => it.Bang(Rs(self), Chomp(Rs(self).Value, a)));
        Def(S, "chop", 0, (it, self, a, b) => new RString(Rs(self).Length == 0 ? "" : Rs(self).Value.Substring(0, Rs(self).Length - 1))); Def(S, "chop!", 0, (it, self, a, b) => it.Bang(Rs(self), Rs(self).Length == 0 ? "" : Rs(self).Value.Substring(0, Rs(self).Length - 1)));
        Def(S, "chr", 0, (it, self, a, b) => new RString(Rs(self).Length == 0 ? "" : Rs(self).Value.Substring(0, 1)));
        Def(S, "start_with?", -1, (it, self, a, b) => Bool(a.Any(x => x is RRegexp rx ? rx.Rx.Match(Rs(self).Value) is { Success: true, Index: 0 } : Rs(self).Value.StartsWith(it.RStr(x).Value, StringComparison.Ordinal))));
        Def(S, "end_with?", -1, (it, self, a, b) => Bool(a.Any(x => Rs(self).Value.EndsWith(it.RStr(x).Value, StringComparison.Ordinal))));
        Def(S, "delete_prefix", 1, (it, self, a, b) => new RString(Rs(self).Value.StartsWith(it.RStr(a[0]).Value, StringComparison.Ordinal) ? Rs(self).Value.Substring(it.RStr(a[0]).Length) : Rs(self).Value));
        Def(S, "delete_suffix", 1, (it, self, a, b) => new RString(Rs(self).Value.EndsWith(it.RStr(a[0]).Value, StringComparison.Ordinal) ? Rs(self).Value.Substring(0, Rs(self).Length - it.RStr(a[0]).Length) : Rs(self).Value));
        Def(S, "include?", 1, (it, self, a, b) => Bool(Rs(self).Value.Contains(it.RStr(a[0]).Value, StringComparison.Ordinal)));
        Def(S, "index", -1, (it, self, a, b) =>
        {
            var v = Rs(self).Value; var st = a.Length > 1 ? NormIdx(it.ToInt(a[1]), v.Length) : 0; if (st < 0 || st > v.Length) return null;
            if (a[0] is RRegexp rx) { var m = it.DoMatch(rx, v, st); return m == null ? null : (long)((MatchInfo)((RObject)m).Data!).M.Index; }
            var i = v.IndexOf(it.RStr(a[0]).Value, st, StringComparison.Ordinal); return i < 0 ? null : (long)i;
        });
        Def(S, "rindex", -1, (it, self, a, b) =>
        {
            var v = Rs(self).Value; var st = a.Length > 1 ? NormIdx(it.ToInt(a[1]), v.Length) : v.Length; if (st < 0) return null;
            if (a[0] is RRegexp rx) { Match? last = null; foreach (Match m in rx.Rx.Matches(v)) if (m.Index <= st) last = m; return last == null ? null : (long)last.Index; }
            var sub = it.RStr(a[0]).Value; var i = v.LastIndexOf(sub, Math.Min(v.Length - 1, st + sub.Length - 1) < 0 ? 0 : Math.Min(v.Length - 1, st + sub.Length - 1), StringComparison.Ordinal); if (sub.Length == 0) i = st; return i < 0 ? null : (long)i;
        });
        Def(S, "sub", -1, (it, self, a, b) => new RString(it.SubImpl(Rs(self).Value, a, b, false)));
        Def(S, "gsub", -1, (it, self, a, b) => { if (a.Length == 1 && b == null) return it.MakeEnumerator(self, "gsub", a); return new RString(it.SubImpl(Rs(self).Value, a, b, true)); });
        Def(S, "sub!", -1, (it, self, a, b) => it.Bang(Rs(self), it.SubImpl(Rs(self).Value, a, b, false)));
        Def(S, "gsub!", -1, (it, self, a, b) => it.Bang(Rs(self), it.SubImpl(Rs(self).Value, a, b, true)));
        Def(S, "tr", 2, (it, self, a, b) => new RString(it.TrImpl(Rs(self).Value, it.RStr(a[0]).Value, it.RStr(a[1]).Value, false)));
        Def(S, "tr_s", 2, (it, self, a, b) => new RString(it.TrImpl(Rs(self).Value, it.RStr(a[0]).Value, it.RStr(a[1]).Value, true)));
        Def(S, "tr!", 2, (it, self, a, b) => it.Bang(Rs(self), it.TrImpl(Rs(self).Value, it.RStr(a[0]).Value, it.RStr(a[1]).Value, false)));
        Def(S, "delete", -1, (it, self, a, b) => new RString(new string(Rs(self).Value.Where(c => !InCharSet(c, a.Select(x => it.RStr(x).Value).ToArray())).ToArray())));
        Def(S, "delete!", -1, (it, self, a, b) => it.Bang(Rs(self), new string(Rs(self).Value.Where(c => !InCharSet(c, a.Select(x => it.RStr(x).Value).ToArray())).ToArray())));
        Def(S, "squeeze", -1, (it, self, a, b) => { var sb = new StringBuilder(); var specs = a.Select(x => it.RStr(x).Value).ToArray(); foreach (var c in Rs(self).Value) { if (sb.Length > 0 && sb[^1] == c && (specs.Length == 0 || InCharSet(c, specs))) continue; sb.Append(c); } return new RString(sb.ToString()); });
        Def(S, "count", -1, (it, self, a, b) => (long)Rs(self).Value.Count(c => InCharSet(c, a.Select(x => it.RStr(x).Value).ToArray())));
        Def(S, "split", -1, (it, self, a, b) => { var r = new RArray(it.SplitImpl(Rs(self).Value, a.Length > 0 ? a[0] : null, a.Length > 1 ? (int)it.ToInt(a[1]) : 0).Select(x => (object?)new RString(x))); if (b != null) { foreach (var x in r.L) it.CallProcFull(b, new[] { x }, null); return self; } return r; });
        Def(S, "to_i", -1, (it, self, a, b) =>
        {
            var v = Rs(self).Value.Trim(); var radix = a.Length > 0 ? (int)it.ToInt(a[0]) : 10; var neg = false; var i = 0;
            if (i < v.Length && (v[i] == '-' || v[i] == '+')) { neg = v[i] == '-'; i++; }
            if (radix == 16 && v.Length > i + 1 && v[i] == '0' && (v[i + 1] is 'x' or 'X')) i += 2; else if (radix == 2 && v.Length > i + 1 && v[i] == '0' && (v[i + 1] is 'b' or 'B')) i += 2;
            BigInteger acc = 0; var any = false;
            for (; i < v.Length; i++) { var ch = v[i]; if (ch == '_' && any) continue; var dv = char.IsDigit(ch) ? ch - '0' : char.IsLetter(ch) && ch < 128 ? char.ToLowerInvariant(ch) - 'a' + 10 : 99; if (dv >= radix) break; acc = acc * radix + dv; any = true; }
            return Normalize(neg ? -acc : acc);
        });
        Def(S, "to_f", 0, (it, self, a, b) => { var m = Regex.Match(Rs(self).Value.Trim().Replace("_", ""), @"^[-+]?(\d+(\.\d+)?([eE][-+]?\d+)?|\.\d+)"); return m.Success ? double.Parse(m.Value, CultureInfo.InvariantCulture) : 0.0; });
        Def(S, "to_r", 0, (it, self, a, b) => it.Send(self, "to_f")); Def(S, "to_c", 0, (it, self, a, b) => it.Send(self, "to_f"));
        Def(S, "hex", 0, (it, self, a, b) => it.Send(self, "to_i", 16L)); Def(S, "oct", 0, (it, self, a, b) => it.Send(self, "to_i", 8L));
        Def(S, "ord", 0, (it, self, a, b) => Rs(self).Length == 0 ? throw it.ArgError("empty string") : (long)char.ConvertToUtf32(Rs(self).Value, 0));
        Def(S, "sum", 0, (it, self, a, b) => (long)Rs(self).ToBytes().Sum(x => (int)x));
        Def(S, "reverse", 0, (it, self, a, b) => { var c = Rs(self).Value.ToCharArray(); Array.Reverse(c); return new RString(new string(c)); });
        Def(S, "reverse!", 0, (it, self, a, b) => { it.CheckFrozen(self); var c = Rs(self).Value.ToCharArray(); Array.Reverse(c); Rs(self).Value = new string(c); return self; });
        string Pad(string v, object?[] a, int mode) { var w0 = it0.ToInt(a[0]); if (w0 > RString.MaxChars) throw it0.MakeError(it0.NoMemoryErrorClass, "failed to allocate memory"); var w = (int)w0; var pad = a.Length > 1 ? ((RString)a[1]!).Value : " "; if (w <= v.Length || pad.Length == 0) return v; var total = w - v.Length; var left = mode == 0 ? 0 : mode == 1 ? total : total / 2; var right = total - left; string Rep(int n) { var sb = new StringBuilder(); while (sb.Length < n) sb.Append(pad); return sb.ToString(0, n); } return Rep(left) + v + Rep(right); }
        Def(S, "ljust", -1, (it, self, a, b) => new RString(Pad(Rs(self).Value, a, 0))); Def(S, "rjust", -1, (it, self, a, b) => new RString(Pad(Rs(self).Value, a, 1))); Def(S, "center", -1, (it, self, a, b) => new RString(Pad(Rs(self).Value, a, 2)));
        Def(S, "succ", 0, (it, self, a, b) => new RString(Succ(Rs(self).Value))); Alias(S, "next", "succ");
        Def(S, "upto", -1, (it, self, a, b) => { var cur = Rs(self).Value; var end = it.RStr(a[0]).Value; for (var n = 0; n < 100000; n++) { it.CallProcFull(b!, new object?[] { new RString(cur) }, null); if (cur == end || cur.Length > end.Length) break; cur = Succ(cur); } return self; });
        Def(S, "scan", 1, (it, self, a, b) =>
        {
            var rx = it.ToRegex(a[0]); var res = new List<object?>(); var v = Rs(self).Value;
            foreach (Match m in rx.Rx.Matches(v))
            {
                object? item = m.Groups.Count > 1 ? new RArray(m.Groups.Cast<Group>().Skip(1).Select(g => g.Success ? (object?)new RString(g.Value) : null)) : new RString(m.Value);
                if (b != null) { it.LastMatch = it.MakeMatch(m, v, rx); it.CallProcFull(b, new[] { item }, null); } else res.Add(item);
            }
            return b != null ? self : new RArray(res);
        });
        Def(S, "partition", 1, (it, self, a, b) => { var v = Rs(self).Value; if (a[0] is RRegexp rx) { var m = rx.Rx.Match(v); return m.Success ? new RArray(new object?[] { new RString(v.Substring(0, m.Index)), new RString(m.Value), new RString(v.Substring(m.Index + m.Length)) }) : new RArray(new object?[] { new RString(v), new RString(""), new RString("") }); } var sep = it.RStr(a[0]).Value; var i = v.IndexOf(sep, StringComparison.Ordinal); return i < 0 ? new RArray(new object?[] { new RString(v), new RString(""), new RString("") }) : new RArray(new object?[] { new RString(v.Substring(0, i)), new RString(sep), new RString(v.Substring(i + sep.Length)) }); });
        Def(S, "rpartition", 1, (it, self, a, b) => { var v = Rs(self).Value; var sep = it.RStr(a[0]).Value; var i = v.LastIndexOf(sep, StringComparison.Ordinal); return i < 0 ? new RArray(new object?[] { new RString(""), new RString(""), new RString(v) }) : new RArray(new object?[] { new RString(v.Substring(0, i)), new RString(sep), new RString(v.Substring(i + sep.Length)) }); });
        Def(S, "casecmp", 1, (it, self, a, b) => a[0] is RString o ? (long)Math.Sign(string.Compare(Rs(self).Value, o.Value, StringComparison.OrdinalIgnoreCase)) : null);
        Def(S, "casecmp?", 1, (it, self, a, b) => a[0] is RString o ? Bool(string.Equals(Rs(self).Value, o.Value, StringComparison.OrdinalIgnoreCase)) : null);
        Def(S, "freeze", 0, (it, self, a, b) => { Rs(self).Frozen = true; return self; });
        Def(S, "frozen?", 0, (it, self, a, b) => Bool(Rs(self).Frozen));
        Def(S, "dup", 0, (it, self, a, b) => new RString(Rs(self).Value) { Binary = Rs(self).Binary });
        Def(S, "+@", 0, (it, self, a, b) => Rs(self).Frozen ? new RString(Rs(self).Value) : self);
        Def(S, "-@", 0, (it, self, a, b) => { Rs(self).Frozen = true; return self; });
        Def(S, "encoding", 0, (it, self, a, b) => new RString(Rs(self).Binary ? "ASCII-8BIT" : "UTF-8")); Def(S, "force_encoding", 1, (it, self, a, b) => { var n = it.ToStr(a[0]); var s = Rs(self); if (n.Contains("BINARY", StringComparison.OrdinalIgnoreCase) || n.Contains("ASCII-8BIT", StringComparison.OrdinalIgnoreCase)) { if (!s.Binary) { s.Value = string.Concat(Encoding.UTF8.GetBytes(s.Value).Select(x => (char)x)); s.Binary = true; } } else if (s.Binary) { s.Value = Encoding.UTF8.GetString(s.ToBytes()); s.Binary = false; } return self; });
        Def(S, "encode", -1, (it, self, a, b) => new RString(Rs(self).Value)); Def(S, "unicode_normalize", -1, (it, self, a, b) => new RString(Rs(self).Value.Normalize()));
        Def(S, "valid_encoding?", 0, (it, self, a, b) => True); Def(S, "ascii_only?", 0, (it, self, a, b) => Bool(Rs(self).Value.All(c => c < 128)));
        Def(S, "b", 0, (it, self, a, b) => new RString(string.Concat(Rs(self).ToBytes().Select(x => (char)x))) { Binary = true });
        Def(S, "unpack", 1, (it, self, a, b) => it.Unpack(Rs(self), it.RStr(a[0]).Value));
        Def(S, "unpack1", 1, (it, self, a, b) => ((RArray)it.Unpack(Rs(self), it.RStr(a[0]).Value)).L.FirstOrDefault());
        Def(S, "crypt", 1, (it, self, a, b) => self);
        Def(S, "between?", 2, (it, self, a, b) => Bool(string.CompareOrdinal(Rs(self).Value, it.RStr(a[0]).Value) >= 0 && string.CompareOrdinal(Rs(self).Value, it.RStr(a[1]).Value) <= 0));
        Def(S, "each_with_index", 0, (it, self, a, b) => throw it.MakeError(it.NoMethodErrorClass, "undefined method `each_with_index' for an instance of String"));
        Def(S, "format", -1, (it, self, a, b) => new RString(it.Format(Rs(self).Value, a, 0)));

        // Symbol
        var Y = SymbolClass;
        Def(Y, "to_s", 0, (it, self, a, b) => new RString(((RSymbol)self!).Name)); Alias(Y, "id2name", "to_s"); Alias(Y, "name", "to_s");
        Def(Y, "to_sym", 0, (it, self, a, b) => self);
        Def(Y, "to_proc", 0, (it, self, a, b) => it.ToProc(self));
        Def(Y, "inspect", 0, (it, self, a, b) => new RString(InspectSymbol(((RSymbol)self!).Name)));
        Def(Y, "==", 1, (it, self, a, b) => Bool(ReferenceEquals(self, a[0]))); Alias(Y, "===", "==");
        Def(Y, "<=>", 1, (it, self, a, b) => a[0] is RSymbol o ? (long)Math.Sign(string.CompareOrdinal(((RSymbol)self!).Name, o.Name)) : null);
        Def(Y, "length", 0, (it, self, a, b) => (long)((RSymbol)self!).Name.Length); Alias(Y, "size", "length");
        Def(Y, "upcase", 0, (it, self, a, b) => RSymbol.Get(((RSymbol)self!).Name.ToUpperInvariant())); Def(Y, "downcase", 0, (it, self, a, b) => RSymbol.Get(((RSymbol)self!).Name.ToLowerInvariant()));
        Def(Y, "capitalize", 0, (it, self, a, b) => RSymbol.Get(Capitalize(((RSymbol)self!).Name))); Def(Y, "succ", 0, (it, self, a, b) => RSymbol.Get(Succ(((RSymbol)self!).Name)));
        Def(Y, "[]", -1, (it, self, a, b) => it.StrAref(new RString(((RSymbol)self!).Name), a));
        Def(Y, "empty?", 0, (it, self, a, b) => Bool(((RSymbol)self!).Name.Length == 0));
        Def(Y, "start_with?", -1, (it, self, a, b) => Bool(a.Any(x => ((RSymbol)self!).Name.StartsWith(it.RStr(x).Value, StringComparison.Ordinal))));
        Def(Y, "end_with?", -1, (it, self, a, b) => Bool(a.Any(x => ((RSymbol)self!).Name.EndsWith(it.RStr(x).Value, StringComparison.Ordinal))));
        Def(Y, "hash", 0, (it, self, a, b) => (long)it.KeyHash(self));
        Def(Y, "=~", 1, (it, self, a, b) => it.Send(new RString(((RSymbol)self!).Name), "=~", a));
        Def(Y, "match", -1, (it, self, a, b) => it.Send(new RString(((RSymbol)self!).Name), "match", a));
        DefS(Y, "all_symbols", 0, (it, self, a, b) => new RArray());
    }

    private static Interp it0 => Current;

    private object? Unpack(RString s, string fmt)
    {
        var bytes = s.ToBytes(); var l = new List<object?>(); var pos = 0;
        for (var i = 0; i < fmt.Length; i++)
        {
            var c = fmt[i]; if (char.IsWhiteSpace(c)) continue;
            var count = 1; var star = false;
            if (i + 1 < fmt.Length && fmt[i + 1] == '*') { star = true; i++; } else { var st = i + 1; var j = st; while (j < fmt.Length && char.IsDigit(fmt[j])) j++; if (j > st) { count = int.Parse(fmt.AsSpan(st, j - st)); i = j - 1; } }
            switch (c)
            {
                case 'C': case 'c': { var n = star ? bytes.Length - pos : count; for (var k = 0; k < n && pos < bytes.Length; k++) l.Add(c == 'C' ? (long)bytes[pos++] : (long)(sbyte)bytes[pos++]); break; }
                case 'a': case 'A': { var n = star ? bytes.Length - pos : Math.Min(count, bytes.Length - pos); var t = Encoding.Latin1.GetString(bytes, pos, n); pos += n; l.Add(new RString(c == 'A' ? t.TrimEnd(' ', '\0') : t)); break; }
                case 'V': case 'v': case 'N': case 'n': case 'L': case 'l': case 'S': case 's':
                {
                    var size = c is 'V' or 'N' or 'L' or 'l' ? 4 : 2; var be = c is 'N' or 'n';
                    var n = star ? (bytes.Length - pos) / size : count;
                    for (var k = 0; k < n && pos + size <= bytes.Length; k++)
                    {
                        long v = 0; for (var q = 0; q < size; q++) { var by = bytes[pos + (be ? q : size - 1 - q)]; v = (v << 8) | by; }
                        if (c == 'l') v = (int)v; if (c == 's') v = (short)v; l.Add(v); pos += size;
                    }
                    break;
                }
                case 'U': { var str = Encoding.UTF8.GetString(bytes, pos, bytes.Length - pos); foreach (var rune in str.EnumerateRunes()) l.Add((long)rune.Value); pos = bytes.Length; break; }
                case 'm': { var t = Encoding.Latin1.GetString(bytes, pos, bytes.Length - pos); l.Add(RString.FromBytes(Convert.FromBase64String(t.Replace("\n", "")), true)); pos = bytes.Length; break; }
                case 'B': case 'b': { var sb = new StringBuilder(); foreach (var by in bytes.Skip(pos)) { var bits = Convert.ToString(by, 2).PadLeft(8, '0'); sb.Append(c == 'B' ? bits : new string(bits.Reverse().ToArray())); } l.Add(new RString(sb.ToString())); pos = bytes.Length; break; }
                default: throw ArgError($"unsupported unpack directive '{c}'");
            }
        }
        return new RArray(l);
    }
}
