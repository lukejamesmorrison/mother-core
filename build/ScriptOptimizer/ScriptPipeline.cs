using Microsoft.CodeAnalysis;

static class ScriptPipeline
{
    public sealed record PassResult(string Name, int Before, int After);
    public sealed record Result(string Script, bool ValidInput, IReadOnlyList<PassResult> Passes);

    public static Result Run(string script, IReadOnlyList<MetadataReference>? references,
        bool optimize, bool removeKeywords, Action<string> log)
    {
        if (optimize && references == null)
            throw new ArgumentException("Optimization requires assembly references.", nameof(references));

        var current = script;
        var compilation = references == null ? null : ScriptCompilation.Create(script, references);
        var tree = compilation?.Tree ?? ScriptCompilation.Parse(script);
        var passes = new List<PassResult>();
        var baseline = compilation?.Errors() ?? tree.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error).ToList();

        void Report(string message, List<Diagnostic> errors)
        {
            log(message);
            foreach (var diagnostic in errors.Take(5))
                log("  " + ScriptCompilation.Describe(diagnostic));
        }

        if (baseline.Count > 0)
        {
            Report($"input rejected: {baseline.Count} error(s) before optimizing; file left unchanged", baseline);
            return new Result(script, false, passes);
        }

        // Keep the last accepted compilation for the next pass; rejected passes cannot affect later ones.
        void Accept(string name, string candidate)
        {
            var before = current.Length;
            if (candidate != current)
            {
                var next = references == null ? null : ScriptCompilation.Create(candidate, references);
                var nextTree = next?.Tree ?? ScriptCompilation.Parse(candidate);
                var errors = next?.Errors() ?? nextTree.GetDiagnostics()
                    .Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
                if (errors.Count > 0)
                    Report($"skipped {name}: {errors.Count} error(s)", errors);
                else if (candidate.Length >= current.Length)
                    log($"skipped {name}: no character saving ({current.Length} -> {candidate.Length})");
                else
                {
                    current = candidate;
                    compilation = next;
                    tree = nextTree;
                }
            }
            passes.Add(new PassResult(name, before, current.Length));
        }

        if (optimize)
        {
            // Explicit types must be shortened before aliases turn them into one-character names.
            var varEdits = VarRewriter.FindEdits(compilation!);
            Accept("var", ScriptEdits.Apply(current, varEdits.Select(span => ScriptEdits.Replace(current, span, "var"))));

            var aliases = AliasRewriter.Rewrite(current, compilation!, references!, log);
            Accept("collection aliases", aliases?.Script ?? current);

            var helpers = CallHelperRewriter.Rewrite(current, compilation!);
            Accept("call helpers", helpers?.Script ?? current);

            Accept("public narrowing", ScriptEdits.Apply(current, AccessNarrower.FindEdits(current, compilation!)));
            Accept("line breaks", NewlineStripper.Strip(current, tree));
        }

        if (removeKeywords)
            Accept("keywords", KeywordRewriter.Rewrite(current, tree));

        return new Result(current, true, passes);
    }
}
