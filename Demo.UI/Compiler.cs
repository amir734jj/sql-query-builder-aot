// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Demo.UI;

using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <summary>Compiles and runs a C# program in the browser.</summary>
public static class Compiler
{
    private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(LoadReferences);
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>Compiles a program and returns its console output or diagnostics.</summary>
    /// <param name="source">The complete C# program.</param>
    /// <returns>The console output or compiler diagnostics.</returns>
    public static async Task<string> Run(string source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return "Enter a C# program to run.";
        }

        await Gate.WaitAsync();
        try
        {
            var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest), path: "Program.cs");
            var compilation = CSharpCompilation.Create(
                $"Playground_{Guid.NewGuid():N}",
                [tree],
                References.Value,
                new CSharpCompilationOptions(OutputKind.ConsoleApplication));

            using var assemblyStream = new MemoryStream();
            var result = compilation.Emit(assemblyStream);
            if (!result.Success)
            {
                return string.Join(Environment.NewLine, result.Diagnostics
                    .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                    .Select(diagnostic => diagnostic.ToString()));
            }

            var output = new StringWriter();
            var originalOut = Console.Out;
            var originalError = Console.Error;
            try
            {
                Console.SetOut(output);
                Console.SetError(output);
                var assembly = Assembly.Load(assemblyStream.ToArray());
                var entryPoint = assembly.EntryPoint ?? throw new InvalidOperationException("The compiled program has no entry point.");
                if (entryPoint.Name == "<Main>")
                {
                    // The compiler's synchronous async-Main wrapper uses a runtime helper unavailable in WebAssembly.
                    entryPoint = entryPoint.DeclaringType!.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                        .Single(method => (method.Name == "Main" || method.Name == "<Main>$") && typeof(Task).IsAssignableFrom(method.ReturnType));
                }

                var arguments = entryPoint.GetParameters().Length == 0 ? null : new object[] { Array.Empty<string>() };
                var returnValue = entryPoint.Invoke(null, arguments);
                if (returnValue is Task task)
                {
                    await task;
                }

                return output.ToString();
            }
            catch (Exception exception)
            {
                var error = exception is TargetInvocationException { InnerException: not null } invocation
                    ? invocation.InnerException
                    : exception;
                return output + Environment.NewLine + error;
            }
            finally
            {
                Console.SetOut(originalOut);
                Console.SetError(originalError);
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    private static IReadOnlyList<MetadataReference> LoadReferences()
    {
        var assembly = typeof(Compiler).Assembly;
        var references = new List<MetadataReference>();
        foreach (var name in assembly.GetManifestResourceNames().Where(name => name.StartsWith("CompilerReference.", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"Compiler reference '{name}' could not be loaded.");
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            references.Add(MetadataReference.CreateFromImage(buffer.ToArray(), filePath: name["CompilerReference.".Length..]));
        }

        if (references.Count == 0)
        {
            throw new InvalidOperationException("No C# compiler references were embedded in the application.");
        }

        return references;
    }
}
