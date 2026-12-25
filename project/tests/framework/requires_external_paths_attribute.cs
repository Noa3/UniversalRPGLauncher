using System;

namespace UniversalRPG.Tests.Framework;

/// <summary>
/// Marks a suite that reads files which only exist on the author's machine (for example
/// finished commercial RPG Maker games that cannot be redistributed).
/// </summary>
/// <remarks>
/// When any listed path is missing, the runner does not run the suite and prints a named
/// SKIPPED line with the missing path. A skip is reported, never silent, and a machine that
/// has the games runs the suite exactly as before.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class RequiresExternalPathsAttribute : Attribute
{
    public string[] Paths { get; }

    public RequiresExternalPathsAttribute(params string[] pPaths)
    {
        Paths = pPaths;
    }
}
