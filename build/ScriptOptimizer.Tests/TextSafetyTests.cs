using System.Diagnostics;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
public class TextSafetyTests
{
    const string Localized = "\u00E9 \u041F\u0440\u0438\u0432\u0435\u0442 \u4E2D\u6587 \u0645\u0631\u062D\u0628\u0627 \U0001F680 e\u0301";
    string directory = "";

    static string BuildDirectory => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
    static string KeywordTool => Path.Combine(BuildDirectory, "RemoveKeywords.ps1");

    [SetUp]
    public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), "Mother-text-" + Guid.NewGuid() + "-" + Localized);
        Directory.CreateDirectory(directory);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(directory, true);

    [TestCase(false)]
    [TestCase(true)]
    public void ScriptFile_RoundTripsLocalizedTextAndBom(bool bom)
    {
        var path = Path.Combine(directory, "script.cs");
        var encoding = new UTF8Encoding(bom, true);
        var original = encoding.GetPreamble().Concat(encoding.GetBytes(Localized + "\r\n")).ToArray();
        File.WriteAllBytes(path, original);

        var input = ScriptFile.Read(path);
        Assert.That(input.Text, Is.EqualTo(Localized + "\r\n"));
        Assert.That(input.HasBom, Is.EqualTo(bom));
        ScriptFile.Write(path, input.Text, input.HasBom);

        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
    }

    [Test]
    public void ScriptFile_RejectsInvalidUtf8WithoutModifyingInput()
    {
        var path = Path.Combine(directory, "script.cs");
        byte[] bytes = { 0x70, 0x72, 0x69, 0x76, 0x61, 0x74, 0x65, 0x20, 0xE9 };
        File.WriteAllBytes(path, bytes);

        Assert.Throws<DecoderFallbackException>(() => ScriptFile.Read(path));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
    }

    [Test]
    public void ScriptFile_FailedEncodingPreservesDestinationAndCleansTemporaryFile()
    {
        var path = Path.Combine(directory, "script.cs");
        File.WriteAllText(path, Localized, new UTF8Encoding(true, true));
        var original = File.ReadAllBytes(path);

        Assert.Throws<EncoderFallbackException>(() => ScriptFile.Write(path, "\uD800", false));

        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
        Assert.That(Directory.GetFiles(directory), Is.EqualTo(new[] { path }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void KeywordRemoval_PreservesLiteralsCommentsAndUnicodeIdentifiers(bool bom)
    {
        var path = Path.Combine(directory, "[script].cs");
        var protectedText =
            $"string text=\"private readonly public class {Localized}\";\r\n" +
            "string verbatim=@\"readonly \"\"private\"\"\";\r\n" +
            "string escaped=\"private \\\"readonly\\\"\";\r\n" +
            "string interpolation=$\"private {M(\"readonly\", /* } */ @\"private\")} public class\";\r\n" +
            "string interpolatedVerbatim=$@\"readonly {M(\"private\")} {{public class}}\";\r\n" +
            "char quote='\\'';\r\n" +
            "int @private,private\u0301,readonly\u203Fname,private\\u0301;\r\n" +
            "// private readonly public class {\r\n" +
            "#region private readonly\r\n#endregion\r\n" +
            "/* private readonly }}} public class */\r\n";
        var input = "private readonly string field;\r\n" + protectedText +
            "}/* { private readonly */public class Sibling{public class Nested{private int value;}}class Last{";
        var expected = "string field;\r\n" + protectedText +
            "}/* { private readonly */class Sibling{public class Nested{int value;}}class Last{";
        File.WriteAllText(path, input, new UTF8Encoding(bom, true));

        var parsed = ScriptCompilation.Parse(input);
        Assert.That(parsed.GetDiagnostics(), Is.Empty);
        ScriptFile.Write(path, KeywordRewriter.Rewrite(input, parsed), bom);
        Assert.That(ScriptFile.Read(path), Is.EqualTo((expected, bom)));
        var bytes = File.ReadAllBytes(path);
        Assert.That(KeywordRewriter.Rewrite(expected, ScriptCompilation.Parse(expected)), Is.EqualTo(expected));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes), "a second run must not alter text, BOM or line endings");
    }

    [Test]
    public void PowerShellWrapper_UsesSharedKeywordPassWithoutChangingLocalizedText()
    {
        var path = Path.Combine(directory, "script.cs");
        File.WriteAllText(path, $"private string s=\"{Localized} readonly\";", new UTF8Encoding(false, true));

        var result = RunKeywordTool(path);

        Assert.That(result.ExitCode, Is.Zero, result.Output);
        Assert.That(ScriptFile.Read(path).Text, Is.EqualTo($"string s=\"{Localized} readonly\";"));
    }

    [Test]
    public void NewlineRemoval_PreservesLocalizedLiteralValuesAndIdentifierBoundaries()
    {
        var script = $"string s=@\"{Localized}\r\nprivate readonly\";\r\nint\r\n\u53D8\u91CF;\r\nint\r\ne\u0301;\r\nint\r\n\\u0061;\r\n";
        var tree = ScriptCompilation.Parse(script);
        var compact = NewlineStripper.Strip(script, tree);
        var before = tree.GetRoot();
        var after = ScriptCompilation.Parse(compact).GetRoot();

        Assert.That(after.GetDiagnostics(), Is.Empty);
        Assert.That(after.DescendantTokens().Select(t => (t.RawKind, t.Text)),
            Is.EqualTo(before.DescendantTokens().Select(t => (t.RawKind, t.Text))));
        Assert.That(compact, Does.Contain("int \u53D8\u91CF;").And.Contain("int e\u0301;"));
        Assert.That(compact, Does.Contain("int \\u0061;"));
    }

    static (int ExitCode, string Output) RunKeywordTool(string path, string? tool = null)
    {
        if (!OperatingSystem.IsWindows())
            Assert.Ignore("The MSBuild keyword target currently requires Windows PowerShell.");

        var start = new ProcessStartInfo("powershell")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", tool ?? KeywordTool, "-filePath", path })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error);
    }
}
