using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

// A text edit on the packaged script. Start is a position in the wrapped text (prefix, script, suffix),
// the way Roslyn reports it, so passes can use syntax tree positions directly.
readonly record struct ScriptEdit(int Start, int Length, string Text);

static class ScriptEdits
{
    public static ScriptEdit RemoveToken(string script, SyntaxToken token)
    {
        var end = token.Span.End - ScriptCompilation.Prefix.Length;
        // Remove horizontal trivia, but preserve comments and line endings (especially after directives).
        while (end < script.Length && script[end] is ' ' or '\t')
            end++;
        return Replace(script, TextSpan.FromBounds(token.SpanStart, end + ScriptCompilation.Prefix.Length), "");
    }

    public static ScriptEdit Replace(string script, TextSpan span, string text)
    {
        var start = span.Start - ScriptCompilation.Prefix.Length;
        var before = start > 0 ? script[start - 1] : ' ';
        var after = span.End - ScriptCompilation.Prefix.Length < script.Length ? script[span.End - ScriptCompilation.Prefix.Length] : ' ';

        // The minifier leaves no space where none is needed, so keep two identifiers apart if the edit joins them.
        var separate = text.Length == 0
            ? IsIdentifierPart(before) && IsIdentifierPart(after)
            : IsIdentifierPart(text[text.Length - 1]) && IsIdentifierPart(after);

        return new ScriptEdit(span.Start, span.Length, separate ? text + " " : text);
    }

    public static string Apply(string script, IEnumerable<ScriptEdit> edits)
    {
        var sb = new StringBuilder(script);
        var offset = ScriptCompilation.Prefix.Length;

        var previousStart = offset + script.Length;
        foreach (var edit in edits.OrderByDescending(e => e.Start))
        {
            if (edit.Start < offset || edit.Length < 0 || edit.Start + edit.Length > previousStart)
                throw new ArgumentException("Script edits must be non-overlapping and inside the packaged script.", nameof(edits));
            sb.Remove(edit.Start - offset, edit.Length).Insert(edit.Start - offset, edit.Text);
            previousStart = edit.Start;
        }

        return sb.ToString();
    }

    // A source-level Unicode escape can begin an identifier even though '\' is not an identifier character.
    public static bool IsIdentifierPart(char c) => SyntaxFacts.IsIdentifierPartCharacter(c) || c == '\\';
}
