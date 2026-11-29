# Mother Core Build Tools

These tools shrink MDK2's packaged Space Engineers programmable-block scripts. Releases install this folder to `Core/build` inside a script project.

## Requirements and installation

Install the **.NET 8 SDK or a newer compatible SDK**, including for keyword-only use. Projects created with `mother new` already import the targets. For an existing project, run `mother install` (or copy the release's `build/` folder into `Core/`) and add:

```xml
<Import Project="$(MSBuildProjectDirectory)\Core\build\MotherCore.targets" Condition="Exists('$(MSBuildProjectDirectory)\Core\build\MotherCore.targets')" />
```

## Pipeline

[MotherCore.targets](MotherCore.targets) runs one Roslyn-based pipeline after `MdkPack`, before `MinifyScriptFile`, using the script project's resolved assembly references. In order, it:

1. Uses `var` for local variables where it is shorter.
2. Replaces long collection types with short-named subclasses.
3. Routes repeated calls (`string.IsNullOrEmpty`, `Substring`, `ContainsKey`, `TryGetValue`, `double.TryParse`) through short-named extension methods.
4. Drops `public` from members used only by their own type.
5. Removes syntactic line breaks.
6. Optionally removes `private`, `readonly`, and `public` from namespace-level type declarations. Nested types retain `public`.

Each pass is accepted only if it produces a shorter script that still compiles. Rejected passes are reported and do not affect subsequent passes. Missing references and invalid input produce a nonzero tool exit; the MSBuild target reports a warning and continues with the original script. Output is written once, through a temporary file beside the destination, after all passes finish.

[RemoveKeywords.ps1](RemoveKeywords.ps1) is a compatibility wrapper for the same keyword pass, not a separate C# parser. Existing callers keep the same file-path argument.

## MSBuild options

Both optimization and keyword removal are enabled by default:

- `<MotherCoreOptimize>false</MotherCoreOptimize>` skips the first five passes. Keyword removal still receives semantic compilation checks.
- `<MotherCoreRemoveKeywords>false</MotherCoreRemoveKeywords>` skips keyword removal.
- With both disabled, the tool does not run.
- `MotherCoreScriptPath` overrides the default `$(SpaceEngineersDataPath)\IngameScripts\local\$(MSBuildProjectName)\script.cs`.

If your project has its own post-pack target (such as `MinifyScriptFile`), keep it after the import so it receives the optimized script. The old `MotherCoreRemoveKeywords` target name remains available as a dependency, but does not run a second tool process.

## Direct invocation

Run these commands from the Mother Core repository root. The references file contains one resolved assembly path per line; all listed assemblies must exist.

```powershell
# Optimize only (the original two-argument interface).
dotnet run --project .\build\ScriptOptimizer -c Release -- script.cs references.txt

# Optimize and remove keywords, with compilation validation of every pass.
dotnet run --project .\build\ScriptOptimizer -c Release -- script.cs references.txt --remove-keywords

# Remove keywords only, with compilation validation.
dotnet run --project .\build\ScriptOptimizer -c Release -- script.cs references.txt --remove-keywords --skip-optimization

# Compatibility mode without references: syntax validation only.
dotnet run --project .\build\ScriptOptimizer -c Release -- script.cs --keywords-only
```

The PowerShell wrapper uses the last mode. Use the reference-aware mode when possible: syntax validation alone cannot detect accessibility or type errors.

## Text encoding and localized scripts

Save packaged scripts as **UTF-8**, with or without a BOM. Shared file handling preserves the BOM choice and Unicode text, including accented characters, Cyrillic, CJK, Arabic, combining marks and emoji. It does not translate text, normalize identifiers, or change culture-dependent parsing. Keyword removal preserves line endings and does not append a newline; the optimizer removes only syntactic line-break trivia, not line breaks inside literals. Invalid UTF-8 is rejected before writing; convert legacy ANSI or UTF-16 files in your editor first.

Generated names use the existing character pool restricted for the game's older compiler. The shared allocator reserves existing names (including escaped identifiers and compiler-ignored formatting characters) and avoids keywords when it falls back to two-character names. Savings are measured in UTF-16 code units (`string.Length`), not encoded file bytes.

Existing projects may still have older regex-based project-owned `.build/RemoveKeywords.ps1` copies. Replace them with Mother CLI's current delegating template, or remove their invocation while keeping custom copy/publish steps. Updating Core alone does not update project-owned scripts.

## Optimization safety boundaries

Compilation checks catch syntax and type errors, not all behavioral changes:

- Keyword removal still removes `readonly` by design. On mutable struct fields this can remove defensive copies and change runtime behavior. Removing `private` from accessors can also widen setter accessibility. Disable keyword removal if these semantics matter, including any project-owned keyword-removal step.
- Collection aliases are subclasses, so runtime type identity (`GetType()`, reflection and type-name-dependent logic) can differ. Call helpers add an extra call and script instructions. Disable optimization for scripts that rely on those details.
- The wrapper models MDK's C# 6 packaged-script format, not arbitrary C# projects. Compilation validation does not emulate the game's whitelist or instruction budget; test the final script in game.

## Contributor guide

- [Program.cs](ScriptOptimizer/Program.cs): arguments, reference loading, errors and final file write.
- [ScriptPipeline.cs](ScriptOptimizer/ScriptPipeline.cs): pass order, cached accepted compilation, shorter-output checks and diagnostic reporting.
- [ScriptCompilation.cs](ScriptOptimizer/ScriptCompilation.cs): the game-style wrapper, C# language version, syntax tree and shared semantic model.
- Transformations: [VarRewriter](ScriptOptimizer/VarRewriter.cs), [AliasRewriter](ScriptOptimizer/AliasRewriter.cs), [CallHelperRewriter](ScriptOptimizer/CallHelperRewriter.cs), [AccessNarrower](ScriptOptimizer/AccessNarrower.cs), [NewlineStripper](ScriptOptimizer/NewlineStripper.cs), and [KeywordRewriter](ScriptOptimizer/KeywordRewriter.cs). They return proposed text/edits rather than writing files. Alias repair retains its diagnostic-to-original-position map because it selectively reverts invalid sites.
- Shared utilities: [IdentifierNames.cs](ScriptOptimizer/IdentifierNames.cs), [ScriptEdits.cs](ScriptOptimizer/ScriptEdits.cs), and [SymbolHelpers.cs](ScriptOptimizer/SymbolHelpers.cs) handle name allocation, token-aware edits and symbol/contracts.
- [ScriptFile.cs](ScriptOptimizer/ScriptFile.cs): strict UTF-8 decoding and replace-on-success output.

When adding a pass, use the pipeline's acceptance checks, count the actual emitted declaration cost (do not assume a later optional pass will remove modifiers), and add a focused behavior regression test. Compilation success is not evidence that runtime semantics are unchanged.

## Testing

From the Mother Core repository root:

```powershell
dotnet test .\build\ScriptOptimizer.Tests\ScriptOptimizer.Tests.csproj
dotnet build .\build\ScriptOptimizer\ScriptOptimizer.csproj -c Release
```

The tests reference the actual optimizer assembly rather than compiling a second copy of its sources. A minimal game-reference fixture enables full-compilation assertions without a Space Engineers installation. Coverage includes localized text/paths, BOM and failure-safe writes, identifier collisions, alias profitability/repair, contracts and conversions, rejected-pass rollback, all MSBuild switch combinations, post-pack ordering and missing-reference warnings. Only the PowerShell compatibility test requires Windows.

The optimizer and its tests are included in [MotherCore.sln](../MotherCore.sln); the release workflow runs the build-tool tests before packaging.
