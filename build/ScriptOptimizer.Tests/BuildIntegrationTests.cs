using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NUnit.Framework;

[TestFixture]
public class BuildIntegrationTests
{
    const string Script = "public Program(){}private readonly string text=\"\u4E2D\u6587 \u041F\u0440\u0438\u0432\u0435\u0442 \U0001F680\";void M(){string local=\"hello\";}\r\n}class Last{";
    string directory = "";
    string project = "";
    string packed = "";
    string published = "";

    [SetUp]
    public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), "Mother-build-\u4E2D\u6587-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        project = Path.Combine(directory, "Host.proj");
        packed = Path.Combine(directory, "script.cs");
        published = Path.Combine(directory, "published.cs");
        var source = Path.Combine(directory, "original.cs");
        File.WriteAllText(source, Script, new UTF8Encoding(true, true));
        var references = ScriptTest.References.Where(r => File.Exists(r.Display)).Select(r => r.Display!).ToList();
        var stub = Path.Combine(directory, "GameStubs.dll");
        File.WriteAllBytes(stub, ScriptTest.GameStubImage);
        references.Add(stub);
        var targets = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "MotherCore.targets"));
        var document = new XDocument(new XElement("Project",
            new XElement("PropertyGroup",
                new XElement("MotherCoreScriptPath", packed),
                new XElement("IntermediateOutputPath", Path.Combine(directory, "obj"))),
            new XElement("ItemGroup", references.Select(path =>
                new XElement("ReferencePath", new XAttribute("Include", path))),
                new XElement("ReferencePath", new XAttribute("Include", Path.Combine(directory, "missing.dll")),
                    new XAttribute("Condition", "'$(MissingReference)' == 'true'"))),
            new XElement("Target", new XAttribute("Name", "MdkPack"),
                new XElement("MakeDir", new XAttribute("Directories", "$(IntermediateOutputPath)")),
                new XElement("Copy", new XAttribute("SourceFiles", source), new XAttribute("DestinationFiles", packed))),
            new XElement("Import", new XAttribute("Project", targets)),
            new XElement("Target", new XAttribute("Name", "MinifyScriptFile"), new XAttribute("AfterTargets", "MdkPack"),
                new XElement("Copy", new XAttribute("SourceFiles", packed), new XAttribute("DestinationFiles", published)))));
        document.Save(project);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(directory, true);

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void Targets_RunOnceRespectSwitchesAndPublishValidatedUtf8(bool optimize, bool keywords)
    {
        var result = Build(optimize, keywords);

        Assert.That(result.ExitCode, Is.Zero, result.Output);
        var input = ScriptFile.Read(published);
        Assert.That(input.HasBom, Is.True);
        Assert.That(input.Text, Does.Contain("\u4E2D\u6587 \u041F\u0440\u0438\u0432\u0435\u0442 \U0001F680"));
        Assert.That(input.Text.Contains("private readonly string"), Is.EqualTo(!keywords));
        Assert.That(input.Text.Contains("var local="), Is.EqualTo(optimize));
        Assert.That(Regex.Matches(result.Output, @"ScriptOptimizer: \d+ -> \d+ characters").Count,
            Is.EqualTo(optimize || keywords ? 1 : 0), result.Output);
        Assert.That(File.ReadAllBytes(published), Is.EqualTo(File.ReadAllBytes(packed)));
        ScriptTest.Compile(input.Text);
    }

    [Test]
    public void MissingReference_IsReportedAndOriginalScriptIsPublishedUnchanged()
    {
        var result = Build(true, true, "-p:MissingReference=true");

        Assert.That(result.ExitCode, Is.Zero, "the host build deliberately warns and continues");
        Assert.That(result.Output, Does.Contain("missing.dll").And.Contain("warning MSB3073"));
        Assert.That(ScriptFile.Read(published), Is.EqualTo((Script, true)));
    }

    static async Task<string> ReadOutput(Process process)
    {
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await Task.WhenAll(output, error);
        return output.Result + error.Result;
    }

    (int ExitCode, string Output) Build(bool optimize, bool keywords, params string[] extra)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in new[] { "msbuild", project, "-t:MdkPack", "-nologo", "-v:minimal",
            $"-p:MotherCoreOptimize={optimize.ToString().ToLowerInvariant()}",
            $"-p:MotherCoreRemoveKeywords={keywords.ToString().ToLowerInvariant()}" }.Concat(extra))
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = ReadOutput(process);
        process.WaitForExit();
        return (process.ExitCode, output.GetAwaiter().GetResult());
    }
}
