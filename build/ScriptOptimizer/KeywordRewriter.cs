using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static class KeywordRewriter
{
    public static string Rewrite(string script, SyntaxTree tree)
    {
        var edits = new List<ScriptEdit>();
        foreach (var token in tree.GetRoot().DescendantTokens())
        {
            if (token.SpanStart < ScriptCompilation.Prefix.Length ||
                token.Span.End > ScriptCompilation.Prefix.Length + script.Length)
                continue;

            var remove = token.Kind() is SyntaxKind.PrivateKeyword or SyntaxKind.ReadOnlyKeyword ||
                (token.IsKind(SyntaxKind.PublicKeyword) &&
                 token.Parent is BaseTypeDeclarationSyntax { Parent: NamespaceDeclarationSyntax });
            if (remove)
                edits.Add(ScriptEdits.RemoveToken(script, token));
        }
        return ScriptEdits.Apply(script, edits);
    }
}
