using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

[TestFixture]
public class ScriptPipelineTests
{
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void Pipeline_RespectsSwitchesAndValidatesEveryAcceptedPass(bool optimize, bool keywords)
    {
        var fields = string.Concat(Enumerable.Range(0, 10).Select(i => $"private List<string>f{i}=new List<string>();"));
        var calls = string.Concat(Enumerable.Range(0, 10).Select(i => $"bool M{i}(string s){{return string.IsNullOrEmpty(s);}}"));
        var script = ScriptTest.Script(fields + calls + "\r\n", "public class Item{public int P{get;private set;}void M(){string value=\"localized\";}}\r\n");

        var result = ScriptPipeline.Run(script, ScriptTest.References, optimize, keywords, TestContext.WriteLine);

        Assert.That(result.ValidInput, Is.True);
        ScriptTest.Compile(result.Script);
        Assert.That(result.Passes.Count, Is.EqualTo((optimize ? 5 : 0) + (keywords ? 1 : 0)));
        Assert.That(result.Passes.All(p => p.After <= p.Before), Is.True);
        Assert.That(result.Script.Contains("private List<string>"), Is.EqualTo(!optimize && !keywords));
        Assert.That(result.Script.Contains("public class Item"), Is.EqualTo(!keywords));
        if (optimize || keywords)
            Assert.That(result.Script.Length, Is.LessThan(script.Length));
        else
            Assert.That(result.Script, Is.EqualTo(script));
    }

    [Test]
    public void Pipeline_RejectsInvalidInputAndReportsDiagnostics()
    {
        var script = ScriptTest.Script("MissingType field;");
        var messages = new List<string>();
        var result = ScriptPipeline.Run(script, ScriptTest.References, true, true, messages.Add);

        Assert.That(result.ValidInput, Is.False);
        Assert.That(result.Script, Is.EqualTo(script));
        Assert.That(messages, Has.Some.Contains("input rejected"));
    }

    [Test]
    public void Pipeline_RejectsBrokenAccessPassWithoutDiscardingEarlierPasses()
    {
        var script = ScriptTest.Script("void M(){string s=\"value\";}",
            "interface I{void Contract();}class Base{public void Contract(){}}class Derived:Base,I{}");
        var messages = new List<string>();

        var result = ScriptPipeline.Run(script, ScriptTest.References, true, false, messages.Add);

        Assert.That(result.ValidInput, Is.True);
        Assert.That(result.Script, Does.Contain("var s=").And.Contain("public void Contract()"));
        Assert.That(messages, Has.Some.Contains("skipped public narrowing"));
        ScriptTest.Compile(result.Script);
    }

    [Test]
    public void KeywordOnly_HandlesTypeModifierOrderCommentsAndLiteralBraces()
    {
        var script = ScriptTest.Script("private string text=\"} public readonly private class\";",
            "static /* } */ public class Sibling{public class Nested{private int x;}}\r\n");

        var result = ScriptPipeline.Run(script, null, false, true, TestContext.WriteLine);

        Assert.That(result.ValidInput, Is.True);
        Assert.That(result.Script, Does.Contain("static /* } */ class Sibling").And.Contain("public class Nested"));
        Assert.That(result.Script, Does.Contain("\"} public readonly private class\""));
        ScriptTest.Compile(result.Script);
    }

    [Test]
    public void VarPass_PreservesConversionsContractsAndMultipleDeclarators()
    {
        var script = ScriptTest.Script("void M(){string s=\"v\";List<string>\\u0066=new List<string>();object o=\"v\";string a=\"a\",b=\"b\";const string c=\"c\";}");
        var compilation = ScriptTest.Compile(script);

        var edits = VarRewriter.FindEdits(compilation);
        var rewritten = ScriptEdits.Apply(script, edits.Select(span => ScriptEdits.Replace(script, span, "var")));

        Assert.That(rewritten, Does.Contain("var s=").And.Contain("object o=").And.Contain("string a=").And.Contain("const string c="));
        Assert.That(rewritten, Does.Contain("var \\u0066="));
        ScriptTest.Compile(rewritten);
    }

    [Test]
    public void AccessPass_PreservesExternalUsesAndInterfaceContracts()
    {
        var script = ScriptTest.Script("void M(){new Item().External();}",
            "interface I{void Contract();}class Item:I{public void Contract(){}public void External(){}public void Local(){}public int P{get;private set;}}");
        var compilation = ScriptTest.Compile(script);

        var rewritten = ScriptEdits.Apply(script, AccessNarrower.FindEdits(script, compilation));

        Assert.That(rewritten, Does.Contain("public void Contract").And.Contain("public void External"));
        Assert.That(rewritten, Does.Contain("void Local(){}").And.Not.Contain("public void Local"));
        Assert.That(rewritten, Does.Contain("int P{get;set;}").And.Not.Contain("private set;"));
        ScriptTest.Compile(rewritten);
    }
}
