using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Windows.Globalization;

namespace Lyra
{
    internal sealed class RubyPart
    {
        public int Start, Count;
        public string Reading;
    }

    internal static class Furigana
    {
        const double ReadingScale = 0.70;
        static readonly Regex Kana = new Regex(@"[\u3041-\u3096\u30A1-\u30FA\uFF66-\uFF9D]", RegexOptions.Compiled);
        static readonly Regex Kanji = new Regex(@"[\u3400-\u4DBF\u4E00-\u9FFF\uF900-\uFAFF]", RegexOptions.Compiled);
        static readonly Regex Ideographs = new Regex(@"^[\u3400-\u4DBF\u4E00-\u9FFF\uF900-\uFAFF々]+$");
        static readonly Regex Hiragana = new Regex(@"^[ぁ-ゖゝゞー]+$");
        public static bool HasKana(string value) { return value != null && Kana.IsMatch(value); }
        public static bool HasKanji(string value) { return value != null && Kanji.IsMatch(value); }
        internal static RubyPart ReadWord(string source, string yomi, int start)
        {
            if (string.IsNullOrEmpty(yomi)) return null;
            string reading = new string(yomi.Normalize(NormalizationForm.FormKC)
                .Select(c => c >= 'ァ' && c <= 'ヶ' ? (char)(c - 96) : c).ToArray());
            if (!Hiragana.IsMatch(reading)) return null;
            // Some dictionaries return a verb with its okurigana in one token.
            int count = source.Length, length = reading.Length;
            while (count > 0 && length > 0 && source[count - 1] == reading[length - 1])
            {
                count--;
                length--;
            }
            if (length == 0 || !Ideographs.IsMatch(source.Substring(0, count))) return null;
            return new RubyPart { Start = start, Count = count, Reading = reading.Substring(0, length) };
        }

        public static RubyPart[] Analyze(string text)
        {
            var parts = new List<RubyPart>();
            if (!HasKanji(text)) return parts.ToArray();
            int at = 0;
            try
            {
                while (at < text.Length)
                {
                    int size = Math.Min(96, text.Length - at);
                    if (char.IsHighSurrogate(text[at + size - 1])) size--;
                    if (size <= 0) break;
                    var chunk = text.Substring(at, size);
                    if (HasKanji(chunk))
                    {
                        int cursor = 0;
                        // Mono ruby separates okurigana and keeps inseparable readings such as 今日 together.
                        foreach (var word in JapanesePhoneticAnalyzer.GetWords(chunk, true))
                        {
                            string source = word.DisplayText;
                            if (!HasKanji(source)) continue;
                            int start = chunk.IndexOf(source, cursor, StringComparison.Ordinal);
                            if (start < 0) continue;
                            cursor = start + source.Length;
                            var part = ReadWord(source, word.YomiText, at + start);
                            if (part != null) parts.Add(part);
                        }
                    }
                    at += size;
                }
            }
            catch (Exception) { /* Keep the original lyrics when the Windows analyzer is unavailable. */ }
            return parts.ToArray();
        }

        public static void Display(TextBlock target, Sheet sheet, string text, bool enabled)
        {
            if (!enabled || !sheet.IsJapanese || !HasKanji(text))
            {
                target.Text = text;
                return;
            }
            target.Inlines.Clear();
            bool first = true;
            foreach (string line in text.Replace("\r","").Split('\n'))
            {
                if (!first) target.Inlines.Add(new LineBreak());
                first = false;
                int end = 0;
                foreach (var part in sheet.Parts(line))
                {
                    if (part.Start > end) target.Inlines.Add(new Run(line.Substring(end, part.Start - end)));
                    var group = new StackPanel();
                    group.Children.Add(new TextBlock {
                        Text = part.Reading, FontSize = target.FontSize * ReadingScale, FontWeight = FontWeights.Medium,
                        TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
                    });
                    group.Children.Add(new TextBlock {
                        Text = line.Substring(part.Start, part.Count), TextAlignment = TextAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                    target.Inlines.Add(new InlineUIContainer(group) { BaselineAlignment = BaselineAlignment.TextBottom });
                    end = part.Start + part.Count;
                }
                if (end < line.Length) target.Inlines.Add(new Run(line.Substring(end)));
            }
        }
        public static void Resize(TextBlock target)
        {
            foreach (var box in target.Inlines.OfType<InlineUIContainer>())
            {
                var panel = (StackPanel)box.Child;
                ((TextBlock)panel.Children[0]).FontSize = target.FontSize * ReadingScale;
            }
        }
    }
}
