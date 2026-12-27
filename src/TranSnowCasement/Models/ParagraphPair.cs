using System.Text.RegularExpressions;

namespace TranSnowCasement.Models;

public sealed record ParagraphPair(int Number, string Source, string Translation)
{
    public string Label => Number.ToString("D2");

    public static ParagraphPair[] Align(string source, string translation)
    {
        static string[] Split(string text) =>
            Regex.Split(text.ReplaceLineEndings("\n").Trim(), @"\n(?:[ \t]*\n)+");
        var left = Split(source);
        var right = Split(translation);
        // Paragraph breaks are the only alignment signal. Never invent pairings.
        if (left.Length != right.Length) return [new(1, source, translation)];
        return left.Select((value, i) => new ParagraphPair(i + 1, value, right[i])).ToArray();
    }
}
