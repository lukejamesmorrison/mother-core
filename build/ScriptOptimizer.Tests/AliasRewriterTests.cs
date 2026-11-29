using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

[TestFixture]
public class AliasRewriterTests
{
    // Text of the regions reverted when an error involves the named variable.
    static List<string> Regions(string members, string variable)
    {
        var compilation = ScriptTest.Compile(ScriptTest.Script(members));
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

    [Test]
    public void Aliases_CountPublicDeclarationOverheadBeforeOptionalKeywordRemoval()
    {
        var script = ScriptTest.Script("List<int>a=new List<int>();List<int>b;");
        var result = AliasRewriter.Rewrite(script, ScriptTest.Compile(script), ScriptTest.References, TestContext.WriteLine);

        Assert.That(result, Is.Null, "three short sites do not repay the actual public subclass");
    }

    [Test]
    public void Aliases_RevertFactoryAssignmentButKeepProfitableSites()
    {
        var fields = string.Concat(Enumerable.Range(0, 10).Select(i => $"List<string>f{i}=new List<string>();"));
        var script = ScriptTest.Script(fields + "List<string> from=new[]{\"a\"}.ToList();");

        var result = AliasRewriter.Rewrite(script, ScriptTest.Compile(script), ScriptTest.References, TestContext.WriteLine);

        Assert.That(result, Is.Not.Null);
        ScriptTest.Compile(result!.Script);
        Assert.That(result.Script.Length, Is.LessThan(script.Length));
        Assert.That(result.Script, Does.Contain("List<string> from=new[]{\"a\"}.ToList();"));
    }

    [Test]
    public void Aliases_PreserveEscapedIdentifierBoundaries()
    {
        var fields = string.Concat(Enumerable.Range(0, 10).Select(i => $"List<string>\\u0066{i}=new List<string>();"));
        var script = ScriptTest.Script(fields);

        var result = AliasRewriter.Rewrite(script, ScriptTest.Compile(script), ScriptTest.References, TestContext.WriteLine);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Sites, Is.EqualTo(20));
        Assert.That(result.Script, Does.Contain("A \\u00660="));
        ScriptTest.Compile(result.Script);
    }
}
