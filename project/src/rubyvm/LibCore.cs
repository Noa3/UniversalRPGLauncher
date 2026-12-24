using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace UniversalRPG.RubyVm;

public sealed partial class Interp
{
    public RObject? LastMatch;
    private readonly List<RProc> _atExit = new();

    private RClass NewBuiltinClass(string name, RClass? super, bool module = false)
    {
        var c = new RClass(module ? ModuleClass : ClassClass, name, super, module);
        ObjectClass.Consts[name] = c; return c;
    }

    private void Bootstrap()
    {
        BasicObjectClass = new RClass(null, "BasicObject", null);
        ObjectClass = new RClass(null, "Object", BasicObjectClass);
        ModuleClass = new RClass(null, "Module", ObjectClass);
        ClassClass = new RClass(null, "Class", ModuleClass);
        foreach (var c in new[] { BasicObjectClass, ObjectClass, ModuleClass, ClassClass }) { c.Class = ClassClass; ObjectClass.Consts[c.Name!] = c; }
        KernelModule = NewBuiltinClass("Kernel", null, true);
        ObjectClass.Includes.Add(KernelModule);
        ComparableModule = NewBuiltinClass("Comparable", null, true);
        EnumerableModule = NewBuiltinClass("Enumerable", null, true);
        NilClass = NewBuiltinClass("NilClass", ObjectClass); TrueClass = NewBuiltinClass("TrueClass", ObjectClass); FalseClass = NewBuiltinClass("FalseClass", ObjectClass);
        NumericClass = NewBuiltinClass("Numeric", ObjectClass); NumericClass.Includes.Add(ComparableModule);
        IntegerClass = NewBuiltinClass("Integer", NumericClass); FloatClass = NewBuiltinClass("Float", NumericClass);
        ObjectClass.Consts["Fixnum"] = IntegerClass; ObjectClass.Consts["Bignum"] = IntegerClass;
        StringClass = NewBuiltinClass("String", ObjectClass); StringClass.Includes.Add(ComparableModule);
        SymbolClass = NewBuiltinClass("Symbol", ObjectClass); SymbolClass.Includes.Add(ComparableModule);
        ArrayClass = NewBuiltinClass("Array", ObjectClass); ArrayClass.Includes.Add(EnumerableModule);
        HashClass = NewBuiltinClass("Hash", ObjectClass); HashClass.Includes.Add(EnumerableModule);
        RangeClass = NewBuiltinClass("Range", ObjectClass); RangeClass.Includes.Add(EnumerableModule);
        ProcClass = NewBuiltinClass("Proc", ObjectClass); MethodClass = NewBuiltinClass("Method", ObjectClass);
        RegexpClass = NewBuiltinClass("Regexp", ObjectClass); MatchDataClass = NewBuiltinClass("MatchData", ObjectClass);
        TimeClass = NewBuiltinClass("Time", ObjectClass); TimeClass.Includes.Add(ComparableModule);
        StructClass = NewBuiltinClass("Struct", ObjectClass); StructClass.Includes.Add(EnumerableModule);
        MathModule = NewBuiltinClass("Math", null, true);

        ExceptionClass = NewBuiltinClass("Exception", ObjectClass);
        ExceptionClass.Allocator = c => new RObject(c) { Data = new ExcData() };
        RClass E(string n, RClass sup) => NewBuiltinClass(n, sup);
        ScriptErrorClass = E("ScriptError", ExceptionClass); LoadErrorClass = E("LoadError", ScriptErrorClass); NotImplementedErrorClass = E("NotImplementedError", ScriptErrorClass); SyntaxErrorClass = E("SyntaxError", ScriptErrorClass);
        NoMemoryErrorClass = E("NoMemoryError", ExceptionClass); SecurityErrorClass = E("SecurityError", ExceptionClass); SystemExitClass = E("SystemExit", ExceptionClass); InterruptClass = E("Interrupt", ExceptionClass);
        SystemStackErrorClass = E("SystemStackError", ExceptionClass);
        StandardErrorClass = E("StandardError", ExceptionClass);
        ArgumentErrorClass = E("ArgumentError", StandardErrorClass); UncaughtThrowErrorClass = E("UncaughtThrowError", ArgumentErrorClass);
        EncodingErrorClass = E("EncodingError", StandardErrorClass); FiberErrorClass = E("FiberError", StandardErrorClass);
        IOErrorClass = E("IOError", StandardErrorClass); EOFErrorClass = E("EOFError", IOErrorClass);
        IndexErrorClass = E("IndexError", StandardErrorClass); KeyErrorClass = E("KeyError", IndexErrorClass); StopIterationClass = E("StopIteration", IndexErrorClass);
        LocalJumpErrorClass = E("LocalJumpError", StandardErrorClass);
        NameErrorClass = E("NameError", StandardErrorClass); NoMethodErrorClass = E("NoMethodError", NameErrorClass);
        RangeErrorClass = E("RangeError", StandardErrorClass); FloatDomainErrorClass = E("FloatDomainError", RangeErrorClass);
        RegexpErrorClass = E("RegexpError", StandardErrorClass);
        RuntimeErrorClass = E("RuntimeError", StandardErrorClass); FrozenErrorClass = E("FrozenError", RuntimeErrorClass);
        ThreadErrorClass = E("ThreadError", StandardErrorClass); TypeErrorClass = E("TypeError", StandardErrorClass); ZeroDivisionErrorClass = E("ZeroDivisionError", StandardErrorClass);
        E("Errno", StandardErrorClass); // placeholder namespace is replaced below
        var errno = DefineModule("Errno"); ObjectClass.Consts["Errno"] = errno;
        var enoent = DefineClass("ENOENT", StandardErrorClass, errno); enoent.Name = "Errno::ENOENT"; ENOENTClass = enoent;
        var eacces = DefineClass("EACCES", StandardErrorClass, errno); eacces.Name = "Errno::EACCES";

        MainObject = new RObject(ObjectClass);
        var ioCls = DefineClass("IO", ObjectClass); Globals["$stdout"] = new RObject(ioCls) { Data = "stdout" }; Globals["$stderr"] = new RObject(ioCls) { Data = "stderr" }; Globals["$stdin"] = null; Globals["$>"] = Globals["$stdout"];
        ObjectClass.Consts["STDOUT"] = Globals["$stdout"]; ObjectClass.Consts["STDERR"] = Globals["$stderr"];
        Globals["$PROGRAM_NAME"] = new RString("main"); Globals["$0"] = Globals["$PROGRAM_NAME"]; Globals["$,"] = null; Globals["$/"] = new RString("\n"); Globals["$;"] = null;
        ObjectClass.Consts["RUBY_VERSION"] = new RString("1.9.2"); ObjectClass.Consts["RUBY_PLATFORM"] = new RString("i386-mswin32"); ObjectClass.Consts["RUBY_ENGINE"] = new RString("ruby");
        ObjectClass.Consts["ARGV"] = new RArray(); ObjectClass.Consts["ENV"] = new RHash();

        InitKernel(); InitModule(); InitException(); InitProc(); InitComparable();
        InitNumeric(); InitString(); InitRegexp(); InitEnumerable(); InitArray(); InitHash(); InitRange(); InitStruct(); InitTime(); InitMarshal(); InitMisc();
        RClass.Version++; ConstVersion++;
    }

    // ------------------------------------------------------------------ small argument helpers

    public long ToInt(object? v)
    {
        switch (v)
        {
            case long l: return l;
            case double d:
                if (double.IsNaN(d) || double.IsInfinity(d)) throw MakeError(FloatDomainErrorClass, FloatToS(d));
                return (long)d;
            case BigInteger b: throw MakeError(RangeErrorClass, "bignum too big to convert into 'long'");
            case null: throw TypeError("no implicit conversion from nil to integer");
        }
        if (v is RObject && FindMethod(ClassOfForDispatch(v), "to_int") is { } m) return ToInt(m.Call(this, v, Array.Empty<object?>(), null));
        throw TypeError($"no implicit conversion of {ClassOf(v).Name} into Integer");
    }

    public double ToDouble(object? v)
    {
        switch (v)
        {
            case long l: return l;
            case double d: return d;
            case BigInteger b: return (double)b;
            case null: throw TypeError("can't convert nil into Float");
        }
        if (v is RObject && FindMethod(ClassOfForDispatch(v), "to_f") is { } m) return ToDouble(m.Call(this, v, Array.Empty<object?>(), null));
        throw TypeError($"can't convert {ClassOf(v).Name} into Float");
    }

    public RString RStr(object? v)
    {
        if (v is RString s) return s;
        if (v is RObject && FindMethod(ClassOfForDispatch(v), "to_str") is { } m && m.Call(this, v, Array.Empty<object?>(), null) is RString r) return r;
        throw TypeError($"no implicit conversion of {(v == null ? "nil" : ClassOf(v).Name)} into String");
    }

    public string SymOrStr(object? v) => v switch { RSymbol s => s.Name, RString r => r.Value, _ => throw TypeError($"{Inspect(v)} is not a symbol nor a string") };

    public void CheckArgs(object?[] a, int min, int max, string? name = null)
    {
        if (a.Length < min || (max >= 0 && a.Length > max))
            throw ArgError($"wrong number of arguments (given {a.Length}, expected {(max < 0 ? min + "+" : min == max ? min.ToString() : min + ".." + max)})");
    }

    public void CheckFrozen(object? o)
    {
        switch (o)
        {
            case RString s when s.Frozen: case RArray { Frozen: true }: case RHash { Frozen: true }: case RObject { Frozen: true }: throw FrozenError(o);
        }
    }

    public RArray ToAry(object? v)
    {
        if (v is RArray a) return a;
        if (v != null && FindMethod(ClassOfForDispatch(v), "to_ary") is { } m && m.Call(this, v, Array.Empty<object?>(), null) is RArray r) return r;
        throw TypeError($"no implicit conversion of {(v == null ? "nil" : ClassOf(v).Name)} into Array");
    }

    // ------------------------------------------------------------------ Kernel / Object

    private string FormatPuts(object? v, StringBuilder sb)
    {
        if (v is RArray a) { foreach (var x in a.L) FormatPuts(x, sb); return ""; }
        var s = v == null ? "" : ToStr(v);
        sb.Append(s); if (!s.EndsWith("\n")) sb.Append('\n');
        return "";
    }

    private void InitKernel()
    {
        var K = KernelModule; var O = ObjectClass;
        DefPrivate(K, "puts", -1, (it, self, a, b) => { var sb = new StringBuilder(); if (a.Length == 0) sb.Append('\n'); foreach (var x in a) it.FormatPuts(x, sb); it.Output?.Invoke(sb.ToString()); return null; });
        DefPrivate(K, "print", -1, (it, self, a, b) => { var sb = new StringBuilder(); foreach (var x in a) sb.Append(it.ToStr(x)); it.Output?.Invoke(sb.ToString()); return null; });
        DefPrivate(K, "p", -1, (it, self, a, b) => { foreach (var x in a) it.Output?.Invoke(it.Inspect(x) + "\n"); return a.Length == 0 ? null : a.Length == 1 ? a[0] : new RArray(a); });
        Alias(K, "pp", "p");
        DefPrivate(K, "require", 1, (it, self, a, b) => True); DefPrivate(K, "require_relative", 1, (it, self, a, b) => True);
        DefPrivate(K, "load", -1, (it, self, a, b) => throw it.MakeError(it.LoadErrorClass, "cannot load such file -- " + (a.Length > 0 ? it.ToStr(a[0]) : "")));
        DefPrivate(K, "at_exit", 0, (it, self, a, b) => { if (b != null) it._atExit.Add(b); return b; });
        DefPrivate(K, "sleep", -1, (it, self, a, b) => 0L);
        DefPrivate(K, "gets", -1, (it, self, a, b) => null);
        DefPrivate(K, "caller", -1, (it, self, a, b) => new RArray());
        DefPrivate(K, "srand", -1, (it, self, a, b) => { var old = it._seed; it._seed = a.Length > 0 ? it.ToInt(a[0]) : 0; it._rng = new Random((int)it._seed); return old; });
        DefPrivate(K, "rand", -1, (it, self, a, b) => it.RandomValue(a.Length > 0 ? a[0] : null));
        DefPrivate(K, "raise", -1, (it, self, a, b) => throw it.BuildRaise(a));
        Alias(K, "fail", "raise");
        DefPrivate(K, "loop", 0, (it, self, a, b) =>
        {
            if (b == null) return it.MakeEnumerator(self, "loop", a);
            try { while (true) { it.Tick(); it.CallProcFull(b, Array.Empty<object?>(), null); } }
            catch (RubyError e) when (e.Exc.Class.IsSubclassOf(it.StopIterationClass)) { return e.Exc.GetIvar("@result"); }
        });
        DefPrivate(K, "lambda", 0, (it, self, a, b) => { if (b == null) throw it.ArgError("tried to create Proc object without a block"); return new RProc { Node = b.Node, Env = b.Env, Self = b.Self, Native = b.Native, NativeArity = b.NativeArity, IsLambda = true, Tag = b.Tag }; });
        DefPrivate(K, "proc", 0, (it, self, a, b) => b ?? throw it.ArgError("tried to create Proc object without a block"));
        DefPrivate(K, "catch", -1, (it, self, a, b) =>
        {
            var tag = a.Length > 0 ? a[0] : new RObject(it.ObjectClass);
            try { return it.CallProcFull(b!, new[] { tag }, null); }
            catch (ThrowException t) when (ReferenceEquals(t.Tag, tag) || it.Equal(t.Tag, tag)) { return t.Value; }
        });
        DefPrivate(K, "throw", -1, (it, self, a, b) => throw new ThrowException(a[0], a.Length > 1 ? a[1] : null));
        DefPrivate(K, "format", -1, (it, self, a, b) => new RString(it.Format(it.RStr(a[0]).Value, a, 1)));
        Alias(K, "sprintf", "format");
        DefPrivate(K, "printf", -1, (it, self, a, b) => { it.Output?.Invoke(it.Format(it.RStr(a[0]).Value, a, 1)); return null; });
        DefPrivate(K, "putc", 1, (it, self, a, b) => { it.Output?.Invoke(a[0] is long l ? ((char)l).ToString() : it.ToStr(a[0]).Substring(0, 1)); return a[0]; });
        DefPrivate(K, "Integer", -1, (it, self, a, b) => it.KernelInteger(a));
        DefPrivate(K, "Float", -1, (it, self, a, b) => it.KernelFloat(a));
        DefPrivate(K, "String", 1, (it, self, a, b) => a[0] is RString ? a[0] : new RString(it.ToStr(a[0])));
        DefPrivate(K, "Array", 1, (it, self, a, b) => a[0] == null ? new RArray() : a[0] is RArray ? a[0] : a[0] is RHash ? it.SplatToArray(a[0]) : (it.FindMethod(it.ClassOfForDispatch(a[0]), "to_a") is { } m && a[0] is not RString) ? m.Call(it, a[0], Array.Empty<object?>(), null) : new RArray(new[] { a[0] }));
        DefPrivate(K, "eval", -1, (it, self, a, b) => it.Eval(it.RStr(a[0]).Value, "(eval)", self));
        DefPrivate(K, "binding", 0, (it, self, a, b) => throw it.MakeError(it.NotImplementedErrorClass, "binding is not supported"));
        DefPrivate(K, "exit", -1, (it, self, a, b) => throw new RubyError(it.MakeException(it.SystemExitClass, "exit")));
        Alias(K, "exit!", "exit"); Alias(K, "abort", "exit");
        DefPrivate(K, "warn", -1, (it, self, a, b) => null);
        DefPrivate(K, "system", -1, (it, self, a, b) => throw it.MakeError(it.SecurityErrorClass, "system is not available in the sandbox"));
        DefPrivate(K, "`", 1, (it, self, a, b) => throw it.MakeError(it.SecurityErrorClass, "command execution is not available in the sandbox"));
        DefPrivate(K, "open", -1, (it, self, a, b) => throw it.MakeError(it.SecurityErrorClass, "file access is not available in the sandbox"));
        DefPrivate(K, "trap", -1, (it, self, a, b) => null);

        Def(K, "class", 0, (it, self, a, b) => it.ClassOf(self));
        Def(K, "singleton_class", 0, (it, self, a, b) => it.SingletonOf(self));
        Def(K, "frozen?", 0, (it, self, a, b) => Bool(self switch { RString s => s.Frozen, RArray r => r.Frozen, RHash h => h.Frozen, RObject o => o.Frozen, _ => true }));
        Def(K, "freeze", 0, (it, self, a, b) => { switch (self) { case RString s: s.Frozen = true; break; case RArray r: r.Frozen = true; break; case RHash h: h.Frozen = true; break; case RObject o: o.Frozen = true; break; } return self; });
        Def(K, "nil?", 0, (it, self, a, b) => Bool(self == null));
        Def(K, "==", 1, (it, self, a, b) => Bool(ReferenceEquals(self, a[0]) || (self is long l && a[0] is long l2 && l == l2) || (self is bool b1 && a[0] is bool b2 && b1 == b2)));
        Def(K, "!=", 1, (it, self, a, b) => Bool(!it.Equal(self, a[0])));
        Def(K, "!", 0, (it, self, a, b) => Bool(!Truthy(self)));
        Def(K, "equal?", 1, (it, self, a, b) => Bool(ReferenceEquals(self, a[0]) || (self is long l && a[0] is long l2 && l == l2) || (self is bool b1 && a[0] is bool b2 && b1 == b2) || (self == null && a[0] == null) || (self is double d1 && a[0] is double d2 && d1 == d2)));
        Def(K, "eql?", 1, (it, self, a, b) => Bool(it.KeyEql(self, a[0])));
        Def(K, "===", 1, (it, self, a, b) => Bool(it.Equal(self, a[0])));
        Def(K, "=~", 1, (it, self, a, b) => null);
        Def(K, "hash", 0, (it, self, a, b) => (long)it.KeyHash(self));
        Def(K, "object_id", 0, (it, self, a, b) => self is long l ? l * 2 + 1 : self == null ? 8L : self is bool bb ? (bb ? 20L : 0L) : (long)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(self!) * 8);
        Alias(K, "__id__", "object_id");
        Def(K, "itself", 0, (it, self, a, b) => self);
        Def(K, "to_s", 0, (it, self, a, b) => new RString(ReferenceEquals(self, it.MainObject) ? "main" : $"#<{it.ClassOf(self).Name}>"));
        Def(K, "inspect", 0, (it, self, a, b) => new RString(it.DefaultInspect(self)));
        Def(K, "display", 0, (it, self, a, b) => { it.Output?.Invoke(it.ToStr(self)); return null; });
        Def(K, "is_a?", 1, (it, self, a, b) => a[0] is RClass c ? Bool(it.IsKindOf(self, c)) : throw it.TypeError("class or module required"));
        Alias(K, "kind_of?", "is_a?");
        Def(K, "instance_of?", 1, (it, self, a, b) => Bool(ReferenceEquals(it.ClassOf(self), a[0])));
        Def(K, "respond_to?", -1, (it, self, a, b) => Bool(it.RespondTo(self, it.SymOrStr(a[0]), a.Length > 1 && Truthy(a[1]))));
        Def(K, "respond_to_missing?", -1, (it, self, a, b) => False);
        Def(K, "send", -1, (it, self, a, b) => it.Send(self, it.SymOrStr(a[0]), a.Skip(1).ToArray(), b));
        Alias(K, "__send__", "send");
        Def(K, "public_send", -1, (it, self, a, b) => it.SendChecked(self, it.SymOrStr(a[0]), a.Skip(1).ToArray(), b, false, null));
        Def(K, "method", 1, (it, self, a, b) =>
        {
            var name = it.SymOrStr(a[0]); var m = it.FindMethod(it.ClassOfForDispatch(self), name);
            if (m == null) { if (it.RespondTo(self, name)) { m = new NativeMethod(name, -1, (i2, s2, a2, b2) => i2.MethodMissing(s2, name, a2, b2, false, null)); } else throw it.MakeError(it.NameErrorClass, $"undefined method `{name}' for {it.DescribeForError(self)}", RSymbol.Get(name)); }
            return new RObject(it.MethodClass) { Data = (self, m) };
        });
        Def(K, "methods", -1, (it, self, a, b) => { var l = new List<object?>(); var seen = new HashSet<string>(); foreach (var c in it.ClassOfForDispatch(self).Mro()) { if (c == it.ObjectClass || c == it.KernelModule || c == it.BasicObjectClass) break; foreach (var kv in c.Methods) if (kv.Value.Vis != Visibility.Private && !(kv.Value is UndefMarker) && seen.Add(kv.Key)) l.Add(RSymbol.Get(kv.Key)); } return new RArray(l); });
        Alias(K, "public_methods", "methods");
        Def(K, "singleton_methods", -1, (it, self, a, b) => { var l = new List<object?>(); var sc = self is RObject o ? o.Singleton : null; if (sc != null) foreach (var k in sc.Methods.Keys) l.Add(RSymbol.Get(k)); return new RArray(l); });
        Def(K, "instance_variable_get", 1, (it, self, a, b) => it.GetIvar(self, it.SymOrStr(a[0])));
        Def(K, "instance_variable_set", 2, (it, self, a, b) => { it.SetIvar(self, it.SymOrStr(a[0]), a[1]); return a[1]; });
        Def(K, "instance_variable_defined?", 1, (it, self, a, b) => Bool(it.IvarNames(self).Contains(it.SymOrStr(a[0]))));
        Def(K, "instance_variables", 0, (it, self, a, b) => new RArray(it.IvarNames(self).Select(n => (object?)RSymbol.Get(n))));
        Def(K, "remove_instance_variable", 1, (it, self, a, b) => { if (self is RObject o && o.Ivars != null && o.Ivars.Remove(it.SymOrStr(a[0]), out var v)) return v; return null; });
        Def(K, "extend", -1, (it, self, a, b) =>
        {
            var sc = it.SingletonOf(self);
            foreach (var m in a) { var mod = (RClass)m!; if (!sc.Includes.Contains(mod)) sc.Includes.Add(mod); RClass.Version++; var h = it.FindMethod(it.SingletonOf(mod), "extended"); if (h != null && h is not NativeMethod) h.Call(it, mod, new[] { self }, null); }
            return self;
        });
        Def(K, "tap", 0, (it, self, a, b) => { it.CallProcFull(b!, new[] { self }, null); return self; });
        Def(K, "then", 0, (it, self, a, b) => it.CallProcFull(b!, new[] { self }, null));
        Alias(K, "yield_self", "then");
        Def(K, "dup", 0, (it, self, a, b) => it.Dup(self, false));
        Def(K, "clone", -1, (it, self, a, b) => it.Dup(self, !(a.Length > 0 && a[0] is RHash h && h.TryGet(RSymbol.Get("freeze"), out var f) && !Truthy(f))));
        Def(K, "initialize_copy", 1, (it, self, a, b) => self);
        Def(K, "instance_eval", -1, (it, self, a, b) =>
        {
            if (b == null) return it.Eval(it.RStr(a[0]).Value, "(instance_eval)", self);
            return it.CallProcWithSelf(b, self, new[] { self }, self is RClass ? it.SingletonOf(self) : (self is RObject ? it.SingletonOf(self) : null));
        });
        Def(K, "instance_exec", -1, (it, self, a, b) => it.CallProcWithSelf(b!, self, a, self is RObject ? it.SingletonOf(self) : null));
        Def(K, "define_singleton_method", -1, (it, self, a, b) =>
        {
            var name = it.SymOrStr(a[0]); var body = b ?? (a.Length > 1 ? it.ToProc(a[1]) : null);
            it.AddMethod(it.SingletonOf(self), name, new ProcMethod(body!)); return RSymbol.Get(name);
        });
        Def(K, "enum_for", -1, (it, self, a, b) => it.MakeEnumerator(self, a.Length > 0 ? it.SymOrStr(a[0]) : "each", a.Skip(1).ToArray()));
        Alias(K, "to_enum", "enum_for");
        Def(K, "instance_variable_names", 0, (it, self, a, b) => new RArray(it.IvarNames(self).Select(n => (object?)new RString(n))));

        // main object helpers
        var mainS = SingletonOf(MainObject);
        Def(mainS, "to_s", 0, (it, self, a, b) => new RString("main")); Def(mainS, "inspect", 0, (it, self, a, b) => new RString("main"));
        Def(mainS, "include", -1, (it, self, a, b) => it.Send(it.ObjectClass, "include", a));
        Def(mainS, "private", -1, (it, self, a, b) => null); Def(mainS, "public", -1, (it, self, a, b) => null);
        Def(mainS, "define_method", -1, (it, self, a, b) => it.Send(it.ObjectClass, "define_method", a, b));

        // BasicObject
        var B = BasicObjectClass;
        DefPrivate(B, "initialize", -1, (it, self, a, b) => null);
        Def(B, "__send__", -1, (it, self, a, b) => it.Send(self, it.SymOrStr(a[0]), a.Skip(1).ToArray(), b));
        Def(B, "instance_eval", -1, (it, self, a, b) => it.CallProcWithSelf(b!, self, new[] { self }));
        Def(B, "==", 1, (it, self, a, b) => Bool(ReferenceEquals(self, a[0])));
        Def(B, "!", 0, (it, self, a, b) => Bool(!Truthy(self)));
        Def(B, "equal?", 1, (it, self, a, b) => Bool(ReferenceEquals(self, a[0])));
        DefPrivate(B, "method_missing", -1, (it, self, a, b) => throw it.MakeError(it.NoMethodErrorClass, $"undefined method `{(a.Length > 0 ? it.SymOrStr(a[0]) : "?")}' for {it.DescribeForError(self)}"));

        // NilClass / booleans
        Def(NilClass, "to_s", 0, (it, self, a, b) => new RString("")); Def(NilClass, "to_a", 0, (it, self, a, b) => new RArray());
        Def(NilClass, "to_i", 0, (it, self, a, b) => 0L); Def(NilClass, "to_f", 0, (it, self, a, b) => 0.0); Def(NilClass, "to_h", 0, (it, self, a, b) => new RHash());
        Def(NilClass, "inspect", 0, (it, self, a, b) => new RString("nil")); Def(NilClass, "&", 1, (it, self, a, b) => False); Def(NilClass, "|", 1, (it, self, a, b) => Bool(Truthy(a[0])));
        Def(TrueClass, "to_s", 0, (it, self, a, b) => new RString("true")); Def(TrueClass, "inspect", 0, (it, self, a, b) => new RString("true"));
        Def(TrueClass, "&", 1, (it, self, a, b) => Bool(Truthy(a[0]))); Def(TrueClass, "|", 1, (it, self, a, b) => True); Def(TrueClass, "^", 1, (it, self, a, b) => Bool(!Truthy(a[0])));
        Def(FalseClass, "to_s", 0, (it, self, a, b) => new RString("false")); Def(FalseClass, "inspect", 0, (it, self, a, b) => new RString("false"));
        Def(FalseClass, "&", 1, (it, self, a, b) => False); Def(FalseClass, "|", 1, (it, self, a, b) => Bool(Truthy(a[0]))); Def(FalseClass, "^", 1, (it, self, a, b) => Bool(Truthy(a[0])));
        foreach (var c in new[] { NilClass, TrueClass, FalseClass, IntegerClass, FloatClass, SymbolClass }) SingletonOf(c).Methods["new"] = UndefMarker.Instance;
    }

    private long _seed; private Random _rng = new Random(12345);
    public object? RandomValue(object? arg)
    {
        switch (arg)
        {
            case null: return _rng.NextDouble();
            case long l: if (l == 0) return _rng.NextDouble(); return _rng.NextInt64(Math.Abs(l));
            case double d: if (d == 0) return _rng.NextDouble(); return _rng.NextInt64((long)Math.Abs(d));
            case RRange r:
            {
                if (r.Begin is long a && r.End is long b2) { var hi = r.Exclusive ? b2 : b2 + 1; return a + _rng.NextInt64(Math.Max(1, hi - a)); }
                var lo = ToDouble(r.Begin); var up = ToDouble(r.End); return lo + _rng.NextDouble() * (up - lo);
            }
        }
        throw TypeError("bad rand argument");
    }

    private Exception BuildRaise(object?[] a)
    {
        if (a.Length == 0)
        {
            if (CurrentException != null) return new RubyError(CurrentException);
            return MakeError(RuntimeErrorClass, "unhandled exception");
        }
        RObject exc;
        if (a[0] is RString s) exc = MakeException(RuntimeErrorClass, s.Value);
        else if (a[0] is RClass c)
        {
            var args = a.Length > 1 ? new[] { a[1] } : Array.Empty<object?>();
            var r = Send(c, "new", args);
            exc = r as RObject ?? throw TypeError("exception class/object expected");
        }
        else if (a[0] is RObject o && IsKindOf(o, ExceptionClass))
        {
            exc = o;
            if (a.Length > 1) { var r = Send(o, "exception", a[1]); exc = r as RObject ?? o; }
        }
        else if (a[0] is RObject o2 && FindMethod(ClassOfForDispatch(o2), "exception") is { } em) exc = (RObject)em.Call(this, o2, a.Skip(1).ToArray(), null)!;
        else throw TypeError("exception class/object expected");
        if (exc.Data is ExcData d) { d.Line = Line; d.File = File; if (CurrentException != null && d.Cause == null && !ReferenceEquals(CurrentException, exc)) d.Cause = CurrentException; }
        return new RubyError(exc);
    }

    public string DefaultInspect(object? self)
    {
        if (self is RObject o && o is not RClass)
        {
            var sb = new StringBuilder("#<").Append(ClassOf(o).Name).Append(":0x").Append((System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o) * 8L + 0x7f0000000000L).ToString("x16"));
            var first = true;
            if (o.Ivars != null) foreach (var kv in o.Ivars) { sb.Append(first ? " " : ", ").Append(kv.Key).Append('=').Append(Inspect(kv.Value)); first = false; }
            return sb.Append('>').ToString();
        }
        return ToStr(self);
    }

    public object? Dup(object? self, bool keepFrozen)
    {
        switch (self)
        {
            case RString s: return new RString(s.Value) { Binary = s.Binary, Frozen = keepFrozen && s.Frozen };
            case RArray a: return new RArray(new List<object?>(a.L)) { Frozen = keepFrozen && a.Frozen };
            case RHash h: { var d = h.Dup(); d.Frozen = keepFrozen && h.Frozen; return d; }
            case RClass c:
            {
                var n = new RClass(c.IsModule ? ModuleClass : ClassClass, null, c.Super, c.IsModule);
                foreach (var kv in c.Methods) n.Methods[kv.Key] = kv.Value.CloneFor(kv.Key, n, kv.Value.Vis);
                foreach (var kv in c.Consts) n.Consts[kv.Key] = kv.Value;
                n.Includes.AddRange(c.Includes); RClass.Version++; return n;
            }
            case RObject o:
            {
                var n = new RObject(ClassOf(o).IsSingleton ? RealClass(o.Class) : o.Class);
                if (o.Ivars != null) n.Ivars = new Dictionary<string, object?>(o.Ivars);
                n.Data = o.Data switch { StructData sd => new StructData { Values = (object?[])sd.Values.Clone() }, ExcData ed => new ExcData { Message = ed.Message, Backtrace = ed.Backtrace }, ICloneable cl => cl.Clone(), var x => x };
                if (keepFrozen) { n.Frozen = o.Frozen; if (o.Singleton != null) { var sc = SingletonOf(n); foreach (var kv in o.Singleton.Methods) sc.Methods[kv.Key] = kv.Value; sc.Includes.AddRange(o.Singleton.Includes); } }
                var ic = FindMethod(ClassOfForDispatch(n), "initialize_copy");
                if (ic != null && ic is not NativeMethod) ic.Call(this, n, new object?[] { o }, null);
                return n;
            }
        }
        return self;
    }

    private object? KernelInteger(object?[] a)
    {
        var v = a[0]; var exc = !(a.Length > 1 && a[^1] is RHash h && h.TryGet(RSymbol.Get("exception"), out var ex) && !Truthy(ex));
        try
        {
            switch (v)
            {
                case long or BigInteger: return v;
                case double d: if (double.IsNaN(d) || double.IsInfinity(d)) throw MakeError(FloatDomainErrorClass, FloatToS(d)); return (long)Math.Truncate(d);
                case RString s:
                {
                    var t = s.Value.Trim().Replace("_", ""); var radix = a.Length > 1 && a[1] is long rl ? (int)rl : 10;
                    var neg = false; if (t.StartsWith('-')) { neg = true; t = t.Substring(1); } else if (t.StartsWith('+')) t = t.Substring(1);
                    if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) { radix = 16; t = t.Substring(2); }
                    else if (t.StartsWith("0b", StringComparison.OrdinalIgnoreCase)) { radix = 2; t = t.Substring(2); }
                    else if (t.Length > 1 && t[0] == '0' && radix == 10) { radix = 8; t = t.Substring(1); }
                    if (t.Length == 0) throw ArgError($"invalid value for Integer(): {Inspect(s)}");
                    BigInteger acc = 0;
                    foreach (var ch in t) { var dv = char.IsDigit(ch) ? ch - '0' : char.IsLetter(ch) ? char.ToLowerInvariant(ch) - 'a' + 10 : 99; if (dv >= radix) throw ArgError($"invalid value for Integer(): {Inspect(s)}"); acc = acc * radix + dv; }
                    if (neg) acc = -acc; return Normalize(acc);
                }
                case null: throw TypeError("can't convert nil into Integer");
            }
            return Send(v, "to_i");
        }
        catch (RubyError) when (!exc) { return null; }
    }

    private object? KernelFloat(object?[] a)
    {
        var v = a[0]; var exc = !(a.Length > 1 && a[^1] is RHash h && h.TryGet(RSymbol.Get("exception"), out var ex) && !Truthy(ex));
        try
        {
            switch (v)
            {
                case long l: return (double)l;
                case double: return v;
                case BigInteger b: return (double)b;
                case RString s:
                {
                    var t = s.Value.Trim().Replace("_", "");
                    if (double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && t.Length > 0 && !t.EndsWith(".") && !t.StartsWith(".")) return d;
                    throw ArgError($"invalid value for Float(): {Inspect(s)}");
                }
                case null: throw TypeError("can't convert nil into Float");
            }
            return Send(v, "to_f");
        }
        catch (RubyError) when (!exc) { return null; }
    }

    public static object Normalize(BigInteger b) => b >= long.MinValue && b <= long.MaxValue ? (object)(long)b : b;

    // ------------------------------------------------------------------ Module / Class

    private void InitModule()
    {
        var M = ModuleClass; var C = ClassClass;
        Def(M, "name", 0, (it, self, a, b) => ((RClass)self!).Name == null ? null : new RString(((RClass)self!).Name!));
        Def(M, "to_s", 0, (it, self, a, b) => { var c = (RClass)self!; if (c.IsSingleton) return new RString($"#<Class:{it.Inspect(c.Attached)}>"); return new RString(c.Name ?? (c.IsModule ? "#<Module:0x0001>" : "#<Class:0x0001>")); });
        Alias(M, "inspect", "to_s");
        Def(M, "===", 1, (it, self, a, b) => Bool(it.IsKindOf(a[0], (RClass)self!)));
        Def(M, "==", 1, (it, self, a, b) => Bool(ReferenceEquals(self, a[0])));
        Def(M, "<", 1, (it, self, a, b) => { var c = (RClass)self!; var o = (RClass)a[0]!; return ReferenceEquals(c, o) ? False : c.IsSubclassOf(o) ? True : o.IsSubclassOf(c) ? False : null; });
        Def(M, "<=", 1, (it, self, a, b) => { var c = (RClass)self!; var o = (RClass)a[0]!; return c.IsSubclassOf(o) ? True : o.IsSubclassOf(c) ? False : null; });
        Def(M, ">", 1, (it, self, a, b) => { var c = (RClass)self!; var o = (RClass)a[0]!; return ReferenceEquals(c, o) ? False : o.IsSubclassOf(c) ? True : c.IsSubclassOf(o) ? False : null; });
        Def(M, ">=", 1, (it, self, a, b) => { var c = (RClass)self!; var o = (RClass)a[0]!; return o.IsSubclassOf(c) ? True : c.IsSubclassOf(o) ? False : null; });
        Def(M, "<=>", 1, (it, self, a, b) => { if (a[0] is not RClass o) return null; var c = (RClass)self!; return ReferenceEquals(c, o) ? 0L : c.IsSubclassOf(o) ? -1L : o.IsSubclassOf(c) ? 1L : null; });
        Def(M, "ancestors", 0, (it, self, a, b) => new RArray(((RClass)self!).Mro().Where(c => !c.IsSingleton).Select(c => (object?)c)));
        Def(M, "included_modules", 0, (it, self, a, b) => new RArray(((RClass)self!).Mro().Where(c => c.IsModule).Select(c => (object?)c)));
        Def(M, "include?", 1, (it, self, a, b) => Bool(!ReferenceEquals(self, a[0]) && ((RClass)self!).Mro().Contains((RClass)a[0]!)));
        Def(M, "superclass", 0, (it, self, a, b) => { var c = (RClass)self!; var s = c.Super; while (s != null && s.IsSingleton && !c.IsSingleton) s = s.Super; return s; });
        Def(M, "instance_methods", -1, (it, self, a, b) => it.MethodList((RClass)self!, a.Length == 0 || Truthy(a[0]), v => v != Visibility.Private));
        Alias(M, "public_instance_methods", "instance_methods");
        Def(M, "private_instance_methods", -1, (it, self, a, b) => it.MethodList((RClass)self!, a.Length == 0 || Truthy(a[0]), v => v == Visibility.Private));
        Def(M, "method_defined?", -1, (it, self, a, b) => { var m = it.FindMethod((RClass)self!, it.SymOrStr(a[0])); return Bool(m != null && m.Vis != Visibility.Private); });
        Alias(M, "public_method_defined?", "method_defined?");
        Def(M, "private_method_defined?", 1, (it, self, a, b) => { var m = it.FindMethod((RClass)self!, it.SymOrStr(a[0])); return Bool(m != null && m.Vis == Visibility.Private); });
        Def(M, "instance_method", 1, (it, self, a, b) => { var n = it.SymOrStr(a[0]); var m = it.FindMethod((RClass)self!, n) ?? throw it.MakeError(it.NameErrorClass, $"undefined method `{n}' for class '{((RClass)self!).Name}'"); return new RObject(it.MethodClass) { Data = (ValueTuple<object?, RMethod>)((object?)null, m) }; });
        Def(M, "attr_reader", -1, (it, self, a, b) => { foreach (var n in a) it.AddMethod((RClass)self!, it.SymOrStr(n), new AttrReader(it.SymOrStr(n)) { Vis = it.DefaultVisFor(self) }); return new RArray(a.Select(x => (object?)x)); });
        Def(M, "attr_writer", -1, (it, self, a, b) => { foreach (var n in a) it.AddMethod((RClass)self!, it.SymOrStr(n) + "=", new AttrWriter(it.SymOrStr(n)) { Vis = it.DefaultVisFor(self) }); return null; });
        Def(M, "attr_accessor", -1, (it, self, a, b) => { foreach (var n in a) { var s = it.SymOrStr(n); it.AddMethod((RClass)self!, s, new AttrReader(s) { Vis = it.DefaultVisFor(self) }); it.AddMethod((RClass)self!, s + "=", new AttrWriter(s) { Vis = it.DefaultVisFor(self) }); } return null; });
        Alias(M, "attr", "attr_reader");
        Def(M, "include", -1, (it, self, a, b) =>
        {
            var c = (RClass)self!;
            foreach (var m in a)
            {
                if (m is not RClass mod || !mod.IsModule) throw it.TypeError($"wrong argument type {it.ClassOf(m).Name} (expected Module)");
                if (!c.Mro().Contains(mod)) { c.Includes.Add(mod); RClass.Version++; ConstVersion++; }
                var h = it.FindMethod(it.SingletonOf(mod), "included"); if (h != null && h is not NativeMethod) h.Call(it, mod, new object?[] { c }, null);
            }
            return c;
        });
        Def(M, "prepend", -1, (it, self, a, b) => { var c = (RClass)self!; foreach (var m in a) { c.Prepends.Add((RClass)m!); RClass.Version++; var h = it.FindMethod(it.SingletonOf((RClass)m!), "prepended"); if (h != null && h is not NativeMethod) h.Call(it, m, new object?[] { c }, null); } return c; });
        foreach (var hook in new[] { "included", "extended", "prepended", "inherited", "method_added", "const_missing" })
            Def(SingletonOf(M), hook, -1, (it, self, a, b) => null);
        Def(M, "included", 1, (it, self, a, b) => null); Def(M, "extended", 1, (it, self, a, b) => null); Def(M, "prepended", 1, (it, self, a, b) => null);
        Def(M, "inherited", 1, (it, self, a, b) => null); Def(M, "method_added", 1, (it, self, a, b) => null);
        Def(M, "private", -1, (it, self, a, b) => it.SetVis((RClass)self!, a, Visibility.Private));
        Def(M, "public", -1, (it, self, a, b) => it.SetVis((RClass)self!, a, Visibility.Public));
        Def(M, "protected", -1, (it, self, a, b) => it.SetVis((RClass)self!, a, Visibility.Protected));
        Def(M, "private_class_method", -1, (it, self, a, b) => it.SetVis(it.SingletonOf(self), a, Visibility.Private));
        Def(M, "public_class_method", -1, (it, self, a, b) => it.SetVis(it.SingletonOf(self), a, Visibility.Public));
        Def(M, "private_constant", -1, (it, self, a, b) => null);
        Def(M, "module_function", -1, (it, self, a, b) =>
        {
            var c = (RClass)self!;
            foreach (var n in a.SelectMany(x => x is RArray ar ? ar.L : new List<object?> { x })) { var name = it.SymOrStr(n); var m = it.FindMethod(c, name); if (m != null) it.AddMethod(it.SingletonOf(c), name, m.CloneFor(name, it.SingletonOf(c), Visibility.Public)); }
            return null;
        });
        Def(M, "alias_method", 2, (it, self, a, b) => { it.AliasMethod((RClass)self!, it.SymOrStr(a[0]), it.SymOrStr(a[1])); return RSymbol.Get(it.SymOrStr(a[0])); });
        Def(M, "remove_method", -1, (it, self, a, b) => { foreach (var n in a) ((RClass)self!).Methods.Remove(it.SymOrStr(n)); RClass.Version++; return self; });
        Def(M, "undef_method", -1, (it, self, a, b) => { foreach (var n in a) it.UndefMethod((RClass)self!, it.SymOrStr(n)); return self; });
        Def(M, "define_method", -1, (it, self, a, b) =>
        {
            var name = it.SymOrStr(a[0]); var c = (RClass)self!;
            RMethod m;
            var body = b ?? (a.Length > 1 ? a[1] : null);
            if (body is RProc p) m = new ProcMethod(p) { Vis = Visibility.Public };
            else if (body is RObject mo && mo.Data is ValueTuple<object?, RMethod> vt) m = vt.Item2.CloneFor(name, c, Visibility.Public);
            else throw it.ArgError("tried to create Proc object without a block");
            it.AddMethod(c, name, m); it.MethodAdded(c, name); return RSymbol.Get(name);
        });
        Def(M, "const_get", -1, (it, self, a, b) =>
        {
            var c = (RClass)self!; object? cur = c;
            foreach (var part in it.SymOrStr(a[0]).Split("::", StringSplitOptions.RemoveEmptyEntries)) cur = it.LookupConstIn((RClass)cur!, part, true);
            return cur;
        });
        Def(M, "const_set", 2, (it, self, a, b) => { it.SetConst((RClass)self!, it.SymOrStr(a[0]), a[1]); return a[1]; });
        Def(M, "const_defined?", -1, (it, self, a, b) => Bool(((RClass)self!).Mro().Any(k => k.Consts.ContainsKey(it.SymOrStr(a[0]))) || it.ObjectClass.Consts.ContainsKey(it.SymOrStr(a[0]))));
        Def(M, "constants", -1, (it, self, a, b) => new RArray(((RClass)self!).Consts.Keys.Select(k => (object?)RSymbol.Get(k))));
        Def(M, "remove_const", 1, (it, self, a, b) => { ((RClass)self!).Consts.Remove(it.SymOrStr(a[0]), out var v); ConstVersion++; return v; });
        Def(M, "class_variable_get", 1, (it, self, a, b) => { foreach (var k in ((RClass)self!).Mro()) if (k.ClassVars.TryGetValue(it.SymOrStr(a[0]), out var v)) return v; throw it.MakeError(it.NameErrorClass, $"uninitialized class variable {it.SymOrStr(a[0])} in {((RClass)self!).Name}"); });
        Def(M, "class_variable_set", 2, (it, self, a, b) => { ((RClass)self!).ClassVars[it.SymOrStr(a[0])] = a[1]; return a[1]; });
        Def(M, "class_variable_defined?", 1, (it, self, a, b) => Bool(((RClass)self!).Mro().Any(k => k.ClassVars.ContainsKey(it.SymOrStr(a[0])))));
        Def(M, "class_variables", 0, (it, self, a, b) => new RArray(((RClass)self!).Mro().SelectMany(k => k.ClassVars.Keys).Select(k => (object?)RSymbol.Get(k))));
        Def(M, "class_eval", -1, (it, self, a, b) =>
        {
            var c = (RClass)self!;
            if (b == null) return it.Eval(it.RStr(a[0]).Value, "(class_eval)", c);
            return it.CallProcWithSelf(b, c, new object?[] { c }, c);
        });
        Alias(M, "module_eval", "class_eval");
        Def(M, "class_exec", -1, (it, self, a, b) => it.CallProcWithSelf(b!, self, a, (RClass)self!));
        Alias(M, "module_exec", "class_exec");
        Def(M, "instance_methods_list", 0, (it, self, a, b) => null);
        Def(M, "freeze", 0, (it, self, a, b) => self);
        Def(M, "hash", 0, (it, self, a, b) => (long)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(self!));
        Def(M, "module_eval_string", 1, (it, self, a, b) => null);
        DefS(M, "new", -1, (it, self, a, b) =>
        {
            var m = new RClass(it.ModuleClass, null, null, true);
            if (b != null) it.CallProcWithSelf(b, m, new object?[] { m }, m);
            return m;
        });
        Def(C, "new", -1, (it, self, a, b) =>
        {
            var c = (RClass)self!;
            if (c.IsSingleton) throw it.TypeError("can't create instance of singleton class");
            var o = it.Allocate(c);
            var init = it.FindMethod(it.ClassOfForDispatch(o), "initialize");
            if (init != null) init.Call(it, o, a, b);
            return o;
        });
        Def(C, "allocate", 0, (it, self, a, b) => it.Allocate((RClass)self!));
        DefS(C, "new", -1, (it, self, a, b) =>
        {
            var sup = a.Length > 0 ? (RClass)a[0]! : it.ObjectClass;
            var c = new RClass(it.ClassClass, null, sup);
            RClass.Version++;
            it.Inherited(sup, c);
            if (b != null) it.CallProcWithSelf(b, c, new object?[] { c }, c);
            return c;
        });
        Def(C, "class", 0, (it, self, a, b) => ((RClass)self!).IsModule ? it.ModuleClass : it.ClassClass);
        Def(M, "class", 0, (it, self, a, b) => ((RClass)self!).IsModule ? it.ModuleClass : it.ClassClass);
        Def(M, "instance_variable_get", 1, (it, self, a, b) => it.GetIvar(self, it.SymOrStr(a[0])));
    }

    public Visibility DefaultVisFor(object? self) => Visibility.Public;

    public RObject Allocate(RClass c)
    {
        for (var k = c; k != null; k = k.Super) if (k.Allocator != null) return k.Allocator(c);
        return new RObject(c);
    }

    private object? SetVis(RClass c, object?[] a, Visibility v)
    {
        foreach (var n in a.SelectMany(x => x is RArray ar ? ar.L : new List<object?> { x }))
        {
            var name = SymOrStr(n);
            var m = FindMethod(c, name) ?? throw MakeError(NameErrorClass, $"undefined method `{name}' for class '{c.Name}'");
            if (m.Owner == c) m.Vis = v; else c.Methods[name] = m.CloneFor(name, c, v);
        }
        RClass.Version++;
        return a.Length == 1 ? a[0] : a.Length == 0 ? null : new RArray(a);
    }

    private RArray MethodList(RClass c, bool inherit, Func<Visibility, bool> pred)
    {
        var l = new List<object?>(); var seen = new HashSet<string>();
        foreach (var k in c.Mro())
        {
            if (inherit && (k == ObjectClass || k == KernelModule || k == BasicObjectClass) && c != k) break;
            foreach (var kv in k.Methods) if (kv.Value is not UndefMarker && pred(kv.Value.Vis) && seen.Add(kv.Key)) l.Add(RSymbol.Get(kv.Key));
            if (!inherit) break;
        }
        return new RArray(l);
    }

    // ------------------------------------------------------------------ Exception

    private void InitException()
    {
        var E = ExceptionClass;
        DefS(E, "exception", -1, (it, self, a, b) => it.Send(self, "new", a));
        Def(E, "initialize", -1, (it, self, a, b) => { var o = (RObject)self!; ((ExcData)(o.Data ??= new ExcData())).Message = a.Length > 0 ? a[0] : null; return null; });
        Def(E, "exception", -1, (it, self, a, b) => { if (a.Length == 0) return self; var o = (RObject)it.Dup(self, false)!; ((ExcData)o.Data!).Message = a[0]; return o; });
        Def(E, "to_s", 0, (it, self, a, b) => { var d = (ExcData)((RObject)self!).Data!; return d.Message == null ? new RString(it.ClassOf(self).Name ?? "") : d.Message is RString ? d.Message : new RString(it.ToStr(d.Message)); });
        Def(E, "message", 0, (it, self, a, b) => new RString(it.ToStr(it.Send(self, "to_s"))));
        Def(E, "detailed_message", -1, (it, self, a, b) => new RString(it.ToStr(it.Send(self, "message")) + " (" + it.ClassOf(self).Name + ")"));
        Def(E, "full_message", -1, (it, self, a, b) => new RString(it.ToStr(it.Send(self, "message")) + " (" + it.ClassOf(self).Name + ")"));
        Def(E, "inspect", 0, (it, self, a, b) => { var m = it.ToStr(it.Send(self, "to_s")); var n = it.ClassOf(self).Name; return new RString(m.Length == 0 ? n! : $"#<{n}: {m}>"); });
        Def(E, "backtrace", 0, (it, self, a, b) => { var d = (ExcData)((RObject)self!).Data!; return d.Backtrace ?? new RArray(new object?[] { new RString($"{d.File ?? it.File}:{d.Line}:in '<main>'") }); });
        Def(E, "set_backtrace", 1, (it, self, a, b) => { ((ExcData)((RObject)self!).Data!).Backtrace = a[0] as RArray; return a[0]; });
        Def(E, "backtrace_locations", 0, (it, self, a, b) => null);
        Def(E, "cause", 0, (it, self, a, b) => ((ExcData)((RObject)self!).Data!).Cause);
        Def(E, "==", 1, (it, self, a, b) => Bool(ReferenceEquals(self, a[0]) || (a[0] is RObject o && o.Class == ((RObject)self!).Class && it.ToStr(it.Send(self, "message")) == it.ToStr(it.Send(o, "message")))));
        Def(NameErrorClass, "name", 0, (it, self, a, b) => it.GetIvar(self, "@name"));
        Def(NameErrorClass, "receiver", 0, (it, self, a, b) => it.GetIvar(self, "@receiver"));
        Def(StopIterationClass, "result", 0, (it, self, a, b) => it.GetIvar(self, "@result"));
        Def(KeyErrorClass, "key", 0, (it, self, a, b) => it.GetIvar(self, "@key"));
        Def(KeyErrorClass, "receiver", 0, (it, self, a, b) => it.GetIvar(self, "@receiver"));
        Def(SystemExitClass, "status", 0, (it, self, a, b) => 0L);
    }

    // ------------------------------------------------------------------ Proc / Method

    private void InitProc()
    {
        var P = ProcClass;
        DefS(P, "new", -1, (it, self, a, b) => b ?? throw it.ArgError("tried to create Proc object without a block"));
        NativeFn call = (it, self, a, b) => it.CallProcFull((RProc)self!, a, b);
        Def(P, "call", -1, call); Def(P, "()", -1, call); Def(P, "yield", -1, call); Def(P, "[]", -1, call); Def(P, "===", -1, call);
        Def(P, "to_proc", 0, (it, self, a, b) => self);
        Def(P, "lambda?", 0, (it, self, a, b) => Bool(((RProc)self!).IsLambda));
        Def(P, "arity", 0, (it, self, a, b) => (long)((RProc)self!).Arity);
        Def(P, "parameters", 0, (it, self, a, b) => { var p = (RProc)self!; var l = new List<object?>(); if (p.Node != null) { foreach (var x in p.Node.Params.Pre) l.Add(new RArray(new object?[] { RSymbol.Get(p.IsLambda ? "req" : "opt"), RSymbol.Get(x.Name) })); foreach (var x in p.Node.Params.Opt) l.Add(new RArray(new object?[] { RSymbol.Get("opt"), RSymbol.Get(x.Name) })); } return new RArray(l); });
        Def(P, "curry", -1, (it, self, a, b) =>
        {
            var p = (RProc)self!; var n = a.Length > 0 ? (int)it.ToInt(a[0]) : (p.Arity < 0 ? -p.Arity - 1 : p.Arity);
            RProc Make(List<object?> have) => new RProc { IsLambda = true, NativeArity = -1, Native = (i2, s2, a2, b2) => { var all = new List<object?>(have); all.AddRange(a2); return all.Count >= n ? i2.CallProcFull(p, all.ToArray(), null) : Make(all); } };
            return Make(new List<object?>());
        });
        Def(P, ">>", 1, (it, self, a, b) => { var f = (RProc)self!; var g = a[0]; return new RProc { IsLambda = true, NativeArity = -1, Native = (i2, s2, a2, b2) => i2.Send(g, "call", i2.CallProcFull(f, a2, null)) }; });
        Def(P, "<<", 1, (it, self, a, b) => { var f = (RProc)self!; var g = a[0]; return new RProc { IsLambda = true, NativeArity = -1, Native = (i2, s2, a2, b2) => i2.CallProcFull(f, new[] { i2.Send(g, "call", a2) }, null) }; });
        Def(P, "inspect", 0, (it, self, a, b) => new RString(((RProc)self!).IsLambda ? "#<Proc:0x0001 (lambda)>" : "#<Proc:0x0001>"));
        Def(P, "binding", 0, (it, self, a, b) => throw it.MakeError(it.NotImplementedErrorClass, "binding is not supported"));

        var Mt = MethodClass;
        Def(Mt, "call", -1, (it, self, a, b) => { var (r, m) = ((object?, RMethod))((RObject)self!).Data!; return m.Call(it, r, a, b); });
        Alias(Mt, "()", "call"); Alias(Mt, "[]", "call"); Alias(Mt, "===", "call");
        Def(Mt, "to_proc", 0, (it, self, a, b) => { var (r, m) = ((object?, RMethod))((RObject)self!).Data!; return new RProc { IsLambda = true, NativeArity = m.Arity, Native = (i2, s2, a2, b2) => m.Call(i2, r, a2, b2) }; });
        Def(Mt, "arity", 0, (it, self, a, b) => (long)((ValueTuple<object?, RMethod>)((RObject)self!).Data!).Item2.Arity);
        Def(Mt, "name", 0, (it, self, a, b) => RSymbol.Get(((ValueTuple<object?, RMethod>)((RObject)self!).Data!).Item2.Name));
        Def(Mt, "owner", 0, (it, self, a, b) => ((ValueTuple<object?, RMethod>)((RObject)self!).Data!).Item2.Owner);
        Def(Mt, "receiver", 0, (it, self, a, b) => ((ValueTuple<object?, RMethod>)((RObject)self!).Data!).Item1);
        Def(Mt, ">>", 1, (it, self, a, b) => { var f = self; var g = a[0]; return new RProc { IsLambda = true, NativeArity = -1, Native = (i2, s2, a2, b2) => i2.Send(g, "call", i2.Send(f, "call", a2)) }; });
        Def(Mt, "<<", 1, (it, self, a, b) => { var f = self; var g = a[0]; return new RProc { IsLambda = true, NativeArity = -1, Native = (i2, s2, a2, b2) => i2.Send(f, "call", i2.Send(g, "call", a2)) }; });
        Def(Mt, "unbind", 0, (it, self, a, b) => new RObject(it.MethodClass) { Data = ((object?)null, ((ValueTuple<object?, RMethod>)((RObject)self!).Data!).Item2) });
        Def(Mt, "bind", 1, (it, self, a, b) => new RObject(it.MethodClass) { Data = (a[0], ((ValueTuple<object?, RMethod>)((RObject)self!).Data!).Item2) });
        Def(Mt, "source_location", 0, (it, self, a, b) => null);
    }

    // ------------------------------------------------------------------ Comparable

    private int CompareValues(object? a, object? b)
    {
        if (a is long x && b is long y) return x.CompareTo(y);
        var r = Send(a, "<=>", b);
        if (r == null) throw ArgError($"comparison of {ClassOf(a).Name} with {(b == null ? "nil" : b is long or double or RString ? Inspect(b) : ClassOf(b).Name)} failed");
        return r is long l ? Math.Sign(l) : Math.Sign(ToDouble(r));
    }

    private void InitComparable()
    {
        var C = ComparableModule;
        Def(C, "==", 1, (it, self, a, b) => { if (ReferenceEquals(self, a[0])) return True; var r = it.Send(self, "<=>", a[0]); return Bool(r is long l && l == 0); });
        Def(C, "<", 1, (it, self, a, b) => Bool(it.CompareValues(self, a[0]) < 0));
        Def(C, "<=", 1, (it, self, a, b) => Bool(it.CompareValues(self, a[0]) <= 0));
        Def(C, ">", 1, (it, self, a, b) => Bool(it.CompareValues(self, a[0]) > 0));
        Def(C, ">=", 1, (it, self, a, b) => Bool(it.CompareValues(self, a[0]) >= 0));
        Def(C, "between?", 2, (it, self, a, b) => Bool(it.CompareValues(self, a[0]) >= 0 && it.CompareValues(self, a[1]) <= 0));
        Def(C, "clamp", -1, (it, self, a, b) =>
        {
            object? lo, hi; if (a.Length == 1 && a[0] is RRange r) { lo = r.Begin; hi = r.End; } else { lo = a[0]; hi = a[1]; }
            if (lo != null && it.CompareValues(self, lo) < 0) return lo; if (hi != null && it.CompareValues(self, hi) > 0) return hi; return self;
        });
    }

    // ------------------------------------------------------------------ Struct

    private void InitStruct()
    {
        var S = StructClass;
        DefS(S, "new", -1, (it, self, a, b) =>
        {
            var sc = (RClass)self!;
            if (!ReferenceEquals(sc, it.StructClass)) { var o = it.Allocate(sc); var init = it.FindMethod(it.ClassOfForDispatch(o), "initialize"); init!.Call(it, o, a, b); return o; }
            var args = a.ToList(); string? cname = null;
            if (args.Count > 0 && args[0] is RString cn) { cname = cn.Value; args.RemoveAt(0); }
            var kwInit = false;
            if (args.Count > 0 && args[^1] is RHash h) { if (h.TryGet(RSymbol.Get("keyword_init"), out var ki)) kwInit = Truthy(ki); args.RemoveAt(args.Count - 1); }
            var fields = args.Select(x => it.SymOrStr(x)).ToArray();
            var c = new RClass(it.ClassClass, cname == null ? null : "Struct::" + cname, it.StructClass);
            c.Attached = fields; c.Allocator = k => new RObject(k) { Data = new StructData { Values = new object?[fields.Length] } };
            c.SetIvar("@__fields", new RArray(fields.Select(f => (object?)RSymbol.Get(f))));
            if (kwInit) c.SetIvar("@__kw", True);
            for (var i = 0; i < fields.Length; i++)
            {
                var idx = i;
                it.Def(c, fields[i], 0, (i2, s2, a2, b2) => ((StructData)((RObject)s2!).Data!).Values[idx]);
                it.Def(c, fields[i] + "=", 1, (i2, s2, a2, b2) => { i2.CheckFrozen(s2); ((StructData)((RObject)s2!).Data!).Values[idx] = a2[0]; return a2[0]; });
            }
            RClass.Version++;
            it.DefS(c, "members", 0, (i2, s2, a2, b2) => new RArray(fields.Select(f => (object?)RSymbol.Get(f))));
            it.DefS(c, "[]", -1, (i2, s2, a2, b2) => i2.Send(s2, "new", a2));
            if (b != null) it.CallProcWithSelf(b, c, new object?[] { c }, c);
            return c;
        });
        Def(S, "initialize", -1, (it, self, a, b) =>
        {
            var o = (RObject)self!; var sd = (StructData)o.Data!; var cls = it.RealClass(o.Class); 
            RClass k = cls; while (k != null && k.Attached is not string[]) k = k.Super!;
            var fields = (string[])k.Attached!;
            if (a.Length > fields.Length) throw it.ArgError("struct size differs");
            if (Truthy(k.GetIvar("@__kw")) || (a.Length == 1 && a[0] is RHash kh && false))
            {
                if (a.Length == 1 && a[0] is RHash h) foreach (var p in h.Pairs()) { var ix = Array.IndexOf(fields, it.SymOrStr(p.Key)); if (ix < 0) throw it.ArgError("unknown keywords: " + it.SymOrStr(p.Key)); sd.Values[ix] = p.Value; }
                return null;
            }
            for (var i = 0; i < a.Length; i++) sd.Values[i] = a[i];
            return null;
        });
        string[] FieldsOf(RObject o) { RClass k = o.Class; while (k != null && k.Attached is not string[]) k = k.Super!; return (string[])k.Attached!; }
        Def(S, "to_a", 0, (it, self, a, b) => new RArray(((StructData)((RObject)self!).Data!).Values));
        Alias(S, "values", "to_a"); Alias(S, "deconstruct", "to_a");
        Def(S, "members", 0, (it, self, a, b) => new RArray(FieldsOf((RObject)self!).Select(f => (object?)RSymbol.Get(f))));
        Def(S, "to_h", 0, (it, self, a, b) => { var h = new RHash(); var f = FieldsOf((RObject)self!); var v = ((StructData)((RObject)self!).Data!).Values; for (var i = 0; i < f.Length; i++) h.Set(RSymbol.Get(f[i]), v[i]); return h; });
        Def(S, "[]", 1, (it, self, a, b) => { var o = (RObject)self!; var v = ((StructData)o.Data!).Values; if (a[0] is long l) return v[l < 0 ? l + v.Length : l]; var ix = Array.IndexOf(FieldsOf(o), it.SymOrStr(a[0])); if (ix < 0) throw it.MakeError(it.NameErrorClass, $"no member '{it.SymOrStr(a[0])}' in struct"); return v[ix]; });
        Def(S, "[]=", 2, (it, self, a, b) => { var o = (RObject)self!; it.CheckFrozen(o); var v = ((StructData)o.Data!).Values; var ix = a[0] is long l ? (int)(l < 0 ? l + v.Length : l) : Array.IndexOf(FieldsOf(o), it.SymOrStr(a[0])); if (ix < 0) throw it.MakeError(it.NameErrorClass, "no member"); v[ix] = a[1]; return a[1]; });
        Def(S, "each", 0, (it, self, a, b) => { foreach (var x in ((StructData)((RObject)self!).Data!).Values) it.CallProcFull(b!, new[] { x }, null); return self; });
        Def(S, "each_pair", 0, (it, self, a, b) => { var f = FieldsOf((RObject)self!); var v = ((StructData)((RObject)self!).Data!).Values; for (var i = 0; i < f.Length; i++) it.CallProcFull(b!, new object?[] { RSymbol.Get(f[i]), v[i] }, null); return self; });
        Def(S, "==", 1, (it, self, a, b) =>
        {
            if (!(a[0] is RObject o2 && o2.Data is StructData s2 && ReferenceEquals(o2.Class, ((RObject)self!).Class))) return False;
            var s1 = (StructData)((RObject)self!).Data!; for (var i = 0; i < s1.Values.Length; i++) if (!it.Equal(s1.Values[i], s2.Values[i])) return False; return True;
        });
        Def(S, "to_s", 0, (it, self, a, b) => { var o = (RObject)self!; var f = FieldsOf(o); var v = ((StructData)o.Data!).Values; return new RString($"#<struct {(it.ClassOf(o).Name is { } n ? n + " " : "")}{string.Join(", ", f.Select((x, i) => x + "=" + it.Inspect(v[i])))}>"); });
        Alias(S, "inspect", "to_s");
        Def(S, "eql?", 1, (it, self, a, b) => Bool(it.KeyEql(self, a[0])));
        Def(S, "hash", 0, (it, self, a, b) => (long)it.KeyHash(self));
        Def(S, "dig", -1, (it, self, a, b) => { var v = it.Send(self, "[]", a[0]); return a.Length == 1 || v == null ? v : it.Send(v, "dig", a.Skip(1).ToArray()); });
        Def(S, "size", 0, (it, self, a, b) => (long)((StructData)((RObject)self!).Data!).Values.Length);
        Alias(S, "length", "size");
    }
}
