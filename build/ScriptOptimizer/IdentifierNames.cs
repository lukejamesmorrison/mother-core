using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static class IdentifierNames
{
    // Keep the existing pool compatible with the game's .NET Framework Unicode tables.
    static readonly char[] Letters = Enumerable.Range('A', 0x860 - 'A')
        .Select(i => (char)i)
        .Where(c => char.IsLetter(c) && SyntaxFacts.IsIdentifierStartCharacter(c)
            && c != '\u0560' && c != '\u0588' && c != '\u05EF')
        .ToArray();

    public static IEnumerable<string> Available(SyntaxNode root) =>
        Available(root.DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken))
            .Select(t => t.ValueText).ToHashSet(StringComparer.Ordinal));

    public static IEnumerable<string> Available(HashSet<string> used)
    {
        // C# ignores formatting characters in identifiers; ValueText has already decoded escapes.
        var reserved = used.Select(name => string.Concat(name.Where(c =>
            char.GetUnicodeCategory(c) != UnicodeCategory.Format))).ToHashSet(StringComparer.Ordinal);

        bool CanUse(string name) => !reserved.Contains(name) &&
            SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None &&
            SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None;

        foreach (var letter in Letters)
        {
            var name = letter.ToString();
            if (CanUse(name))
                yield return name;
        }
        foreach (var first in Letters)
            foreach (var second in Letters)
            {
                var name = first.ToString() + second;
                if (CanUse(name))
                    yield return name;
            }
    }
}
