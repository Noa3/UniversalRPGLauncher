using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace UniversalRPG.RubyVm;

public sealed class Scope
{
    public readonly List<string> Names = new();
    public readonly Scope? Parent;       // non-null only for block scopes
    public Scope(Scope? parent) { Parent = parent; }
    public int Declare(string n) { var i = Names.IndexOf(n); if (i >= 0) return i; Names.Add(n); return Names.Count - 1; }
    public bool Lookup(string n, out int depth, out int idx)
    {
        depth = 0;
        for (var s = this; s != null; s = s.Parent, depth++)
        {
            var i = s.Names.IndexOf(n);
            if (i >= 0) { idx = i; return true; }
        }
        idx = -1; return false;
    }
}

public sealed class Parser
{
    private readonly List<Tok> _t;
    private int _p;
    private Scope _scope;
    private int _noDo;
    private int _loopDepth;      // >0 when directly inside while/until/for (not crossing a block/def)
    private readonly string _file;

    public Parser(List<Tok> toks, Scope scope, string file = "(eval)") { _t = toks; _scope = scope; _file = file; }

    public static Node ParseProgram(string src, string file, out Scope scope, int startLine = 1)
    {
        var toks = new Lexer(src, startLine).Tokenize();
        scope = new Scope(null);
        var p = new Parser(toks, scope, file);
        var body = p.ParseStatements(Terminators.None);
        if (p.Cur.K != T.Eof) throw p.Err("unexpected '" + p.Cur.S + "'");
        return body;
    }

    // ------------------------------------------------------------------ helpers

    private Tok Cur => _t[_p];
    private Tok PeekTok(int n = 1) => _t[Math.Min(_p + n, _t.Count - 1)];
    private SyntaxError Err(string m) => new SyntaxError(m, Cur.Line);
    private bool IsOp(string s) => Cur.K == T.Op && Cur.S == s;
    private bool IsKw(string s) => Cur.K == T.Kw && Cur.S == s;
    private bool AcceptOp(string s) { if (IsOp(s)) { _p++; return true; } return false; }
    private bool AcceptKw(string s) { if (IsKw(s)) { _p++; return true; } return false; }
    private void ExpectOp(string s) { if (!AcceptOp(s)) throw Err($"expected '{s}' but found '{Cur.S}'"); }
    private void ExpectKw(string s) { if (!AcceptKw(s)) throw Err($"expected '{s}' but found '{Cur.S}' ({Cur.K})"); }
    private void SkipNl() { while (Cur.K == T.Nl) _p++; }
    private void SkipTerms() { while (Cur.K == T.Nl) _p++; }
    private T N<T2>(T2 n, int line) where T2 : Node { n.Line = line; return default; }
    private static TNode At<TNode>(TNode n, int line) where TNode : Node { n.Line = line; return n; }

    [Flags] private enum Terminators { None = 0 }

    private bool AtStatementsEnd()
    {
        if (Cur.K == T.Eof) return true;
        if (Cur.K == T.Kw && Cur.S is "end" or "else" or "elsif" or "when" or "rescue" or "ensure" or "in") return true;
        if (Cur.K == T.Op && Cur.S == "}") return true;
        return false;
    }

    private Node ParseStatements(Terminators _)
    {
        var list = new List<Node>();
        SkipTerms();
        while (!AtStatementsEnd())
        {
            list.Add(ParseStatement());
            if (Cur.K != T.Nl && !AtStatementsEnd()) throw Err($"unexpected '{Cur.S}'");
            SkipTerms();
        }
        if (list.Count == 1) return list[0];
        return new Seq(list.ToArray());
    }

    private Node? ParseStatementsOrNull()
    {
        var n = ParseStatements(Terminators.None);
        return n is Seq { Body.Length: 0 } ? null : n;
    }

    // ------------------------------------------------------------------ statements

    private Node ParseStatement()
    {
        var line = Cur.Line;
        var e = ParseExprStmt();
        while (true)
        {
            if (Cur.K == T.Kw)
            {
                switch (Cur.S)
                {
                    case "if": { _p++; var c = ParseExprStmt(); e = At(new IfNode(c, e, null), line); continue; }
                    case "unless": { _p++; var c = ParseExprStmt(); e = At(new IfNode(c, null, e), line); continue; }
                    case "while":
                    {
                        _p++; var c = ParseExprStmt();
                        e = At(new WhileNode(c, e, false, e is BeginNode { PlainBegin: true }), line); continue;
                    }
                    case "until":
                    {
                        _p++; var c = ParseExprStmt();
                        e = At(new WhileNode(c, e, true, e is BeginNode { PlainBegin: true }), line); continue;
                    }
                    case "rescue": { _p++; var r = ParseExprStmt(); e = At(new RescueMod(e, r), line); continue; }
                }
            }
            break;
        }
        return e;
    }

    private Node ParseExprStmt()
    {
        var left = ParseNotExpr();
        while (Cur.K == T.Kw && (Cur.S == "and" || Cur.S == "or"))
        {
            var isAnd = Cur.S == "and"; var line = Cur.Line; _p++; SkipNl();
            var right = ParseNotExpr();
            left = isAnd ? At(new AndNode(left, right), line) : At(new OrNode(left, right), line);
        }
        return left;
    }

    private Node ParseNotExpr()
    {
        if (IsKw("not")) { var line = Cur.Line; _p++; var e = ParseNotExpr(); return At(new NotNode(e), line); }
        return ParseExpr(true);
    }

    // ------------------------------------------------------------------ expressions

    private bool LooksLikeMasgn()
    {
        var depth = 0; var sawComma = false;
        var i = _p;
        var first = _t[i];
        if (first.K == T.Kw && first.S is not ("self")) return false;
        if (first.K is T.Str or T.Int or T.Float or T.Sym) return false;
        for (; i < _t.Count; i++)
        {
            var t = _t[i];
            if (t.K == T.Nl || t.K == T.Eof) return false;
            if (t.K == T.Kw && depth == 0 && t.S is "do" or "if" or "unless" or "while" or "until" or "and" or "or" or "rescue") return false;
            if (t.K == T.Op)
            {
                if (t.S is "(" or "[" or "{") depth++;
                else if (t.S is ")" or "]" or "}") { depth--; if (depth < 0) return false; }
                else if (depth == 0)
                {
                    if (t.S == ",") sawComma = true;
                    else if (t.S == "=") return sawComma || first.K == T.Op && first.S == "*";
                    else if (t.S is "+=" or "-=" or "||=" or "==" or "=>" or "?" ) return false;
                }
            }
            if (t.K == T.Label && depth == 0) return false;
        }
        return false;
    }

    private Node ParseExpr(bool allowList)
    {
        var line = Cur.Line;
        if (allowList && (LooksLikeMasgn() || (IsOp("*") && LooksLikeMasgn())))
        {
            var lhs = ParseMlhs(false);
            ExpectOp("=");
            SkipNl();
            Node rhs; bool list;
            var items = new List<Node>();
            ParseRhsList(items);
            if (items.Count == 1 && items[0] is not SplatNode) { rhs = items[0]; list = false; }
            else { rhs = new ArrayNode(items.ToArray()); list = true; }
            return At(new MultiAsgn(lhs, rhs, list), line);
        }
        return ParseAssignment(allowList);
    }

    private void ParseRhsList(List<Node> items)
    {
        while (true)
        {
            if (IsOp("*")) { _p++; items.Add(new SplatNode(ParseTernary())); }
            else items.Add(ParseExprNoList());
            if (IsOp(",")) { _p++; SkipNl(); continue; }
            break;
        }
    }

    private Node ParseExprNoList() => ParseAssignment(false);

    private static readonly HashSet<string> OpAssignOps = new() { "+=", "-=", "*=", "/=", "%=", "**=", "||=", "&&=", "|=", "&=", "^=", "<<=", ">>=" };

    private Node ParseAssignment(bool allowList)
    {
        var line = Cur.Line;
        var left = ParseTernary();
        if (Cur.K == T.Op)
        {
            if (Cur.S == "=" && IsAssignable(left))
            {
                _p++; SkipNl();
                Node rhs;
                if (allowList && (IsOp("*") ))
                {
                    var items = new List<Node>(); ParseRhsList(items); rhs = new ArrayNode(items.ToArray());
                }
                else
                {
                    rhs = ParseAssignment(false);
                    if (allowList && IsOp(",") && !(left is CallNode { Name: "[]" }) )
                    {
                        var items = new List<Node> { rhs };
                        while (AcceptOp(",")) { SkipNl(); if (IsOp("*")) { _p++; items.Add(new SplatNode(ParseTernary())); } else items.Add(ParseAssignment(false)); }
                        rhs = new ArrayNode(items.ToArray());
                    }
                }
                if (IsKw("rescue") && allowList) { _p++; var r = ParseAssignment(false); rhs = At(new RescueMod(rhs, r), line); }
                return BuildAssign(left, rhs, line);
            }
            if (OpAssignOps.Contains(Cur.S) && IsAssignable(left))
            {
                var op = Cur.S.Substring(0, Cur.S.Length - 1);
                _p++; SkipNl();
                var rhs = ParseAssignment(false);
                if (IsKw("rescue") && allowList) { _p++; var r = ParseAssignment(false); rhs = At(new RescueMod(rhs, r), line); }
                return At(new OpAsgnNode(left, op, rhs, left is CallNode ? null : MakeStore(left)), line);
            }
        }
        return left;
    }

    private static bool IsAssignable(Node n) => n switch
    {
        LVar or IVarNode or GVarNode or CVarNode or ConstNode or ScopedConst => true,
        CallNode c => (c.Args.Length == 0 && c.Block == null && c.Name != "[]" && (c.Recv != null || c.IsVCall) && !c.Name.EndsWith("?") && !c.Name.EndsWith("!")) || (c.Name == "[]" && c.Recv != null),
        _ => false,
    };

    private Node BuildAssign(Node target, Node rhs, int line)
    {
        switch (target)
        {
            case LVar lv: return At(new LAsgn(lv.Name, lv.Depth, lv.Idx, rhs), line);
            case IVarNode iv: return At(new IAsgn(iv.Name, rhs), line);
            case GVarNode gv: return At(new GAsgn(gv.Name, rhs), line);
            case CVarNode cv: return At(new CAsgn(cv.Name, rhs), line);
            case ConstNode cn: return At(new ConstAsgn(null, cn.Name, rhs), line);
            case ScopedConst sc: return At(new ConstAsgn(sc.Scope, sc.Name, rhs), line);
            case CallNode c when c.Name == "[]": return At(new IndexAsgn(c.Recv!, c.Args, rhs), line);
            case CallNode c when c.Recv == null && c.IsVCall:
            {
                var idx = _scope.Declare(c.Name);
                return At(new LAsgn(c.Name, 0, idx, rhs), line);
            }
            case CallNode c: return At(new AttrAsgn(c.Recv!, c.Name, rhs, c.SelfRecv, c.SafeNav), line);
        }
        throw Err("cannot assign");
    }

    private Func<Env, object?, object?> MakeStore(Node target)
    {
        switch (target)
        {
            case LVar lv:
            {
                var d = lv.Depth; var i = lv.Idx;
                return (e, v) => { var t = e; for (var k = d; k > 0; k--) t = t.Up!; t.V[i] = v; return v; };
            }
            case IVarNode iv: { var n = iv.Name; return (e, v) => { e.C.It.SetIvar(e.C.Self, n, v); return v; }; }
            case GVarNode gv: { var n = gv.Name; return (e, v) => { e.C.It.SetGlobal(n, v); return v; }; }
            case CVarNode cv: { var n = cv.Name; return (e, v) => { e.C.It.SetCVar(e.C, n, v); return v; }; }
            case ConstNode cn: { var n = cn.Name; return (e, v) => { e.C.It.SetConst(e.C.Lex.Mod, n, v); return v; }; }
            case ScopedConst sc: { var n = sc.Name; var s = sc.Scope; return (e, v) => { e.C.It.SetConst(s == null ? e.C.It.ObjectClass : (RClass)s.Eval(e)!, n, v); return v; }; }
            case CallNode c when c.Name == "[]":
            {
                var recv = c.Recv!; var idx = c.Args;
                return (e, v) =>
                {
                    var r = recv.Eval(e); var l = new List<object?>();
                    foreach (var a in idx) { if (a is SplatNode) l.AddRange(((RArray)a.Eval(e)!).L); else l.Add(a.Eval(e)); }
                    l.Add(v); e.C.It.SendChecked(r, "[]=", l.ToArray(), null, true, e.C); return v;
                };
            }
            case CallNode c when c.Recv == null && c.IsVCall:
            {
                var idx = _scope.Declare(c.Name); var name = c.Name;
                return (e, v) => { e.V[idx] = v; return v; };
            }
            case CallNode c:
            {
                var recv = c.Recv!; var name = c.Name + "="; var self = c.SelfRecv;
                return (e, v) => { var r = recv.Eval(e); e.C.It.SendChecked(r, name, new[] { v }, null, self, e.C); return v; };
            }
        }
        throw Err("cannot assign to this expression");
    }

    private MlhsItem ParseMlhs(bool nested)
    {
        var m = new MlhsItem();
        var seenSplat = false;
        while (true)
        {
            (Func<Env, object?, object?>? Store, MlhsItem? Nested) item;
            var isSplat = false;
            if (IsOp("*"))
            {
                _p++; isSplat = true;
                if (IsOp(",") || IsOp("=") || IsOp(")") || IsOp("|") || Cur.K == T.Nl || IsKw("in")) item = (null, null);
                else item = (MakeStore(ParseMlhsTarget()), null);
            }
            else if (IsOp("("))
            {
                _p++; var inner = ParseMlhs(true); ExpectOp(")"); item = (null, inner);
            }
            else item = (MakeStore(ParseMlhsTarget()), null);
            if (isSplat) { m.HasSplat = true; m.Splat = item.Store == null ? null : item; seenSplat = true; }
            else if (seenSplat) m.Post.Add(item); else m.Pre.Add(item);
            if (IsOp(",")) { _p++; if (IsOp("=") || IsOp(")") || IsOp("|") ) break; continue; }
            break;
        }
        return m;
    }

    private Node ParseMlhsTarget()
    {
        var n = ParsePrimaryPostfix();
        if (n is CallNode { IsVCall: true, Recv: null } c) { var idx = _scope.Declare(c.Name); return new LVar(c.Name, 0, idx); }
        return n;
    }

    private Node ParseTernary()
    {
        var line = Cur.Line;
        var cond = ParseRange();
        if (IsOp("?"))
        {
            _p++; SkipNl();
            var a = ParseTernaryBranch();
            SkipNl();
            if (Cur.K == T.Label)
            {
                // `x ? a : b` lexed with attached colon cannot occur; labels here mean `cond ? foo: bar` – unsupported
                throw Err("unexpected label in ternary");
            }
            ExpectOp(":"); SkipNl();
            var b = ParseTernaryBranch();
            return At(new IfNode(cond, a, b), line);
        }
        return cond;
    }

    private Node ParseTernaryBranch()
    {
        var n = ParseAssignment(false);
        return n;
    }

    private Node ParseRange()
    {
        var line = Cur.Line;
        if (IsOp("..") || IsOp("..."))
        {
            var excl = Cur.S == "..."; _p++;
            var e = ParseBinary(0);
            return At(new RangeNode(null, e, excl), line);
        }
        var left = ParseBinary(0);
        if (IsOp("..") || IsOp("..."))
        {
            var excl = Cur.S == "..."; _p++;
            Node? right = null;
            if (CanStartExpr(Cur) && !(Cur.K == T.Kw && Cur.S is "then" or "do")) right = ParseBinary(0);
            return At(new RangeNode(left, right, excl), line);
        }
        return left;
    }

    private bool CanStartExpr(Tok t)
    {
        switch (t.K)
        {
            case T.Nl: case T.Eof: return false;
            case T.Kw: return t.S is "nil" or "true" or "false" or "self" or "not" or "defined?" or "__FILE__" or "__LINE__" or "if" or "unless" or "case" or "begin" or "yield" or "super" or "while" or "lambda" or "def";
            case T.Op: return t.S is "(" or "[" or "{" or "-" or "+" or "!" or "~" or "::" or "->" or "*" or "&" or "..";
            default: return true;
        }
    }

    // precedence table: lowest first
    private static readonly string[][] Levels =
    {
        new[] { "||" },
        new[] { "&&" },
        new[] { "<=>", "==", "===", "!=", "=~", "!~" },
        new[] { "<", "<=", ">", ">=" },
        new[] { "|", "^" },
        new[] { "&" },
        new[] { "<<", ">>" },
        new[] { "+", "-" },
        new[] { "*", "/", "%" },
    };

    private Node ParseBinary(int level)
    {
        if (level >= Levels.Length) return ParseUnaryMinus();
        var left = ParseBinary(level + 1);
        while (Cur.K == T.Op && Array.IndexOf(Levels[level], Cur.S) >= 0)
        {
            var op = Cur.S; var line = Cur.Line;
            // `foo -1` style handled earlier (command-arg detection); here it's a binary op
            _p++; SkipNl();
            var right = ParseBinary(level + 1);
            // `a && b = 1` and `a || b += 1`: an assignment may stand on the right
            // of a boolean operator (the whole assignment is the operand).
            if (level <= 1 && Cur.K == T.Op && IsAssignable(right))
            {
                if (Cur.S == "=")
                {
                    _p++; SkipNl();
                    right = BuildAssign(right, ParseAssignment(false), line);
                }
                else if (OpAssignOps.Contains(Cur.S))
                {
                    var aop = Cur.S.Substring(0, Cur.S.Length - 1);
                    _p++; SkipNl();
                    var arhs = ParseAssignment(false);
                    right = At(new OpAsgnNode(right, aop, arhs, right is CallNode ? null : MakeStore(right)), line);
                }
            }
            left = MakeBinary(op, left, right, line);
            if (level == 2 && Cur.K == T.Op && Array.IndexOf(Levels[2], Cur.S) >= 0) { /* non-associative in Ruby; accept left-assoc */ }
        }
        return left;
    }

    private Node MakeBinary(string op, Node l, Node r, int line)
    {
        switch (op)
        {
            case "||": return At(new OrNode(l, r), line);
            case "&&": return At(new AndNode(l, r), line);
            case "!=": return At(new NotEqNode(l, r), line);
            case "!~": return At(new NotNode(At(new CallNode { Recv = l, Name = "=~", Args = new[] { r } }, line)), line);
        }
        return At(new CallNode { Recv = l, Name = op, Args = new[] { r }, SelfRecv = l is SelfNode }, line);
    }

    private Node ParseUnaryMinus()
    {
        var line = Cur.Line;
        if (IsOp("-") )
        {
            _p++;
            if ((Cur.K == T.Int || Cur.K == T.Float) && !Cur.SpB)
            {
                // numeric literal: fold unless followed by ** (which binds tighter)
                var nt = PeekTok(1);
                if (!(nt.K == T.Op && nt.S == "**"))
                {
                    var tk = Cur;
                    tk.V = tk.V switch { long l0 => (object)(-l0), double d0 => -d0, BigInteger b0 => -b0, var o => o };
                    return ParsePow();
                }
                var lit = ParsePow();
                if (lit is Lit { V: long l }) return At(new Lit(-l), line);
                if (lit is Lit { V: double d }) return At(new Lit(-d), line);
                if (lit is Lit { V: BigInteger b }) return At(new Lit(-b), line);
                return At(new CallNode { Recv = lit, Name = "-@" }, line);
            }
            var e = ParseUnaryMinus();
            return At(new CallNode { Recv = e, Name = "-@" }, line);
        }
        return ParsePow();
    }

    private Node ParsePow()
    {
        var line = Cur.Line;
        var left = ParseUnary();
        if (IsOp("**"))
        {
            _p++; SkipNl();
            var right = ParseUnaryMinus(); // right assoc, allows 2 ** -1
            return At(new CallNode { Recv = left, Name = "**", Args = new[] { right } }, line);
        }
        return left;
    }

    private Node ParseUnary()
    {
        var line = Cur.Line;
        if (IsOp("!")) { _p++; var e = ParseUnary(); return At(new NotNode(e), line); }
        if (IsOp("~")) { _p++; var e = ParseUnary(); return At(new CallNode { Recv = e, Name = "~" }, line); }
        if (IsOp("+")) { _p++; var e = ParseUnary(); return At(new CallNode { Recv = e, Name = "+@" }, line); }
        if (IsOp("&") ) { throw Err("unexpected &"); }
        if (IsKw("defined?"))
        {
            _p++;
            var paren = IsOp("(") && !Cur.SpB;
            if (paren) { _p++; var e = ParseExprStmt(); ExpectOp(")"); return ParsePostfix(At(new DefinedNode(e), line)); }
            var e2 = ParseUnary(); return At(new DefinedNode(e2), line);
        }
        return ParsePrimaryPostfix();
    }

    // ------------------------------------------------------------------ primary + postfix

    private bool IsLocal(string name) => _scope.Lookup(name, out _, out _);

    private Node ParsePrimaryPostfix()
    {
        var e = ParsePrimary();
        return ParsePostfix(e);
    }

    private Node ParsePostfix(Node e)
    {
        while (true)
        {
            var line = Cur.Line;
            if (Cur.K == T.Op)
            {
                if (Cur.S == "." || Cur.S == "&.")
                {
                    var safe = Cur.S == "&."; _p++; SkipNl();
                    e = ParseMethodCallAfterDot(e, safe, line);
                    continue;
                }
                if (Cur.S == "::")
                {
                    if (PeekTok().K == T.Const && !(PeekTok(2).K == T.Op && PeekTok(2).S == "(" && !PeekTok(2).SpB))
                    {
                        _p++; var name = Cur.S; _p++;
                        e = At(new ScopedConst(e, name), line); continue;
                    }
                    if (PeekTok().K is T.Ident or T.Const)
                    {
                        _p++; e = ParseMethodCallAfterDot(e, false, line); continue;
                    }
                    break;
                }
                if (Cur.S == "[" && !Cur.SpB)
                {
                    _p++; SkipNl();
                    var saveNoDo = _noDo; _noDo = 0;
                    var args = ParseArgList("]", out var hasSplat, out _);
                    _noDo = saveNoDo;
                    e = At(new CallNode { Recv = e, Name = "[]", Args = args, HasSplat = hasSplat, SelfRecv = e is SelfNode }, line);
                    continue;
                }
                if (Cur.S == "[" && Cur.SpB && !(e is CallNode { IsVCall: true } ) && !IsCommandCandidate(e))
                {
                    // `x [1]` where x is a value: index
                    _p++; SkipNl();
                    var args = ParseArgList("]", out var hasSplat, out _);
                    e = At(new CallNode { Recv = e, Name = "[]", Args = args, HasSplat = hasSplat }, line);
                    continue;
                }
                if (Cur.S == "(" && !Cur.SpB && e is LVar) { }
                if (Cur.S == "{" && CanTakeBrace(e))
                {
                    var blk = ParseBraceBlock();
                    e = AttachBlock(e, blk); continue;
                }
            }
            else if (Cur.K == T.Kw && Cur.S == "do" && _noDo == 0 && CanTakeBrace(e))
            {
                var blk = ParseDoBlock();
                e = AttachBlock(e, blk); continue;
            }
            break;
        }
        return e;
    }

    private static bool IsCommandCandidate(Node e) => e is CallNode;

    private bool CanTakeBrace(Node e) => e switch
    {
        CallNode c => c.Block == null && c.BlockArg == null && c.Name != "[]" || (c.Name == "[]" && false),
        SuperNode s => s.Block == null && s.BlockArg == null,
        LambdaNode => false,
        _ => false,
    };

    private Node AttachBlock(Node e, BlockNode blk)
    {
        if (e is CallNode c) { c.Block = blk; c.IsVCall = false; return c; }
        if (e is SuperNode s) { s.Block = blk; return s; }
        throw Err("block given to non-call");
    }

    private Node ParseMethodCallAfterDot(Node recv, bool safe, int line)
    {
        string name;
        var t = Cur;
        if (t.K is T.Ident or T.Const or T.Kw) { name = t.S; _p++; }
        else if (t.K == T.Label) { // `a.b ? x : y` can lex `b:`—treat as name followed by colon not supported
            throw Err("unexpected label after '.'");
        }
        else if (t.K == T.Op && t.S == "(") { name = "call"; }
        else if (t.K == T.Op && (t.S is "+" or "-" or "*" or "/" or "%" or "**" or "==" or "<=>" or "<" or ">" or "<=" or ">=" or "<<" or ">>" or "!" or "[" or "&" or "|" or "^" or "=~" or "==="))
        {
            name = t.S; _p++;
            if (name == "[" ) { ExpectOp("]"); name = "[]"; if (IsOp("=") && !Cur.SpB) { _p++; name = "[]="; } }
        }
        else throw Err("expected method name after '.' but found '" + t.S + "'");
        var call = new CallNode { Recv = recv, Name = name, SafeNav = safe, SelfRecv = recv is SelfNode, Line = line };
        // setter / op-assign are handled by caller via IsAssignable
        if (IsOp("(") && !Cur.SpB)
        {
            _p++; SkipNl();
            var save = _noDo; _noDo = 0;
            call.Args = ParseArgList(")", out call.HasSplat, out var blockArg);
            _noDo = save;
            call.BlockArg = blockArg;
            return call;
        }
        if (CanStartCommandArg(Cur) && !IsOp("=") && !(Cur.K == T.Op && OpAssignOps.Contains(Cur.S)))
        {
            ParseCommandArgs(call);
        }
        return call;
    }

    private bool CanStartCommandArg(Tok t)
    {
        if (!t.SpB) return false;
        switch (t.K)
        {
            case T.Int: case T.Float: case T.Str: case T.Sym: case T.DSym: case T.Regex: case T.Ident: case T.Const:
            case T.IVar: case T.GVar: case T.CVar: case T.Words: case T.Symbols: case T.Label: case T.XStr: return true;
            case T.Kw: return t.S is "nil" or "true" or "false" or "self" or "not" or "defined?" or "__FILE__" or "__LINE__" or "case" or "yield" or "super" or "def" or "begin";
            case T.Op:
                switch (t.S)
                {
                    case "[": return true;
                    case "(": return true;
                    case "->": return true;
                    case "-": case "*": case "&": case "::": case "**": case "+": return !t.SpA;
                    case "!": case "~": return !t.SpA;
                    case ":": return false;
                    case "..": case "...": return false;
                }
                return false;
        }
        return false;
    }

    private void ParseCommandArgs(CallNode call)
    {
        var save = _noDo; _noDo++;
        var args = new List<Node>(); var pairs = new List<(Node?, Node)>();
        var hasSplat = false; Node? blockArg = null;
        ParseArgItems(args, pairs, ref hasSplat, ref blockArg, null);
        _noDo = save;
        if (pairs.Count > 0) args.Add(new HashNode(pairs.ToArray()) { IsBraceless = true, Line = call.Line });
        call.Args = args.ToArray(); call.HasSplat = hasSplat; call.BlockArg = blockArg; call.IsVCall = false;
    }

    private Node[] ParseArgList(string close, out bool hasSplat, out Node? blockArg)
    {
        var args = new List<Node>(); var pairs = new List<(Node?, Node)>();
        hasSplat = false; blockArg = null;
        SkipNl();
        while (!IsOp(close))
        {
            ParseOneArg(args, pairs, ref hasSplat, ref blockArg);
            SkipNl();
            if (IsOp(",")) { _p++; SkipNl(); continue; }
            break;
        }
        SkipNl();
        ExpectOp(close);
        if (pairs.Count > 0) args.Add(new HashNode(pairs.ToArray()) { IsBraceless = true, Line = Cur.Line });
        return args.ToArray();
    }

    private void ParseArgItems(List<Node> args, List<(Node?, Node)> pairs, ref bool hasSplat, ref Node? blockArg, string? close)
    {
        while (true)
        {
            ParseOneArg(args, pairs, ref hasSplat, ref blockArg);
            if (IsOp(",")) { _p++; SkipNl(); continue; }
            break;
        }
    }

    private void ParseOneArg(List<Node> args, List<(Node?, Node)> pairs, ref bool hasSplat, ref Node? blockArg)
    {
        var line = Cur.Line;
        if (IsOp("*") ) { _p++; args.Add(At(new SplatNode(ParseTernary()), line)); hasSplat = true; return; }
        if (IsOp("&")) { _p++; blockArg = IsOp(")") ? new Lit(null) : ParseTernary(); return; }
        if (IsOp("**")) { _p++; pairs.Add((null, ParseTernary())); return; }
        if (Cur.K == T.Label)
        {
            var key = RSymbol.Get(Cur.S); _p++; SkipNl();
            Node v;
            if (IsOp(",") || IsOp(")") || Cur.K == T.Nl) v = IdentValue(key.Name, line);
            else v = ParseNoListExpr();
            pairs.Add((new Lit(key), v)); return;
        }
        if (Cur.K == T.Str && PeekTok().K == T.Op && PeekTok().S == ":" && !PeekTok().SpB)
        {
            var s = StrOf(Cur); _p += 2; SkipNl();
            pairs.Add((new DSymNode(AsDStr(s)), ParseNoListExpr())); return;
        }
        var e = ParseNoListExpr();
        if (IsOp("=>"))
        {
            _p++; SkipNl();
            var v = ParseNoListExpr();
            pairs.Add((e, v)); return;
        }
        if (pairs.Count > 0) { /* positional after keywords: keep order loosely */ }
        args.Add(e);
    }

    private Node IdentValue(string name, int line)
    {
        if (_scope.Lookup(name, out var d, out var i)) return At(new LVar(name, d, i), line);
        return At(new CallNode { Name = name, IsVCall = true }, line);
    }

    private Node ParseNoListExpr()
    {
        // `not` and low-prec and/or are not allowed in args; ParseAssignment(false) covers `a = b`
        if (IsKw("not")) { var line = Cur.Line; _p++; return At(new NotNode(ParseNoListExpr()), line); }
        return ParseAssignment(false);
    }

    private static DStrNode AsDStr(object[] parts) => new DStrNode(parts);

    private object[] StrOf(Tok t)
    {
        var parts = new List<object>();
        foreach (var p in t.Parts!)
        {
            if (p is string s) parts.Add(s);
            else
            {
                var ic = (InterpCode)p;
                var toks = new Lexer(ic.Code, ic.Line).Tokenize();
                var sub = new Parser(toks, _scope, _file);
                var body = sub.ParseStatements(Terminators.None);
                parts.Add(body);
            }
        }
        return parts.ToArray();
    }

    private Node StrToNode(Tok t)
    {
        var parts = StrOf(t);
        if (parts.Length == 0) return At(new StrNode(""), t.Line);
        if (parts.Length == 1 && parts[0] is string s) return At(new StrNode(s), t.Line);
        return At(new DStrNode(parts), t.Line);
    }

    // ------------------------------------------------------------------ primaries

    private Node ParsePrimary()
    {
        var t = Cur; var line = t.Line;
        switch (t.K)
        {
            case T.Int: _p++; return At(new Lit(t.V), line);
            case T.Float: _p++; return At(new Lit(t.V), line);
            case T.Str:
            {
                _p++;
                var n = StrToNode(t);
                while (Cur.K == T.Str && !Cur.Heredoc && !t.Heredoc && Cur.Line == t.Line)
                {
                    var n2 = StrToNode(Cur); _p++;
                    n = Concat(n, n2);
                }
                return n;
            }
            case T.XStr: _p++; return At(new CallNode { Name = "`", Args = new Node[] { At(new StrNode(t.S), line) }, SelfRecv = true }, line);
            case T.Sym: _p++; return At(new Lit(RSymbol.Get(t.S)), line);
            case T.DSym: _p++; return At(new DSymNode(new DStrNode(StrOf(t))), line);
            case T.Regex: _p++; return At(new RegexNode(StrOf(t), t.Flags), line);
            case T.Words:
            {
                _p++;
                var elems = new List<Node>();
                foreach (var w in t.WordParts!) elems.Add(new StrNode((string)w[0]));
                return At(new ArrayNode(elems.ToArray()), line);
            }
            case T.Symbols:
            {
                _p++;
                var elems = new List<Node>();
                foreach (var w in t.WordParts!) elems.Add(new Lit(RSymbol.Get((string)w[0])));
                return At(new ArrayNode(elems.ToArray()), line);
            }
            case T.IVar: _p++; return At(new IVarNode(t.S), line);
            case T.GVar: _p++; return At(new GVarNode(t.S), line);
            case T.CVar: _p++; return At(new CVarNode(t.S), line);
            case T.Const: return ParseConstPrimary();
            case T.Ident: return ParseIdentifier();
            case T.Label:
                // bare hash arg start in odd position, e.g. `puts a: 1` handled by command args; here it's an error
                throw Err("unexpected label '" + t.S + ":'");
            case T.Kw: return ParseKeyword();
            case T.Op: return ParseOpPrimary();
        }
        throw Err("unexpected '" + t.S + "'");
    }

    private Node Concat(Node a, Node b)
    {
        var parts = new List<object>();
        void Add(Node n) { if (n is StrNode s) parts.Add(s.S); else if (n is DStrNode d) parts.AddRange(d.Parts); }
        Add(a); Add(b);
        return At(new DStrNode(parts.ToArray()), a.Line);
    }

    private Node ParseConstPrimary()
    {
        var t = Cur; var line = t.Line; _p++;
        if (IsOp("(") && !Cur.SpB)
        {
            _p++; SkipNl(); var save = _noDo; _noDo = 0;
            var call = new CallNode { Name = t.S, Line = line };
            call.Args = ParseArgList(")", out call.HasSplat, out var ba); call.BlockArg = ba; _noDo = save;
            return call;
        }
        if (Cur.K == T.Str && Cur.SpB && Cur.Line == t.Line && (t.S is "Integer" or "Float" or "String" or "Array" or "Rational"))
        {
            var call = new CallNode { Name = t.S, Line = line }; ParseCommandArgs(call); return call;
        }
        return At(new ConstNode(t.S), line);
    }

    private Node ParseIdentifier()
    {
        var t = Cur; var line = t.Line; var name = t.S;
        _p++;
        // local variable?
        if (_scope.Lookup(name, out var d, out var i) && !(IsOp("(") && !Cur.SpB))
        {
            return At(new LVar(name, d, i), line);
        }
        // declaration by assignment
        if (Cur.K == T.Op && Cur.S == "=" && !Cur.SpB == false && IsSimpleAssignAhead())
        {
            var idx = _scope.Declare(name);
            return At(new LVar(name, 0, idx), line);
        }
        if (Cur.K == T.Op && OpAssignOps.Contains(Cur.S))
        {
            var idx = _scope.Declare(name);
            return At(new LVar(name, 0, idx), line);
        }
        switch (name)
        {
            case "block_given?": if (!(IsOp("(") && !Cur.SpB)) return At(new BlockGiven(), line); _p++; ExpectOp(")"); return At(new BlockGiven(), line);
            case "__method__": return At(new CurrentMethodName(), line);
            case "lambda" or "proc":
                if (IsOp("{") || IsKw("do"))
                {
                    var blk = IsOp("{") ? ParseBraceBlock() : ParseDoBlock();
                    if (name == "lambda") { return At(new LambdaNode(blk), line); }
                    return At(new CallNode { Name = "proc", Block = blk, Line = line }, line);
                }
                break;
            case "private" or "public" or "protected" or "module_function":
                if (!(IsOp("(") && !Cur.SpB) && !CanStartCommandArg(Cur) && !IsOp("{"))
                    return At(new VisNode(name), line);
                break;
            case "binding" or "local_variables": break;
            case "raise" or "fail": break;
        }
        var call = new CallNode { Name = name, IsVCall = true, Line = line };
        if (IsOp("(") && !Cur.SpB)
        {
            _p++; SkipNl(); var save = _noDo; _noDo = 0;
            call.Args = ParseArgList(")", out call.HasSplat, out var ba); call.BlockArg = ba; call.IsVCall = false; _noDo = save;
            return call;
        }
        if (CanStartCommandArg(Cur) && !(Cur.K == T.Op && Cur.S is "[" && false))
        {
            // `foo [1]` / `foo -1` etc. are command calls only when foo is not a local (we know it is not)
            ParseCommandArgs(call);
        }
        return call;
    }

    private bool IsSimpleAssignAhead() => true;

    private Node ParseOpPrimary()
    {
        var t = Cur; var line = t.Line;
        switch (t.S)
        {
            case "(":
            {
                _p++; var save = _noDo; _noDo = 0;
                SkipTerms();
                Node body;
                if (IsOp(")")) body = new Lit(null);
                else
                {
                    var list = new List<Node>();
                    while (!IsOp(")"))
                    {
                        list.Add(ParseStatement()); SkipTerms();
                    }
                    body = list.Count == 1 ? list[0] : new Seq(list.ToArray());
                }
                ExpectOp(")"); _noDo = save;
                return new ParenNode(body) { Line = line };
            }
            case "[":
            {
                _p++; var save = _noDo; _noDo = 0;
                var elems = ParseArgList("]", out _, out _);
                _noDo = save;
                // a braceless trailing hash inside [] is an element
                for (var k = 0; k < elems.Length; k++) if (elems[k] is HashNode hn) hn.IsBraceless = false;
                return At(new ArrayNode(elems), line);
            }
            case "{": return ParseHashLiteral();
            case "->": return ParseLambdaLiteral();
            case "::":
            {
                _p++; var name = Cur.S; _p++;
                return At(new ScopedConst(null, name), line);
            }
            case "..": case "...": { var excl = t.S == "..."; _p++; var e = ParseBinary(0); return At(new RangeNode(null, e, excl), line); }
            case "*": throw Err("unexpected *");
        }
        throw Err("unexpected '" + t.S + "'");
    }

    private Node ParseHashLiteral()
    {
        var line = Cur.Line; _p++;
        var save = _noDo; _noDo = 0;
        var pairs = new List<(Node?, Node)>();
        SkipNl();
        while (!IsOp("}"))
        {
            if (IsOp("**")) { _p++; pairs.Add((null, ParseTernary())); }
            else if (Cur.K == T.Label)
            {
                var key = RSymbol.Get(Cur.S); _p++; SkipNl();
                if (IsOp(",") || IsOp("}")) pairs.Add((new Lit(key), IdentValue(key.Name, line)));
                else pairs.Add((new Lit(key), ParseNoListExpr()));
            }
            else if (Cur.K == T.Str && PeekTok().K == T.Op && PeekTok().S == ":" && !PeekTok().SpB)
            {
                var s = StrOf(Cur); _p += 2; SkipNl();
                pairs.Add((new DSymNode(AsDStr(s)), ParseNoListExpr()));
            }
            else
            {
                var k = ParseNoListExpr(); SkipNl();
                ExpectOp("=>"); SkipNl();
                pairs.Add((k, ParseNoListExpr()));
            }
            SkipNl();
            if (IsOp(",")) { _p++; SkipNl(); continue; }
            break;
        }
        SkipNl(); ExpectOp("}"); _noDo = save;
        return At(new HashNode(pairs.ToArray()), line);
    }

    private Node ParseLambdaLiteral()
    {
        var line = Cur.Line; _p++;
        var blk = new BlockNode { Line = line, IsLambdaLiteral = true };
        var outer = _scope; _scope = new Scope(outer);
        var saveLoop = _loopDepth; _loopDepth = 0;
        if (IsOp("(")) { _p++; blk.Params = ParseParamList(")", true); ExpectOp(")"); blk.HasExplicitParams = true; }
        else if (Cur.K == T.Ident || IsOp("*") || IsOp("&")) { blk.Params = ParseParamList("{", true, bare: true); blk.HasExplicitParams = true; }
        if (IsOp("{"))
        {
            _p++; var save = _noDo; _noDo = 0;
            blk.Body = ParseStatementsOrNull(); ExpectOp("}"); _noDo = save;
        }
        else if (IsKw("do"))
        {
            _p++; var save = _noDo; _noDo = 0;
            blk.Body = ParseBodyWithRescue(); ExpectKw("end"); _noDo = save;
        }
        else throw Err("lambda body expected");
        blk.NumVars = _scope.Names.Count; _scope = outer; _loopDepth = saveLoop;
        return At(new LambdaNode(blk), line);
    }

    private BlockNode ParseBraceBlock()
    {
        var line = Cur.Line; ExpectOp("{");
        var blk = new BlockNode { Line = line };
        var outer = _scope; _scope = new Scope(outer);
        var saveLoop = _loopDepth; _loopDepth = 0;
        var save = _noDo; _noDo = 0;
        SkipNl();
        if (IsOp("|")) { _p++; blk.Params = ParseParamList("|", true); ExpectOp("|"); blk.HasExplicitParams = true; }
        else if (IsOp("||")) { _p++; blk.HasExplicitParams = true; }
        blk.Body = ParseStatementsOrNull();
        ExpectOp("}");
        blk.NumVars = _scope.Names.Count; _scope = outer; _loopDepth = saveLoop; _noDo = save;
        return blk;
    }

    private BlockNode ParseDoBlock()
    {
        var line = Cur.Line; ExpectKw("do");
        var blk = new BlockNode { Line = line };
        var outer = _scope; _scope = new Scope(outer);
        var saveLoop = _loopDepth; _loopDepth = 0;
        var save = _noDo; _noDo = 0;
        SkipNl();
        if (IsOp("|")) { _p++; blk.Params = ParseParamList("|", true); ExpectOp("|"); blk.HasExplicitParams = true; }
        else if (IsOp("||")) { _p++; blk.HasExplicitParams = true; }
        blk.Body = ParseBodyWithRescue();
        ExpectKw("end");
        blk.NumVars = _scope.Names.Count; _scope = outer; _loopDepth = saveLoop; _noDo = save;
        return blk;
    }

    private ParamList ParseParamList(string close, bool isBlock, bool bare = false)
    {
        var pl = new ParamList();
        SkipNl();
        var seenRest = false;
        while (!(IsOp(close) && !bare) && !(bare && (IsOp("{") || IsKw("do"))) )
        {
            if (Cur.K == T.Nl && close == ")") { SkipNl(); continue; }
            if (IsOp(";")) break;
            if (Cur.K == T.Nl && Cur.S == ";") { _p++; // block-local variables
                while (Cur.K == T.Ident) { _scope.Declare(Cur.S); _p++; if (IsOp(",")) _p++; }
                break; }
            if (IsOp("*"))
            {
                _p++; var p = new Param();
                if (Cur.K == T.Ident) { p.Name = Cur.S; p.Slot = _scope.Declare(Cur.S); _p++; } else p.Slot = -1;
                pl.Rest = p; seenRest = true;
            }
            else if (IsOp("**"))
            {
                _p++; var p = new Param();
                if (Cur.K == T.Ident) { p.Name = Cur.S; p.Slot = _scope.Declare(Cur.S); _p++; } else if (IsKw("nil")) { _p++; p.Slot = -1; } else p.Slot = -1;
                pl.KwRest = p;
            }
            else if (IsOp("&"))
            {
                _p++; var p = new Param();
                if (Cur.K == T.Ident) { p.Name = Cur.S; p.Slot = _scope.Declare(Cur.S); _p++; } else p.Slot = -1;
                pl.BlockParam = p;
            }
            else if (IsOp("("))
            {
                _p++; var p = new Param { Destructure = ParseDestructure() };
                ExpectOp(")");
                p.Slot = _scope.Declare("%d" + _p);
                (seenRest ? pl.Post : pl.Pre).Add(p);
            }
            else if (Cur.K == T.Label)
            {
                var p = new Param { Name = Cur.S }; _p++;
                p.Slot = _scope.Declare(p.Name);
                if (!(IsOp(",") || IsOp(close) || Cur.K == T.Nl)) p.Default = ParseTernary();
                pl.Kw.Add(p);
            }
            else if (Cur.K == T.Ident)
            {
                var p = new Param { Name = Cur.S }; _p++;
                p.Slot = _scope.Declare(p.Name);
                if (IsOp("=")) { _p++; p.Default = ParseTernary(); pl.Opt.Add(p); }
                else (seenRest ? pl.Post : pl.Pre).Add(p);
                if (!seenRest && pl.Opt.Count > 0 && p.Default == null) { pl.Pre.Remove(p); pl.Post.Add(p); seenRest = false; }
            }
            else break;
            SkipNlIf(close == ")");
            if (IsOp(",")) { _p++; SkipNlIf(close == ")"); continue; }
            if (Cur.K == T.Nl && Cur.S == ";") { _p++; while (Cur.K == T.Ident) { _scope.Declare(Cur.S); _p++; if (IsOp(",")) _p++; } }
            break;
        }
        return pl;
    }

    private void SkipNlIf(bool c) { if (c) SkipNl(); }

    private Param[] ParseDestructure()
    {
        var list = new List<Param>();
        while (!IsOp(")"))
        {
            var p = new Param();
            if (IsOp("*")) { _p++; p.RestSlot = 1; if (Cur.K == T.Ident) { p.Name = Cur.S; p.Slot = _scope.Declare(Cur.S); _p++; } else p.Slot = -1; }
            else if (IsOp("(")) { _p++; p.Destructure = ParseDestructure(); ExpectOp(")"); p.Slot = -1; }
            else { p.Name = Cur.S; p.Slot = _scope.Declare(Cur.S); _p++; }
            list.Add(p);
            if (IsOp(",")) { _p++; continue; }
            break;
        }
        return list.ToArray();
    }

    // ------------------------------------------------------------------ keywords

    private Node ParseKeyword()
    {
        var t = Cur; var line = t.Line;
        switch (t.S)
        {
            case "nil": _p++; return At(new Lit(null), line);
            case "true": _p++; return At(new Lit(Interp.True), line);
            case "false": _p++; return At(new Lit(Interp.False), line);
            case "self": _p++; return At(new SelfNode(), line);
            case "__FILE__": _p++; return At(new StrNode(_file), line);
            case "__LINE__": _p++; return At(new Lit((long)line), line);
            case "if": return ParseIf(false);
            case "unless": return ParseIf(true);
            case "while": case "until": return ParseWhile();
            case "case": return ParseCase();
            case "for": return ParseFor();
            case "begin": return ParseBegin();
            case "def": return ParseDef();
            case "class": return ParseClass();
            case "module": return ParseModule();
            case "return": case "break": case "next": return ParseJump();
            case "redo": _p++; return At(new RedoNode(), line);
            case "retry": _p++; return At(new RetryNode(), line);
            case "yield": return ParseYield();
            case "super": return ParseSuper();
            case "alias": return ParseAlias();
            case "undef":
            {
                _p++; var names = new List<string>();
                do { names.Add(ParseMethodNameToken()); } while (AcceptOp(","));
                return At(new UndefNode { Names = names.ToArray() }, line);
            }
            case "defined?": return ParseUnary();
            case "not": { _p++; var e = ParseExpr(false); return At(new NotNode(e), line); }
            case "then": case "do": break;
            case "BEGIN": case "END":
            {
                _p++; ExpectOp("{"); var b = ParseStatementsOrNull(); ExpectOp("}"); return b ?? new Lit(null);
            }
        }
        throw Err("unexpected keyword '" + t.S + "'");
    }

    private string ParseMethodNameToken()
    {
        var t = Cur; _p++;
        if (t.K == T.Sym) return t.S;
        if (t.K is T.Ident or T.Const or T.Kw) { var n = t.S; if (IsOp("=") && !Cur.SpB && PeekTok().SpB == false && false) { } return n; }
        if (t.K == T.GVar) return t.S;
        if (t.K == T.Op) { var n = t.S; if (n == "[") { ExpectOp("]"); n = "[]"; if (IsOp("=") && !Cur.SpB) { _p++; n = "[]="; } } return n; }
        throw Err("bad method name");
    }

    private Node ParseAlias()
    {
        var line = Cur.Line; _p++;
        if (Cur.K == T.GVar) { var n = Cur.S; _p++; var o = Cur.S; _p++; return At(new AliasNode { New = n, Old = o, Kind = "gvar" }, line); }
        var a = ParseMethodNameToken(); var b = ParseMethodNameToken();
        return At(new AliasNode { New = a, Old = b }, line);
    }

    private Node ParseJump()
    {
        var t = Cur; var line = t.Line; _p++;
        Node? val = null;
        if (CanStartExpr(Cur) && !(Cur.K == T.Kw && Cur.S is "if" or "unless" or "while" or "until" or "rescue" or "end" or "and" or "or") && Cur.K != T.Nl && !(Cur.K == T.Op && Cur.S is "}" or ")" or "]" or ":" or "?" or "," ))
        {
            var items = new List<Node>();
            do
            {
                if (IsOp("*")) { _p++; items.Add(new SplatNode(ParseTernary())); }
                else items.Add(ParseNoListExpr());
            } while (AcceptOp(","));
            val = items.Count == 1 && items[0] is not SplatNode ? items[0] : new ArrayNode(items.ToArray());
        }
        return t.S switch
        {
            "return" => At(new ReturnNode(val), line),
            "break" => At(new BreakNode(val), line),
            _ => At(new NextNode(val), line),
        };
    }

    private Node ParseYield()
    {
        var line = Cur.Line; _p++;
        var y = new YieldNode { Line = line };
        if (IsOp("(") && !Cur.SpB)
        {
            _p++; SkipNl(); var save = _noDo; _noDo = 0;
            y.Args = ParseArgList(")", out y.HasSplat, out _); _noDo = save;
        }
        else if (CanStartCommandArg(Cur) || (Cur.SpB && Cur.K == T.Op && Cur.S == "["))
        {
            var tmp = new CallNode { Line = line }; ParseCommandArgs(tmp); y.Args = tmp.Args; y.HasSplat = tmp.HasSplat;
        }
        return y;
    }

    private Node ParseSuper()
    {
        var line = Cur.Line; _p++;
        var s = new SuperNode { Line = line, Zsuper = true };
        if (IsOp("(") && !Cur.SpB)
        {
            _p++; SkipNl(); var save = _noDo; _noDo = 0;
            s.Args = ParseArgList(")", out s.HasSplat, out var ba); s.BlockArg = ba; s.Zsuper = false; _noDo = save;
        }
        else if (CanStartCommandArg(Cur))
        {
            var tmp = new CallNode { Line = line }; ParseCommandArgs(tmp); s.Args = tmp.Args; s.HasSplat = tmp.HasSplat; s.BlockArg = tmp.BlockArg; s.Zsuper = false;
        }
        return s;
    }

    private Node ParseIf(bool unless)
    {
        var line = Cur.Line; _p++;
        var save = _noDo; _noDo = 0;
        var cond = ParseExprStmt();
        AcceptKw("then"); SkipTerms(); AcceptKw("then");
        var body = ParseStatementsOrNull();
        Node? els = null;
        if (IsKw("elsif"))
        {
            els = ParseIfRest();
        }
        else if (AcceptKw("else")) { els = ParseStatementsOrNull(); }
        ExpectKw("end"); _noDo = save;
        return unless ? At(new IfNode(cond, els, body), line) : At(new IfNode(cond, body, els), line);
    }

    private Node ParseIfRest()
    {
        var line = Cur.Line; _p++; // elsif
        var cond = ParseExprStmt();
        AcceptKw("then"); SkipTerms(); AcceptKw("then");
        var body = ParseStatementsOrNull();
        Node? els = null;
        if (IsKw("elsif")) els = ParseIfRest();
        else if (AcceptKw("else")) els = ParseStatementsOrNull();
        return At(new IfNode(cond, body, els), line);
    }

    private Node ParseWhile()
    {
        var line = Cur.Line; var until = Cur.S == "until"; _p++;
        _noDo++;
        var cond = ParseExprStmt();
        _noDo--;
        AcceptKw("do"); SkipTerms();
        _loopDepth++;
        var body = ParseStatementsOrNull();
        _loopDepth--;
        ExpectKw("end");
        return At(new WhileNode(cond, body, until, false), line);
    }

    private Node ParseFor()
    {
        var line = Cur.Line; _p++;
        var mlhs = ParseMlhs(false);
        ExpectKw("in");
        _noDo++;
        var iter = ParseExprStmt();
        _noDo--;
        AcceptKw("do"); SkipTerms();
        _loopDepth++;
        var body = ParseStatementsOrNull();
        _loopDepth--;
        ExpectKw("end");
        Func<Env, object?, object?> assign;
        if (mlhs.Pre.Count == 1 && !mlhs.HasSplat && mlhs.Pre[0].Store != null) assign = mlhs.Pre[0].Store!;
        else assign = (e, v) => { mlhs.Assign(e, e.C.It.ToAryForMasgn(v)); return v; };
        return At(new ForNode(new Lit(null), iter, body, assign), line);
    }

    private Node ParseCase()
    {
        var line = Cur.Line; _p++;
        Node? subject = null;
        if (Cur.K != T.Nl && !IsKw("when")) subject = ParseExprStmt();
        SkipTerms();
        var whens = new List<(Node[], Node?)>();
        Node? els = null;
        while (IsKw("when"))
        {
            _p++;
            var conds = new List<Node>();
            do
            {
                SkipNl();
                if (IsOp("*")) { _p++; conds.Add(new SplatNode(ParseTernary())); }
                else conds.Add(ParseTernary());
            } while (AcceptOp(","));
            AcceptKw("then"); SkipTerms(); AcceptKw("then");
            var body = ParseStatementsOrNull();
            whens.Add((conds.ToArray(), body));
        }
        if (AcceptKw("else")) els = ParseStatementsOrNull();
        ExpectKw("end");
        return At(new CaseNode(subject, whens.ToArray(), els), line);
    }

    private Node ParseBegin()
    {
        var line = Cur.Line; _p++;
        var save = _noDo; _noDo = 0;
        var body = ParseBodyWithRescue(out var rescues, out var elseBody, out var ensure);
        ExpectKw("end"); _noDo = save;
        var b = new BeginNode { Body = body, Rescues = rescues, ElseBody = elseBody, Ensure = ensure, Line = line };
        b.PlainBegin = rescues.Length == 0 && elseBody == null && ensure == null;
        return b;
    }

    private Node? ParseBodyWithRescue()
    {
        var body = ParseBodyWithRescue(out var rescues, out var elseBody, out var ensure);
        if (rescues.Length == 0 && elseBody == null && ensure == null) return body;
        return new BeginNode { Body = body, Rescues = rescues, ElseBody = elseBody, Ensure = ensure };
    }

    private Node? ParseBodyWithRescue(out RescueClause[] rescues, out Node? elseBody, out Node? ensure)
    {
        var body = ParseStatementsOrNull();
        var list = new List<RescueClause>();
        elseBody = null; ensure = null;
        while (IsKw("rescue"))
        {
            _p++;
            var rc = new RescueClause();
            var classes = new List<Node>();
            while (Cur.K != T.Nl && !IsKw("then") && !IsOp("=>"))
            {
                if (IsOp("*")) { _p++; classes.Add(new SplatNode(ParseTernary())); }
                else classes.Add(ParseTernary());
                if (!AcceptOp(",")) break;
                SkipNl();
            }
            rc.Classes = classes.ToArray();
            if (AcceptOp("=>"))
            {
                var target = ParseMlhsTarget();
                var store = MakeStore(target);
                rc.Assign = store;
            }
            AcceptKw("then");
            rc.Body = ParseStatementsOrNull();
            list.Add(rc);
        }
        if (AcceptKw("else")) elseBody = ParseStatementsOrNull();
        if (AcceptKw("ensure")) ensure = ParseStatementsOrNull();
        rescues = list.ToArray();
        return body;
    }

    private Node ParseDef()
    {
        var line = Cur.Line; _p++;
        var def = new DefNode { Line = line, File = _file };
        // name forms: name | self.name | Const.name | ident.name | operator
        string name; Node? singleton = null;
        var t = Cur;
        if (t.K == T.Kw && t.S == "self" && PeekTok().K == T.Op && PeekTok().S == ".") { _p += 2; singleton = new SelfNode(); t = Cur; }
        else if ((t.K == T.Const || t.K == T.Ident) && PeekTok().K == T.Op && PeekTok().S == "." && !PeekTok().SpB)
        {
            _p += 2;
            singleton = t.K == T.Const ? new ConstNode(t.S) : IdentValue(t.S, line);
            t = Cur;
        }
        _p++;
        if (t.K is T.Ident or T.Const or T.Kw)
        {
            name = t.S;
            if (IsOp("=") && !Cur.SpB && (PeekTok().K == T.Op && PeekTok().S == "(" || (PeekTok().K == T.Ident && !PeekTok().SpB)) ) { _p++; name += "="; }
            else if (IsOp("=") && !Cur.SpB && PeekTok().K == T.Ident) { _p++; name += "="; }
        }
        else if (t.K == T.Label) { name = t.S; /* def foo:  – not valid */ }
        else if (t.K == T.Op)
        {
            name = t.S;
            if (name == "[") { ExpectOp("]"); name = "[]"; if (IsOp("=") && !Cur.SpB) { _p++; name = "[]="; } }
            else if ((name == "+" || name == "-" || name == "!" || name == "~") && IsOp("@") ) { _p++; name += "@"; }
            else if (name is "+" or "-" && Cur.K == T.IVar && Cur.S == "@") { _p++; name += "@"; }
        }
        else throw Err("bad method name '" + t.S + "'");
        if ((name == "+" || name == "-" || name == "!" || name == "~") && Cur.K == T.IVar && Cur.S == "@") { _p++; name += "@"; }
        def.Name = name; def.Singleton = singleton;
        var outer = _scope; _scope = new Scope(null);
        var saveLoop = _loopDepth; _loopDepth = 0; var saveNoDo = _noDo; _noDo = 0;
        if (IsOp("(")) { _p++; def.Params = ParseParamList(")", false); SkipNl(); ExpectOp(")"); }
        else if (Cur.K != T.Nl && !IsOp("=")) { def.Params = ParseParamList("\n", false, bare: true); }
        if (IsOp("="))
        {
            _p++; SkipNl();
            def.Body = ParseStatement();
        }
        else
        {
            def.Body = ParseBodyWithRescue();
            ExpectKw("end");
        }
        def.NumVars = _scope.Names.Count;
        _scope = outer; _loopDepth = saveLoop; _noDo = saveNoDo;
        return def;
    }

    private Node ParseCPath(out Node? scope, out string name)
    {
        scope = null;
        Node? s = null;
        if (IsOp("::")) { _p++; s = new ConstNode("Object"); }
        var tok = Cur;
        if (tok.K != T.Const) throw Err("class/module name must be CONSTANT");
        _p++;
        var nm = tok.S;
        while (IsOp("::") && PeekTok().K == T.Const)
        {
            _p++;
            s = s == null ? new ConstNode(nm) : new ScopedConst(s, nm);
            nm = Cur.S; _p++;
        }
        scope = s; name = nm;
        return null!;
    }

    private Node ParseClass()
    {
        var line = Cur.Line; _p++;
        if (IsOp("<<"))
        {
            _p++;
            var target = ParseExpr(false);
            SkipTerms();
            var outer = _scope; _scope = new Scope(null); var saveLoop = _loopDepth; _loopDepth = 0;
            var body = ParseStatementsOrNull(); ExpectKw("end");
            var n = new SClassNode { Target = target, Body = body, NumVars = _scope.Names.Count, Line = line };
            _scope = outer; _loopDepth = saveLoop;
            return n;
        }
        ParseCPath(out var scope, out var name);
        Node? sup = null;
        if (IsOp("<")) { _p++; sup = ParseExpr(false); }
        SkipTerms();
        var outer2 = _scope; _scope = new Scope(null); var saveLoop2 = _loopDepth; _loopDepth = 0; var saveNo = _noDo; _noDo = 0;
        var b = ParseBodyWithRescue(); ExpectKw("end");
        var node = new ClassNode { Scope = scope, Name = name, SuperExpr = sup, Body = b, NumVars = _scope.Names.Count, Line = line };
        _scope = outer2; _loopDepth = saveLoop2; _noDo = saveNo;
        return node;
    }

    private Node ParseModule()
    {
        var line = Cur.Line; _p++;
        ParseCPath(out var scope, out var name);
        SkipTerms();
        var outer = _scope; _scope = new Scope(null); var saveLoop = _loopDepth; _loopDepth = 0; var saveNo = _noDo; _noDo = 0;
        var b = ParseBodyWithRescue(); ExpectKw("end");
        var node = new ClassNode { Scope = scope, Name = name, Body = b, IsModule = true, NumVars = _scope.Names.Count, Line = line };
        _scope = outer; _loopDepth = saveLoop; _noDo = saveNo;
        return node;
    }
}

public sealed class ParenNode : Node
{
    public readonly Node Body; public ParenNode(Node b) { Body = b; }
    public override object? Eval(Env e) => Body.Eval(e);
    public override string? DefinedKind(Env e) => Body.DefinedKind(e);
}

public sealed class NotEqNode : Node
{
    public readonly Node A, B; public NotEqNode(Node a, Node b) { A = a; B = b; }
    public override object? Eval(Env e)
    {
        var it = e.C.It; var a = A.Eval(e); var b = B.Eval(e);
        var m = it.FindMethod(it.ClassOfForDispatch(a), "!=");
        if (m != null && m is not NativeMethod) return m.Call(it, a, new[] { b }, null);
        return !it.Equal(a, b);
    }
}

/// <summary>`private` / `public` / `protected` / `module_function` without arguments.</summary>
public sealed class VisNode : Node
{
    public readonly string Kind; public VisNode(string k) { Kind = k; }
    public override object? Eval(Env e)
    {
        switch (Kind)
        {
            case "private": e.C.DefVis = Visibility.Private; e.C.ModuleFunction = false; break;
            case "public": e.C.DefVis = Visibility.Public; e.C.ModuleFunction = false; break;
            case "protected": e.C.DefVis = Visibility.Protected; e.C.ModuleFunction = false; break;
            case "module_function": e.C.ModuleFunction = true; break;
        }
        return null;
    }
}
