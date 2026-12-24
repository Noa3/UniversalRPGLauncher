using System;
using System.Threading;
using System.Runtime.ExceptionServices;

namespace UniversalRPG.RubyVm;

/// <summary>
/// Ruby's Fiber (RGSS3's Game_Interpreter runs every event as one). Each fiber gets a thread of
/// its own, but only one thread ever runs: resume and Fiber.yield hand control over strictly, so
/// the interpreter's state is never touched by two threads at the same time.
/// </summary>
public sealed partial class Interp
{
    private const int FiberStackBytes = 64 * 1024 * 1024;

    private sealed class FiberData
    {
        public RProc? Block;
        public Thread? Thread;
        public readonly SemaphoreSlim ResumeSem = new(0), YieldSem = new(0);
        public object?[] Transfer = Array.Empty<object?>();
        public bool Started, Finished, Running;
        public Exception? Error;
    }

    private FiberData? _curFiber;

    private void InitFiber()
    {
        var F = NewBuiltinClass("Fiber", ObjectClass);
        F.Allocator = c => new RObject(c) { Data = new FiberData() };
        Def(F, "initialize", -1, (it, self, a, b) =>
        {
            if (b == null) throw it.ArgError("tried to create Proc object without a block");
            ((FiberData)((RObject)self!).Data!).Block = b;
            return null;
        });
        Def(F, "resume", -1, (it, self, a, b) => it.ResumeFiber((FiberData)((RObject)self!).Data!, a));
        Def(F, "alive?", 0, (it, self, a, b) => Bool(!((FiberData)((RObject)self!).Data!).Finished));
        DefS(F, "yield", -1, (it, self, a, b) => it.YieldFiber(a));
    }

    private static object? FiberValue(object?[] pValues)
        => pValues.Length == 0 ? null : pValues.Length == 1 ? pValues[0] : new RArray(pValues);

    private object? ResumeFiber(FiberData pFiber, object?[] pArgs)
    {
        if (pFiber.Finished) throw MakeError(FiberErrorClass, "attempt to resume a terminated fiber");
        if (pFiber.Running) throw MakeError(FiberErrorClass, "attempt to resume a resumed fiber (double resume)");
        var depth = _depth; var file = File; var line = Line; var exc = CurrentException; var previous = _curFiber;
        _curFiber = pFiber; pFiber.Running = true; pFiber.Transfer = pArgs;
        if (!pFiber.Started)
        {
            pFiber.Started = true;
            pFiber.Thread = new Thread(() => FiberMain(pFiber), FiberStackBytes) { IsBackground = true, Name = "ruby-fiber" };
            pFiber.Thread.Start();
        }
        else pFiber.ResumeSem.Release();
        try { pFiber.YieldSem.Wait(Cancellation); }
        finally { _curFiber = previous; pFiber.Running = false; _depth = depth; File = file; Line = line; CurrentException = exc; }
        if (pFiber.Error != null)
        {
            var error = pFiber.Error; pFiber.Error = null;
            ExceptionDispatchInfo.Capture(error).Throw();
        }
        return FiberValue(pFiber.Transfer);
    }

    private void FiberMain(FiberData pFiber)
    {
        Current = this;
        try
        {
            _depth = 0;
            var result = CallProcFull(pFiber.Block!, pFiber.Transfer, null);
            pFiber.Transfer = new[] { result };
        }
        catch (Exception e) { pFiber.Error = e; }
        finally
        {
            Signal = Sig.None;
            pFiber.Finished = true;
            pFiber.YieldSem.Release();
        }
    }

    private object? YieldFiber(object?[] pArgs)
    {
        var fiber = _curFiber ?? throw MakeError(FiberErrorClass, "can't yield from root fiber");
        var depth = _depth; var file = File; var line = Line; var exc = CurrentException;
        fiber.Transfer = pArgs;
        fiber.YieldSem.Release();
        fiber.ResumeSem.Wait(Cancellation);
        _depth = depth; File = file; Line = line; CurrentException = exc;
        return FiberValue(fiber.Transfer);
    }
}
