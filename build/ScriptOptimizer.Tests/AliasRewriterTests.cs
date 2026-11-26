using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

[TestFixture]
public class AliasRewriterTests
{
    static readonly List<MetadataReference> References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
        .ToList();

    // Text of the regions reverted when an error involves the named variable.
    static List<string> Regions(string members, string variable)
    {
        var compilation = ScriptCompilation.Create($"public Program(){{}}{members}}}class Z{{", References);
        var model = compilation.Compilation.GetSemanticModel(compilation.Tree);
        var declarator = compilation.Tree.GetRoot().DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(v => v.Identifier.Text == variable);
        var text = compilation.Tree.GetText();
        return AliasRewriter.DeclarationRegions(model.GetDeclaredSymbol(declarator)!).Select(s => text.ToString(s)).ToList();
    }

    [Test]
    public void ExplicitlyTypedVariable_RevertsOnlyItsType()
    {
        Assert.That(Regions("List<string>a=new List<string>();", "a"), Is.EqualTo(new[] { "List<string>" }));
    }

    [Test]
    public void VarVariable_RevertsWholeDeclaration()
    {
        Assert.That(Regions("void M(){var a=new List<string>();}", "a"), Is.EqualTo(new[] { "var a=new List<string>()" }));
    }
}
