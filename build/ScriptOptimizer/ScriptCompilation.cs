using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Compiles a packaged programmable block script the way the game does: the script is the body of
// Program, followed by the "}" that closes it, followed by the top-level types. The packager omits the
// closing "}" of the last type, so the suffix supplies it, and also closes the namespace.
sealed class ScriptCompilation
{
    public const string Usings =
        "using System;using System.Collections;using System.Collections.Generic;using System.Linq;using System.Text;" +
        "using System.Collections.Immutable;using Sandbox.Game.EntityComponents;using Sandbox.ModAPI.Ingame;using Sandbox.ModAPI.Interfaces;" +
        "using SpaceEngineers.Game.ModAPI.Ingame;using VRage;using VRage.Collections;using VRage.Game;using VRage.Game.Components;" +
        "using VRage.Game.GUI.TextPanel;using VRage.Game.ModAPI.Ingame;using VRage.Game.ModAPI.Ingame.Utilities;" +
        "using VRage.Game.ObjectBuilders.Definitions;using VRage.ObjectBuilders;using VRageMath;";

    public const string Prefix = Usings + "namespace IngameScript{public class Program:MyGridProgram{";
    public const string Suffix = "}}";

    static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.CSharp6);

    public SyntaxTree Tree { get; }
    public CSharpCompilation Compilation { get; }
    public SyntaxNode Root { get; }
    public SemanticModel Model { get; }

    ScriptCompilation(SyntaxTree tree, CSharpCompilation compilation)
    {
        Tree = tree;
        Compilation = compilation;
        Root = tree.GetRoot();
        Model = compilation.GetSemanticModel(tree);
    }

    public static SyntaxTree Parse(string script) => CSharpSyntaxTree.ParseText(Prefix + script + Suffix, ParseOptions);

    // The wrapper's Program, not a user-declared type that happens to have the same name.
    public static int? TopLevelInsertionPoint(SyntaxNode root, int scriptLength)
    {
        var program = root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .First(c => c.SpanStart < Prefix.Length && c.Identifier.ValueText == "Program");
        var end = program.CloseBraceToken.Span.End;
        return !program.CloseBraceToken.IsMissing && end <= Prefix.Length + scriptLength ? end : null;
    }

    public static ScriptCompilation Create(string script, IEnumerable<MetadataReference> references)
    {
        var tree = Parse(script);
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true);
        return new ScriptCompilation(tree, CSharpCompilation.Create("script", new[] { tree }, references, options));
    }

    public List<Diagnostic> Errors() =>
        Compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();

    // Not in the canonical "error CSxxxx" format, which MSBuild would treat as a failure of the Exec task.
    public static string Describe(Diagnostic d) =>
        $"{d.Id} at line {d.Location.GetLineSpan().StartLinePosition.Line + 1}: {d.GetMessage()}";
}
