using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace TranSnowCasement.Controls
{
    public class HighlightedTextBlock : TextBlock
    {
        private bool _isRendering;
        public static readonly DependencyProperty SourceTextProperty =
            DependencyProperty.Register(
                nameof(SourceText),
                typeof(string),
                typeof(HighlightedTextBlock),
                new PropertyMetadata(string.Empty, OnHighlightChanged));
        public static readonly DependencyProperty HighlightTextProperty =
            DependencyProperty.Register(
                nameof(HighlightText),
                typeof(string),
                typeof(HighlightedTextBlock),
                new PropertyMetadata(string.Empty, OnHighlightChanged));

        public string SourceText
        {
            get => (string)GetValue(SourceTextProperty);
            set => SetValue(SourceTextProperty, value);
        }

        public string HighlightText
        {
            get => (string)GetValue(HighlightTextProperty);
            set => SetValue(HighlightTextProperty, value);
        }

        private static void OnHighlightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is HighlightedTextBlock block)
            {
                block.RenderHighlightedText();
            }
        }

        private void RenderHighlightedText()
        {
            // SourceText is independent of the Text value WPF updates while
            // editing Inlines. Never render from Text's nested notification.
            if (_isRendering) return;
            _isRendering = true;
            try
            {
                var source = SourceText ?? string.Empty;
                var keyword = HighlightText ?? string.Empty;
                Inlines.Clear();

                if (string.IsNullOrWhiteSpace(keyword))
                {
                    Inlines.Add(new Run(source));
                    return;
                }

                var index = 0;
                while (index < source.Length)
                {
                    var match = source.IndexOf(keyword, index, StringComparison.OrdinalIgnoreCase);
                    if (match < 0)
                    {
                        Inlines.Add(new Run(source[index..]));
                        break;
                    }

                    if (match > index)
                    {
                        Inlines.Add(new Run(source[index..match]));
                    }

                    Inlines.Add(new Run(source.Substring(match, keyword.Length))
                    {
                        Background = new SolidColorBrush(Color.FromRgb(255, 235, 156)),
                        Foreground = Brushes.Black
                    });
                    index = match + keyword.Length;
                }
            }
            finally
            {
                _isRendering = false;
            }
        }
    }
}
