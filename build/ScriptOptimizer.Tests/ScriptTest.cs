using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

static class ScriptTest
{
    public static byte[] GameStubImage { get; private set; } = Array.Empty<byte>();
    public static readonly List<MetadataReference> References = CreateReferences();

    public static string Script(string members, string types = "") =>
        $"public Program(){{}}{members}}}{types}class Z{{";

    public static ScriptCompilation Compile(string script)
    {
        var compilation = ScriptCompilation.Create(script, References);
        Assert.That(compilation.Errors(), Is.Empty, string.Join("\n", compilation.Errors().Select(ScriptCompilation.Describe)));
        return compilation;
    }

    static List<MetadataReference> CreateReferences()
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();
        // Emit a minimal game assembly so tests validate the entire compilation, including the wrapper.
        var namespaces = CSharpSyntaxTree.ParseText(ScriptCompilation.Usings).GetRoot()
            .DescendantNodes().OfType<UsingDirectiveSyntax>().Select(u => u.Name!.ToString())
            .Where(name => !name.StartsWith("System", StringComparison.Ordinal));
        var source = string.Concat(namespaces.Select(name => $"namespace {name}{{public class Placeholder{{}}}}")) +
            "namespace Sandbox.ModAPI.Ingame{public class MyGridProgram{public void Echo(string text){}}}";
        var stub = CSharpCompilation.Create("GameStubs", new[] { CSharpSyntaxTree.ParseText(source) },
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = stub.Emit(stream);
        if (!result.Success)
            throw new InvalidOperationException(string.Join("\n", result.Diagnostics));
        GameStubImage = stream.ToArray();
        references.Add(MetadataReference.CreateFromImage(GameStubImage));
        return references;
    }
}
