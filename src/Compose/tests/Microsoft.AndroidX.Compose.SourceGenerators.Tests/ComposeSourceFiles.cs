using System;
using System.IO;

namespace AndroidX.Compose.SourceGenerators.Tests;

internal static class ComposeSourceFiles
{
    public static string Get(string file) =>
        Path.Combine(AppContext.BaseDirectory, "SourceFiles", "Microsoft.AndroidX.Compose", file);
}
