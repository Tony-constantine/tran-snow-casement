namespace TranSnowCasement.Services
{
    public static class TranslationOutputCleaner
    {
        private static readonly string[] ReasoningTags = { "think", "analysis", "reasoning" };
        private static readonly string[] EndTokens = { "<|im_end|>", "<|endoftext|>", "<|eot_id|>" };

        public static string Clean(string? output, string sourceText) => Clean(output, sourceText, out _);

        internal static string Clean(string? output, string sourceText, out bool passedReasoning)
        {
            passedReasoning = false;
            var text = output ?? string.Empty;
            sourceText ??= string.Empty;
            bool removed;
            do
            {
                removed = false;
                var start = 0;
                while (start < text.Length && (char.IsWhiteSpace(text[start]) || text[start] == '\uFEFF')) start++;
                const string assistantPrefix = "<|im_start|>assistant";
                if (!sourceText.Contains("<|im_start|>", StringComparison.Ordinal)
                    && text.AsSpan(start).StartsWith(assistantPrefix, StringComparison.Ordinal)
                    && (start + assistantPrefix.Length == text.Length || char.IsWhiteSpace(text[start + assistantPrefix.Length])))
                {
                    text = RemoveLeadingBlankLines(text[(start + assistantPrefix.Length)..]);
                    removed = true;
                    continue;
                }

                foreach (var tag in ReasoningTags)
                {
                    var open = $"<{tag}>";
                    var close = $"</{tag}>";
                    // A tag explicitly present in the source is translation content.
                    if (sourceText.Contains(open, StringComparison.OrdinalIgnoreCase)
                        || sourceText.Contains(close, StringComparison.OrdinalIgnoreCase)) continue;

                    // Some chat templates consume the opening tag before generation.
                    // The first unmatched closer ends the entire preamble, even across paragraphs.
                    var firstClose = text.IndexOf(close, start, StringComparison.OrdinalIgnoreCase);
                    if (firstClose >= 0 && !text.AsSpan(start, firstClose - start).Contains(open, StringComparison.OrdinalIgnoreCase)
                        && !IsQuotedMarker(text, firstClose, close.Length))
                    {
                        passedReasoning = true;
                        text = RemoveLeadingBlankLines(text[(firstClose + close.Length)..]);
                        removed = true;
                        break;
                    }
                    if (!text.AsSpan(start).StartsWith(open, StringComparison.OrdinalIgnoreCase)) continue;

                    var position = start + open.Length;
                    var depth = 1;
                    while (depth > 0)
                    {
                        var closing = text.IndexOf(close, position, StringComparison.OrdinalIgnoreCase);
                        if (closing < 0) return string.Empty; // No final answer follows an unfinished reasoning block.
                        var opening = text.IndexOf(open, position, StringComparison.OrdinalIgnoreCase);
                        if (opening >= 0 && opening < closing)
                        {
                            depth++;
                            position = opening + open.Length;
                        }
                        else
                        {
                            depth--;
                            position = closing + close.Length;
                        }
                    }
                    passedReasoning = true;
                    text = RemoveLeadingBlankLines(text[position..]);
                    removed = true;
                    break;
                }
            } while (removed);

            // Remove only known generation boundary tokens, never general markup.
            do
            {
                removed = false;
                var end = text.Length;
                while (end > 0 && char.IsWhiteSpace(text[end - 1])) end--;
                foreach (var token in EndTokens)
                {
                    if (!sourceText.Contains(token, StringComparison.Ordinal)
                        && text.AsSpan(0, end).EndsWith(token, StringComparison.Ordinal))
                    {
                        text = text[..(end - token.Length)].TrimEnd('\r', '\n');
                        removed = true;
                        break;
                    }
                }
            } while (removed);
            return text;
        }

        private static bool IsQuotedMarker(string text, int index, int length)
        {
            if (index == 0 || index + length >= text.Length) return false;
            var before = text[index - 1];
            var after = text[index + length];
            return (before == after && before is '\x60' or '"' or '\'') ||
                (before, after) is ('“', '”') or ('‘', '’');
        }

        private static string RemoveLeadingBlankLines(string text)
        {
            var start = 0;
            while (start < text.Length)
            {
                var end = start;
                while (end < text.Length && (text[end] == ' ' || text[end] == '\t' || text[end] == '\uFEFF')) end++;
                if (end == text.Length) return string.Empty;
                if (text[end] != '\r' && text[end] != '\n') break;
                start = end + 1;
            }
            return text[start..];
        }
    }
}
