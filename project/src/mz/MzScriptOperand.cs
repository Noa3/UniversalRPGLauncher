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
        if (Take("$gameVariables.value(")) { var id = (int)Close(); return _facts.Variable(id); }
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
