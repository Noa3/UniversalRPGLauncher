using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace UniversalRPG.RubyVm;

public enum T { Int, Float, Str, Sym, DSym, Regex, Ident, Const, IVar, GVar, CVar, Kw, Op, Nl, Eof, Words, Symbols, Label, XStr }

/// <summary>Code inside <c>#{...}</c>, parsed later in the enclosing scope.</summary>
public sealed class InterpCode { public string Code = ""; public int Line; }

public sealed class Tok
{
    public T K;
    public string S = "";
    public object? V;
    public bool SpB, SpA;
    public int Line;
    public List<object>? Parts;      // string | InterpCode
    public List<List<object>>? WordParts;
    public string Flags = "";
    public bool Heredoc;
    public override string ToString() => K + ":" + S;
}

public sealed class SyntaxError : Exception
{
    public readonly int Line;
    public SyntaxError(string m, int line) : base($"syntax error, line {line}: {m}") { Line = line; }
}

public sealed class Lexer
{
    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "alias","and","begin","break","case","class","def","defined?","do","else","elsif","end","ensure","false","for","if","in",
        "module","next","nil","not","or","redo","rescue","retry","return","self","super","then","true","undef","unless","until",
        "when","while","yield","__FILE__","__LINE__","BEGIN","END",
    };

    private readonly string _src;
    private int _p;
    private int _line = 1;
    private readonly List<Tok> _toks = new();
    private readonly List<(Tok Tok, string Id, bool Squiggly, bool Dash, bool Raw)> _pending = new();
    private int _parenDepth;

    public Lexer(string src, int startLine = 1) { _src = src.Replace("\r\n", "\n").Replace('\r', '\n'); _line = startLine; }

    public List<Tok> Tokenize()
    {
        while (true)
        {
            SkipSpace(out var sp);
            if (_p >= _src.Length) break;
            var c = _src[_p];
            if (c == '\n')
            {
                _p++; _line++;
                ReadHeredocBodies();
                if (!NextLineContinuesWithDot()) AddNl();
                continue;
            }
            if (c == '#') { while (_p < _src.Length && _src[_p] != '\n') _p++; continue; }
            if (c == '\\' && Peek(1) == '\n') { _p += 2; _line++; continue; }
            if (c == '=' && AtLineStart() && string.CompareOrdinal(_src, _p, "=begin", 0, 6) == 0)
            {
                while (_p < _src.Length)
                {
                    var eol = _src.IndexOf('\n', _p); if (eol < 0) eol = _src.Length;
                    var lineText = _src.Substring(_p, eol - _p);
                    _p = Math.Min(eol + 1, _src.Length); _line++;
                    if (lineText.StartsWith("=end")) break;
                }
                continue;
            }
            if (c == '_' && AtLineStart() && string.CompareOrdinal(_src, _p, "__END__", 0, 7) == 0 && (_p + 7 >= _src.Length || _src[_p + 7] == '\n')) break;
            var t = Next(sp);
            if (t == null) continue;
            t.SpB = sp;
            t.SpA = _p >= _src.Length || char.IsWhiteSpace(_src[_p]);
            _toks.Add(t);
        }
        AddNl();
        _toks.Add(new Tok { K = T.Eof, Line = _line });
        return _toks;
    }

    private bool AtLineStart() => _p == 0 || _src[_p - 1] == '\n';
    private char Peek(int n = 0) => _p + n < _src.Length ? _src[_p + n] : '\0';

    private void AddNl()
    {
        if (_toks.Count == 0 || _toks[^1].K == T.Nl) return;
        _toks.Add(new Tok { K = T.Nl, S = "\n", Line = _line });
    }

    private void SkipSpace(out bool sp)
    {
        sp = false;
        while (_p < _src.Length && (_src[_p] == ' ' || _src[_p] == '\t' || _src[_p] == '\f' || _src[_p] == '\v')) { _p++; sp = true; }
        if (_p == 0) sp = true;
    }

    private bool NextLineContinuesWithDot()
    {
        var q = _p;
        var linesSkipped = 0;
        while (q < _src.Length)
        {
            while (q < _src.Length && (_src[q] == ' ' || _src[q] == '\t')) q++;
            if (q < _src.Length && _src[q] == '#') { while (q < _src.Length && _src[q] != '\n') q++; }
            if (q < _src.Length && _src[q] == '\n') { q++; linesSkipped++; continue; }
            break;
        }
        if (q < _src.Length && _src[q] == '.' && q + 1 < _src.Length && _src[q + 1] != '.') { _line += linesSkipped; _p = q; return true; }
        if (q + 1 < _src.Length && _src[q] == '&' && _src[q + 1] == '.') { _line += linesSkipped; _p = q; return true; }
        return false;
    }

    private bool PrevValueEnd()
    {
        if (_toks.Count == 0) return false;
        var t = _toks[^1];
        switch (t.K)
        {
            case T.Int: case T.Float: case T.Str: case T.Sym: case T.DSym: case T.Regex: case T.Ident: case T.Const:
            case T.IVar: case T.GVar: case T.CVar: case T.Words: case T.Symbols: case T.XStr: return true;
            case T.Kw: return t.S is "end" or "self" or "nil" or "true" or "false" or "__FILE__" or "__LINE__";
            case T.Op: return t.S is ")" or "]" or "}";
            default: return false;
        }
    }

    private bool PrevIsIdentLike() => _toks.Count > 0 && _toks[^1].K == T.Ident;
    private bool PrevIsDot() => _toks.Count > 0 && _toks[^1].K == T.Op && (_toks[^1].S is "." or "&." );
    private bool PrevIsDef() => _toks.Count > 0 && _toks[^1].K == T.Kw && _toks[^1].S == "def";

    private static bool IsIdStart(char c) => char.IsLetter(c) || c == '_' || c > 127;
    private static bool IsIdChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c > 127;

    private Tok? Next(bool sp)
    {
        var c = _src[_p];
        var line = _line;
        if (char.IsDigit(c)) return Number();
        if (IsIdStart(c)) return Identifier();
        switch (c)
        {
            case '"': { _p++; var parts = ReadDq('"', '\0', true, false); return Mk(T.Str, parts, line); }
            case '\'': { _p++; var s = ReadSq('\'', '\0'); return Mk(T.Str, new List<object> { s }, line); }
            case '`': { _p++; var parts = ReadDq('`', '\0', true, false); return Mk(T.XStr, parts, line); }
            case '@':
            {
                var st = _p; _p++;
                var cv = false;
                if (Peek() == '@') { _p++; cv = true; }
                while (_p < _src.Length && IsIdChar(_src[_p])) _p++;
                return new Tok { K = cv ? T.CVar : T.IVar, S = _src.Substring(st, _p - st), Line = line };
            }
            case '$':
            {
                var st = _p; _p++;
                if (_p < _src.Length && (IsIdStart(_src[_p]))) { while (_p < _src.Length && IsIdChar(_src[_p])) _p++; }
                else if (_p < _src.Length && char.IsDigit(_src[_p])) { while (_p < _src.Length && char.IsDigit(_src[_p])) _p++; }
                else if (_p < _src.Length) { _p++; }
                return new Tok { K = T.GVar, S = _src.Substring(st, _p - st), Line = line };
            }
            case ':':
                return Colon(sp, line);
            case '/':
            {
                if (RegexAllowed(sp)) { _p++; var parts = ReadRegexBody('/', '\0'); var flags = ReadRegexFlags(); return new Tok { K = T.Regex, Parts = parts, Flags = flags, Line = line }; }
                break;
            }
            case '%':
            {
                var t = PercentLiteral(sp, line); if (t != null) return t;
                break;
            }
            case '?':
            {
                // character literal
                if (!PrevValueEnd() || (PrevIsIdentLike() && sp))
                {
                    var n = Peek(1);
                    if (n != '\0' && !char.IsWhiteSpace(n) && (Peek(2) == '\0' || !IsIdChar(Peek(2)) || !IsIdChar(n)))
                    {
                        if (n == '\\') { _p += 2; var s = ReadEscape(); return Mk(T.Str, new List<object> { s }, line); }
                        _p += 2; return Mk(T.Str, new List<object> { n.ToString() }, line);
                    }
                }
                break;
            }
            case '<':
            {
                if (Peek(1) == '<' && (Peek(2) is '~' or '-' or '"' or '\'' or '`' || char.IsUpper(Peek(2)) || Peek(2) == '_')
                    && (!PrevValueEnd() || (PrevIsIdentLike() && sp && !char.IsWhiteSpace(Peek(2)))))
                {
                    var t = HeredocStart(line); if (t != null) return t;
                }
                break;
            }
        }
        return Operator(line);
    }

    private Tok Mk(T k, List<object> parts, int line) => new Tok { K = k, Parts = parts, Line = line, S = parts.Count == 1 && parts[0] is string s ? s : "" };

    private bool RegexAllowed(bool sp)
    {
        if (!PrevValueEnd()) return true;
        if (PrevIsIdentLike() && sp && _p + 1 < _src.Length && !char.IsWhiteSpace(_src[_p + 1]) && _src[_p + 1] != '=') return true;
        return false;
    }

    private Tok Number()
    {
        var line = _line; var st = _p;
        if (_src[_p] == '0' && _p + 1 < _src.Length && (_src[_p + 1] is 'x' or 'X' or 'b' or 'B' or 'o' or 'O' or 'd' or 'D'))
        {
            var radix = char.ToLowerInvariant(_src[_p + 1]) switch { 'x' => 16, 'b' => 2, 'o' => 8, _ => 10 };
            _p += 2; var ds = _p;
            while (_p < _src.Length && (Uri.IsHexDigit(_src[_p]) || _src[_p] == '_')) _p++;
            var txt = _src.Substring(ds, _p - ds).Replace("_", "");
            return IntTok(Parse(txt, radix), line);
        }
        while (_p < _src.Length && (char.IsDigit(_src[_p]) || (_src[_p] == '_' && _p + 1 < _src.Length && char.IsDigit(_src[_p + 1])))) _p++;
        var isFloat = false;
        if (Peek() == '.' && char.IsDigit(Peek(1))) { isFloat = true; _p++; while (_p < _src.Length && (char.IsDigit(_src[_p]) || (_src[_p] == '_' && char.IsDigit(Peek(1))))) _p++; }
        if ((Peek() == 'e' || Peek() == 'E') && (char.IsDigit(Peek(1)) || ((Peek(1) == '-' || Peek(1) == '+') && char.IsDigit(Peek(2)))))
        {
            isFloat = true; _p += 2; while (_p < _src.Length && char.IsDigit(_src[_p])) _p++;
        }
        var text = _src.Substring(st, _p - st).Replace("_", "");
        if (isFloat) return new Tok { K = T.Float, V = double.Parse(text, CultureInfo.InvariantCulture), S = text, Line = line };
        if (text.Length > 1 && text[0] == '0' && text.All8()) return IntTok(Parse(text.Substring(1), 8), line);
        return IntTok(Parse(text, 10), line);
    }

    private static BigInteger Parse(string digits, int radix)
    {
        BigInteger v = BigInteger.Zero;
        foreach (var ch in digits) v = v * radix + Convert.ToInt32(ch.ToString(), 16);
        return v;
    }

    private static Tok IntTok(BigInteger v, int line) =>
        new Tok { K = T.Int, V = v >= long.MinValue && v <= long.MaxValue ? (object)(long)v : v, S = v.ToString(), Line = line };

    private Tok Identifier()
    {
        var line = _line; var st = _p;
        while (_p < _src.Length && IsIdChar(_src[_p])) _p++;
        if (_p < _src.Length && (_src[_p] == '?' || _src[_p] == '!'))
        {
            var n = Peek(1);
            if (n != '=' || Peek(2) == '=' || Peek(2) == '~' || Peek(2) == '>')
            {
                // `a ?b : c` is rare; treat `foo?` as a name unless followed by ':' directly after a digit literal context
                _p++;
            }
        }
        var text = _src.Substring(st, _p - st);
        var afterDot = PrevIsDot() || (_toks.Count > 0 && _toks[^1].K == T.Op && _toks[^1].S == "::" && !char.IsUpper(text[0]));
        // label  `name:`  (but not `name::`)
        if (_p < _src.Length && _src[_p] == ':' && Peek(1) != ':' && !afterDot)
        {
            var prevQ = _toks.Count > 0 && _toks[^1].K == T.Op && _toks[^1].S == "?";
            if (!prevQ || Peek(1) == ' ' )
            {
                // `a ? b : c` has a space before ':', so a label only when ':' is attached
                _p++;
                return new Tok { K = T.Label, S = text, Line = line };
            }
        }
        if (text == "defined" && Peek() == '?') { _p++; text = "defined?"; }
        if (!afterDot && !PrevIsDef() && Keywords.Contains(text)) return new Tok { K = T.Kw, S = text, Line = line };
        if (PrevIsDef() && Keywords.Contains(text) && !(text is "self")) return new Tok { K = T.Ident, S = text, Line = line };
        if (PrevIsDef() && text == "self") return new Tok { K = T.Kw, S = text, Line = line };
        return new Tok { K = char.IsUpper(text[0]) ? T.Const : T.Ident, S = text, Line = line };
    }

    private Tok Colon(bool sp, int line)
    {
        if (Peek(1) == ':')
        {
            _p += 2;
            return new Tok { K = T.Op, S = "::", Line = line };
        }
        var n = Peek(1);
        if (n == '"') { _p += 2; var parts = ReadDq('"', '\0', true, false); return new Tok { K = T.DSym, Parts = parts, Line = line }; }
        if (n == '\'') { _p += 2; var s = ReadSq('\'', '\0'); return new Tok { K = T.Sym, S = s, Line = line }; }
        if (IsIdStart(n))
        {
            _p++; var st = _p;
            while (_p < _src.Length && IsIdChar(_src[_p])) _p++;
            if (_p < _src.Length && (_src[_p] == '?' || _src[_p] == '!' || _src[_p] == '=') )
            {
                var m = Peek(1);
                if (_src[_p] == '=' ? (m != '=' && m != '~' && m != '>') : true) _p++;
            }
            return new Tok { K = T.Sym, S = _src.Substring(st, _p - st), Line = line };
        }
        if (n == '@' || n == '$')
        {
            _p++; var st = _p; _p++; if (Peek() == '@') _p++;
            while (_p < _src.Length && IsIdChar(_src[_p])) _p++;
            return new Tok { K = T.Sym, S = _src.Substring(st, _p - st), Line = line };
        }
        // operator symbols
        foreach (var op in new[] { "[]=", "[]", "<=>", "===", "==", "=~", "!=", "!~", "**", "+@", "-@", "<<", ">>", "<=", ">=", "<", ">", "+", "-", "*", "/", "%", "&", "|", "^", "~", "!" })
        {
            if (string.CompareOrdinal(_src, _p + 1, op, 0, op.Length) == 0)
            {
                _p += 1 + op.Length;
                return new Tok { K = T.Sym, S = op, Line = line };
            }
        }
        _p++;
        return new Tok { K = T.Op, S = ":", Line = line };
    }

    private static readonly string[] Ops =
    {
        "**=","<=>","===","...","<<=",">>=","&&=","||=","&.","**","==","!=",">=","<=","&&","||","<<",">>","+=","-=","*=","/=","%=","|=","&=","^=",
        "=~","!~","..","::","->","=>",
    };

    private Tok Operator(int line)
    {
        foreach (var op in Ops)
        {
            if (string.CompareOrdinal(_src, _p, op, 0, op.Length) == 0)
            {
                _p += op.Length;
                return new Tok { K = T.Op, S = op, Line = line };
            }
        }
        var c = _src[_p++];
        if (c == ';') { return new Tok { K = T.Nl, S = ";", Line = line }; }
        return new Tok { K = T.Op, S = c.ToString(), Line = line };
    }

    // ---- strings

    private string ReadSq(char close, char open)
    {
        var sb = new StringBuilder();
        var depth = 0;
        while (_p < _src.Length)
        {
            var c = _src[_p++];
            if (c == '\n') _line++;
            if (c == '\\' && _p < _src.Length)
            {
                var n = _src[_p];
                if (n == close || n == '\\' || (open != '\0' && n == open)) { sb.Append(n); _p++; continue; }
                sb.Append('\\'); continue;
            }
            if (open != '\0' && c == open) { depth++; sb.Append(c); continue; }
            if (c == close) { if (depth == 0) return sb.ToString(); depth--; sb.Append(c); continue; }
            sb.Append(c);
        }
        throw new SyntaxError("unterminated string", _line);
    }

    private List<object> ReadDq(char close, char open, bool interpolate, bool regex)
    {
        var parts = new List<object>();
        var sb = new StringBuilder();
        var depth = 0;
        while (true)
        {
            if (_p >= _src.Length) throw new SyntaxError("unterminated string meets end of file", _line);
            var c = _src[_p++];
            if (c == '\n') _line++;
            if (c == '\\')
            {
                if (regex)
                {
                    var n = _p < _src.Length ? _src[_p] : '\0';
                    if (n == close && close == '/') { sb.Append('/'); _p++; }
                    else { sb.Append('\\'); if (_p < _src.Length) { sb.Append(_src[_p]); if (_src[_p] == '\n') _line++; _p++; } }
                    continue;
                }
                sb.Append(ReadEscape());
                continue;
            }
            if (open != '\0' && c == open) { depth++; sb.Append(c); continue; }
            if (c == close)
            {
                if (depth == 0) break;
                depth--; sb.Append(c); continue;
            }
            if (interpolate && c == '#' && _p < _src.Length)
            {
                if (_src[_p] == '{')
                {
                    if (sb.Length > 0) { parts.Add(sb.ToString()); sb.Clear(); }
                    _p++;
                    var startLine = _line;
                    var code = ReadBalancedBraces();
                    parts.Add(new InterpCode { Code = code, Line = startLine });
                    continue;
                }
                if (_src[_p] == '@' || _src[_p] == '$')
                {
                    var st = _p; var q = _p + 1;
                    if (q < _src.Length && _src[q] == '@') q++;
                    if (q < _src.Length && IsIdStart(_src[q]))
                    {
                        while (q < _src.Length && IsIdChar(_src[q])) q++;
                        if (sb.Length > 0) { parts.Add(sb.ToString()); sb.Clear(); }
                        parts.Add(new InterpCode { Code = _src.Substring(st, q - st), Line = _line });
                        _p = q; continue;
                    }
                }
            }
            sb.Append(c);
        }
        if (sb.Length > 0 || parts.Count == 0) parts.Add(sb.ToString());
        return parts;
    }

    private string ReadBalancedBraces()
    {
        var st = _p; var depth = 1;
        while (_p < _src.Length)
        {
            var c = _src[_p];
            if (c == '\n') _line++;
            if (c == '"' || c == '\'' || c == '`')
            {
                // skip nested string literal
                var q = c; _p++;
                while (_p < _src.Length && _src[_p] != q)
                {
                    if (_src[_p] == '\\') _p++;
                    else if (q == '"' && _src[_p] == '#' && _p + 1 < _src.Length && _src[_p + 1] == '{') { _p += 2; ReadBalancedBraces(); continue; }
                    if (_p < _src.Length && _src[_p] == '\n') _line++;
                    _p++;
                }
                _p++; continue;
            }
            if (c == '{') depth++;
            else if (c == '}') { depth--; if (depth == 0) { var code = _src.Substring(st, _p - st); _p++; return code; } }
            _p++;
        }
        throw new SyntaxError("unterminated interpolation", _line);
    }

    private string ReadEscape()
    {
        if (_p >= _src.Length) return "\\";
        var c = _src[_p++];
        switch (c)
        {
            case 'n': return "\n";
            case 't': return "\t";
            case 'r': return "\r";
            case 'e': return "\u001b";
            case 's': return " ";
            case 'a': return "\a";
            case 'b': return "\b";
            case 'f': return "\f";
            case 'v': return "\v";
            case '\n': _line++; return "";
            case 'x':
            {
                var st = _p; while (_p < _src.Length && _p - st < 2 && Uri.IsHexDigit(_src[_p])) _p++;
                return ((char)Convert.ToInt32(_src.Substring(st, _p - st), 16)).ToString();
            }
            case 'u':
            {
                if (Peek() == '{')
                {
                    _p++; var sb = new StringBuilder();
                    while (_p < _src.Length && _src[_p] != '}')
                    {
                        while (_src[_p] == ' ') _p++;
                        var st = _p; while (_p < _src.Length && Uri.IsHexDigit(_src[_p])) _p++;
                        if (_p > st) sb.Append(char.ConvertFromUtf32(Convert.ToInt32(_src.Substring(st, _p - st), 16)));
                        while (_p < _src.Length && _src[_p] == ' ') _p++;
                    }
                    _p++; return sb.ToString();
                }
                var s2 = _p; while (_p < _src.Length && _p - s2 < 4 && Uri.IsHexDigit(_src[_p])) _p++;
                return char.ConvertFromUtf32(Convert.ToInt32(_src.Substring(s2, _p - s2), 16));
            }
            default:
                if (c >= '0' && c <= '7')
                {
                    var st = _p - 1; while (_p < _src.Length && _p - st < 3 && _src[_p] >= '0' && _src[_p] <= '7') _p++;
                    return ((char)Convert.ToInt32(_src.Substring(st, _p - st), 8)).ToString();
                }
                return c.ToString();
        }
    }

    private List<object> ReadRegexBody(char close, char open) => ReadDq(close, open, true, true);

    private string ReadRegexFlags()
    {
        var st = _p;
        while (_p < _src.Length && "imxounse".IndexOf(_src[_p]) >= 0) _p++;
        return _src.Substring(st, _p - st);
    }

    private static char Closer(char o) => o switch { '(' => ')', '[' => ']', '{' => '}', '<' => '>', _ => o };

    private Tok? PercentLiteral(bool sp, int line)
    {
        if (PrevValueEnd() && !(PrevIsIdentLike() && sp && _p + 1 < _src.Length && !char.IsWhiteSpace(_src[_p + 1]) && _src[_p + 1] != '=')) return null;
        var n = Peek(1);
        char kind; int skip;
        if (n is 'w' or 'W' or 'i' or 'I' or 'q' or 'Q' or 'r' or 's' or 'x') { kind = n; skip = 2; }
        else if (n is '(' or '[' or '{' or '<' or '|' or '!' or '/') { kind = 'Q'; skip = 1; }
        else return null;
        var open = Peek(skip);
        if (open == '\0' || char.IsLetterOrDigit(open) || char.IsWhiteSpace(open)) return null;
        _p += skip + 1;
        var close = Closer(open); var nest = close != open ? open : '\0';
        switch (kind)
        {
            case 'q': { var s = ReadSq(close, nest); return Mk(T.Str, new List<object> { s }, line); }
            case 'Q': { var parts = ReadDq(close, nest, true, false); return Mk(T.Str, parts, line); }
            case 'x': { var parts = ReadDq(close, nest, true, false); return Mk(T.XStr, parts, line); }
            case 's': { var s = ReadSq(close, nest); return new Tok { K = T.Sym, S = s, Line = line }; }
            case 'r': { var parts = ReadRegexBody(close, nest); var flags = ReadRegexFlags(); return new Tok { K = T.Regex, Parts = parts, Flags = flags, Line = line }; }
            default:
            {
                var raw = ReadSq(close, nest);
                var words = new List<List<object>>();
                var interp = kind is 'W' or 'I';
                foreach (var w in raw.Split(new[] { ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                    words.Add(new List<object> { w });
                return new Tok { K = kind is 'w' or 'W' ? T.Words : T.Symbols, WordParts = words, Line = line };
            }
        }
    }

    // ---- heredocs

    private Tok? HeredocStart(int line)
    {
        var q = _p + 2;
        var squiggly = false; var dash = false;
        if (q < _src.Length && _src[q] == '~') { squiggly = true; q++; }
        else if (q < _src.Length && _src[q] == '-') { dash = true; q++; }
        var raw = false; string id;
        if (q < _src.Length && (_src[q] == '"' || _src[q] == '\'' || _src[q] == '`'))
        {
            var qc = _src[q]; raw = qc == '\'';
            var end = _src.IndexOf(qc, q + 1);
            if (end < 0) return null;
            id = _src.Substring(q + 1, end - q - 1); q = end + 1;
        }
        else
        {
            var st = q; while (q < _src.Length && IsIdChar(_src[q])) q++;
            if (q == st) return null;
            id = _src.Substring(st, q - st);
            if (!char.IsUpper(id[0]) && id[0] != '_') return null;
        }
        _p = q;
        var tok = new Tok { K = T.Str, Line = line, Heredoc = true, Parts = new List<object> { "" } };
        _pending.Add((tok, id, squiggly, dash, raw));
        return tok;
    }

    private void ReadHeredocBodies()
    {
        foreach (var (tok, id, squiggly, dash, raw) in _pending)
        {
            var lines = new List<string>();
            while (_p < _src.Length)
            {
                var eol = _src.IndexOf('\n', _p); if (eol < 0) eol = _src.Length;
                var text = _src.Substring(_p, eol - _p);
                _p = Math.Min(eol + 1, _src.Length); _line++;
                var cmp = (squiggly || dash) ? text.Trim() : text;
                if (cmp == id) break;
                lines.Add(text);
            }
            if (squiggly)
            {
                var min = int.MaxValue;
                foreach (var l in lines)
                {
                    if (l.Trim().Length == 0) continue;
                    var ind = 0; while (ind < l.Length && (l[ind] == ' ' || l[ind] == '\t')) ind++;
                    min = Math.Min(min, ind);
                }
                if (min == int.MaxValue) min = 0;
                for (var i = 0; i < lines.Count; i++) lines[i] = lines[i].Length >= min ? lines[i].Substring(min) : lines[i].TrimStart();
            }
            var body = lines.Count == 0 ? "" : string.Join("\n", lines) + "\n";
            if (raw) { tok.Parts = new List<object> { body }; }
            else
            {
                var sub = new Lexer(body + "\u0001", tok.Line + 1);
                tok.Parts = sub.ReadDqPublic();
            }
        }
        _pending.Clear();
    }

    private List<object> ReadDqPublic() => ReadDq('\u0001', '\0', true, false);
}

internal static class LexExt
{
    public static bool All8(this string s) { foreach (var c in s) if (c < '0' || c > '7') return false; return true; }
}
