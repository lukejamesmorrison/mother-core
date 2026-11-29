using System.Text;
using Microsoft.CodeAnalysis;

try
{
    return Run(args);
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
    DecoderFallbackException or EncoderFallbackException or BadImageFormatException)
{
    Console.Error.WriteLine($"ScriptOptimizer: {exception.Message}");
    return 1;
}

static int Run(string[] args)
{
    var keywordOnly = args.Length == 2 && args[1] == "--keywords-only";
    if (!keywordOnly && (args.Length < 2 || args.Length > 4 || args[1].StartsWith("--", StringComparison.Ordinal) ||
        args.Skip(2).Any(a => a is not ("--remove-keywords" or "--skip-optimization")) ||
        args.Skip(2).Distinct().Count() != args.Length - 2))
    {
        Console.Error.WriteLine("Usage: ScriptOptimizer <script.cs> <references-file> [--remove-keywords] [--skip-optimization]");
        Console.Error.WriteLine("   or: ScriptOptimizer <script.cs> --keywords-only (syntax validation only)");
        return 1;
    }

    var scriptPath = args[0];
    string script;
    bool hasBom;
    try
    {
        (script, hasBom) = ScriptFile.Read(scriptPath);
    }
    catch (DecoderFallbackException)
    {
        Console.Error.WriteLine($"ScriptOptimizer: invalid UTF-8 in {scriptPath}; file left unchanged. Convert it to UTF-8 before optimizing.");
        return 1;
    }

    var references = keywordOnly ? null : File.ReadAllLines(args[1])
        .Select(line => line.Trim())
        .Where(line => line.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToList();
    var result = ScriptPipeline.Run(script, references,
        optimize: !keywordOnly && !args.Contains("--skip-optimization"),
        removeKeywords: keywordOnly || args.Contains("--remove-keywords"),
        log: message => Console.WriteLine("ScriptOptimizer: " + message));
    if (!result.ValidInput)
        return 1;

    if (result.Script != script)
        ScriptFile.Write(scriptPath, result.Script, hasBom);
    var summary = string.Join(", ", result.Passes.Select(p => $"{p.Name} {p.Before} -> {p.After}"));
    Console.WriteLine($"ScriptOptimizer: {script.Length} -> {result.Script.Length} characters ({summary})");
    return 0;
}
