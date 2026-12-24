using System;
using System.Globalization;

namespace UniversalRPG.Web;

/// <summary>
/// The few JavaScript expressions that real games put into a Control Variables "Script" operand
/// and that only read the game's own state. This is not a JavaScript engine: it reads numbers,
/// <c>+ - * /</c>, brackets, <c>Math.floor/ceil/round</c>, <c>$gameVariables.value(n)</c>,
/// <c>$gameMap.displayX()/displayY()/width()/height()</c>, <c>$gamePlayer.x/y</c> and
/// <c>$gameParty.gold()</c>. Anything else is refused by the caller, never guessed.
/// </summary>
internal sealed class MzScriptOperand
{
    private readonly string _text;
    private readonly MzBranchFacts _facts;
    private int _pos;

    private MzScriptOperand(string pText, MzBranchFacts pFacts) { _text = pText; _facts = pFacts; }

    public static bool TryEvaluate(string pText, MzBranchFacts pFacts, out int pValue, out string pWhy)
    {
        pValue = 0; pWhy = "";
        try
        {
            var p = new MzScriptOperand(pText ?? "", pFacts);
            var v = p.Sum();
            p.Skip();
            if (p._pos != p._text.Length) { pWhy = "the script \"" + pText + "\" is more than this reader evaluates"; return false; }
            if (double.IsNaN(v) || double.IsInfinity(v)) { pValue = 0; return true; }
            pValue = (int)Math.Floor(Math.Clamp(v, int.MinValue, int.MaxValue));
            return true;
        }
        catch (FormatException)
        {
            pWhy = "the script \"" + pText + "\" is the author's own code, which is not run here";
            return false;
        }
    }

    /// <summary>A script such as <c>[TouchInput.x,TouchInput.y]</c>: each element read as a number.</summary>
    public static bool TryEvaluateList(string pText, MzBranchFacts pFacts, out int[] pValues)
    {
        pValues = Array.Empty<int>();
        var t = (pText ?? "").Trim();
        if (t.Length < 2 || t[0] != '[' || t[^1] != ']') return false;
        var parts = new System.Collections.Generic.List<string>();
        int depth = 0, from = 1;
        for (var i = 1; i < t.Length - 1; i++)
        {
            if (t[i] is '(' or '[') depth++;
            else if (t[i] is ')' or ']') depth--;
            else if (t[i] == ',' && depth == 0) { parts.Add(t[from..i]); from = i + 1; }
        }
        parts.Add(t[from..^1]);
        var list = new int[parts.Count];
        for (var i = 0; i < parts.Count; i++)
            if (!TryEvaluate(parts[i], pFacts, out list[i], out _)) return false;
        pValues = list;
        return true;
    }

    private void Skip() { while (_pos < _text.Length && char.IsWhiteSpace(_text[_pos])) _pos++; }
    private bool Take(string pToken) { Skip(); if (string.CompareOrdinal(_text, _pos, pToken, 0, pToken.Length) == 0) { _pos += pToken.Length; return true; } return false; }

    private double Sum()
    {
        var v = Product();
        while (true)
        {
            if (Take("+")) v += Product();
            else if (Take("-")) v -= Product();
            else return v;
        }
    }

    private double Product()
    {
        var v = Unary();
        while (true)
        {
            if (Take("*")) v *= Unary();
            else if (Take("/")) v /= Unary();
            else if (Take("%")) { var d = Unary(); v = d == 0 ? double.NaN : v % d; }
            else return v;
        }
    }

    private double Unary()
    {
        if (Take("-")) return -Unary();
        if (Take("(")) { var v = Sum(); if (!Take(")")) throw new FormatException(); return v; }
        Skip();
        if (_pos < _text.Length && (char.IsDigit(_text[_pos]) || _text[_pos] == '.'))
        {
            var start = _pos;
            while (_pos < _text.Length && (char.IsDigit(_text[_pos]) || _text[_pos] == '.')) _pos++;
            return double.Parse(_text[start.._pos], CultureInfo.InvariantCulture);
        }
        if (Take("Math.floor(")) return Math.Floor(Close());
        if (Take("Math.ceil(")) return Math.Ceiling(Close());
        if (Take("Math.round(")) return Math.Floor(Close() + 0.5);
        if (Take("TouchInput."))
        {
            var glied = MzPointer.MemberAt(_text, _pos);
            var gelesen = glied == null ? null : _facts.Pointer.Read(glied);
            if (gelesen == null) throw new FormatException();
            _pos += glied!.Length;
            return gelesen.Value;
        }
        if (Take("$gameVariables.value("))
        {
            var id = (int)Close();
            if (Take("[")) { var nr = (int)Sum(); if (!Take("]")) throw new FormatException(); return _facts.ArrayVariables.TryGetValue(id, out var l) && nr >= 0 && nr < l.Length ? l[nr] : 0; }
            return _facts.Variable(id);
        }
        if (Take("$gameMap.displayX()")) return _facts.Rollen.DisplayX(_facts.Player.X);
        if (Take("$gameMap.displayY()")) return _facts.Rollen.DisplayY(_facts.Player.Y);
        if (Take("$gameMap.width()")) return _facts.Rollen.MapWidth;
        if (Take("$gameMap.height()")) return _facts.Rollen.MapHeight;
        if (Take("$gamePlayer.x")) return _facts.Player.X;
        if (Take("$gamePlayer.y")) return _facts.Player.Y;
        if (Take("$gameParty.gold()")) return _facts.Gold;
        throw new FormatException();
    }

    private double Close() { var v = Sum(); if (!Take(")")) throw new FormatException(); return v; }
}
