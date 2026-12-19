using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using MotdViewer.Core.Chat;
using Windows.UI;

namespace MotdViewer.Controls;

/// <summary>
/// Renders a parsed <see cref="ChatText"/> into a <see cref="RichTextBlock"/>,
/// honouring colors (including 24-bit hex), bold/italic/underline/strikethrough,
/// and §k obfuscation (animated like the vanilla client).
/// </summary>
public sealed partial class MotdDisplay : UserControl
{
    private const string ObfuscationAlphabet =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!?#$%&*+-=/<>@";

    private readonly DispatcherTimer _obfuscationTimer;
    private readonly Random _random = new();
    private ChatText _text = ChatText.Empty;
    private FontFamily? _fontFamily;

    /// <summary>Runs that contain obfuscated characters, rewritten on each timer tick.</summary>
    private readonly List<(Run Run, string Original)> _obfuscatedRuns = [];

    public MotdDisplay()
    {
        InitializeComponent();

        _obfuscationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
        _obfuscationTimer.Tick += (_, _) => AnimateObfuscated();

        // FontSize is not inherited by RichTextBlock, so forward it explicitly.
        RegisterPropertyChangedCallback(FontSizeProperty, (_, _) => ApplyFontSize());
        ApplyFontSize();

        Unloaded += (_, _) => _obfuscationTimer.Stop();
        Loaded += (_, _) =>
        {
            if (_obfuscatedRuns.Count > 0 && AnimateObfuscation)
            {
                _obfuscationTimer.Start();
            }
        };
    }

    /// <summary>
    /// When false, §k text renders as its literal characters instead of animating.
    /// </summary>
    public bool AnimateObfuscation
    {
        get => _animateObfuscation;
        set
        {
            if (_animateObfuscation == value)
            {
                return;
            }

            _animateObfuscation = value;
            Render();
        }
    }

    private bool _animateObfuscation = true;

    public FontFamily? MotdFontFamily
    {
        get => _fontFamily;
        set
        {
            _fontFamily = value;
            Render();
        }
    }

    public void SetText(ChatText text)
    {
        _text = text ?? ChatText.Empty;
        Render();
    }

    /// <summary>Renders raw legacy/JSON text without pre-parsing it.</summary>
    public void SetLegacyText(string? legacy)
    {
        SetText(LegacyChatParser.Parse(legacy));
    }

    private void Render()
    {
        _obfuscationTimer.Stop();
        _obfuscatedRuns.Clear();
        RichText.Blocks.Clear();
        ApplyFontSize();

        var lines = _text.SplitLines();
        var hasObfuscated = false;

        foreach (var line in lines)
        {
            var paragraph = new Paragraph
            {
                LineHeight = Math.Max(1, FontSize * 1.18),
                Margin = new Thickness(0),
            };

            if (line.Count == 0)
            {
                // Keep empty lines from collapsing entirely.
                paragraph.Inlines.Add(new Run { Text = "\u00A0" });
            }

            foreach (var span in line)
            {
                var run = CreateRun(span);
                paragraph.Inlines.Add(run);

                if (span.Style.Obfuscated && span.Text.Length > 0)
                {
                    hasObfuscated = true;
                    _obfuscatedRuns.Add((run, span.Text));
                }
            }

            RichText.Blocks.Add(paragraph);
        }

        if (hasObfuscated && AnimateObfuscation)
        {
            _obfuscationTimer.Start();
            AnimateObfuscated();
        }
    }

    private Run CreateRun(ChatSpan span)
    {
        var run = new Run
        {
            Text = span.Text,
            Foreground = new SolidColorBrush(ToColor(span.Style.Color)),
        };

        if (span.Style.Bold)
        {
            run.FontWeight = FontWeights.Bold;
        }

        if (span.Style.Italic)
        {
            run.FontStyle = Windows.UI.Text.FontStyle.Italic;
        }

        var decorations = Windows.UI.Text.TextDecorations.None;
        if (span.Style.Underline)
        {
            decorations |= Windows.UI.Text.TextDecorations.Underline;
        }

        if (span.Style.Strikethrough)
        {
            decorations |= Windows.UI.Text.TextDecorations.Strikethrough;
        }

        if (decorations != Windows.UI.Text.TextDecorations.None)
        {
            run.TextDecorations = decorations;
        }

        if (_fontFamily is not null)
        {
            run.FontFamily = _fontFamily;
        }

        return run;
    }

    private void AnimateObfuscated()
    {
        foreach (var (run, original) in _obfuscatedRuns)
        {
            var buffer = new char[original.Length];
            for (var i = 0; i < original.Length; i++)
            {
                buffer[i] = original[i] == ' '
                    ? ' '
                    : ObfuscationAlphabet[_random.Next(ObfuscationAlphabet.Length)];
            }

            run.Text = new string(buffer);
        }
    }

    private void ApplyFontSize()
    {
        var size = FontSize;
        if (double.IsNaN(size) || size <= 0)
        {
            size = 22;
        }

        if (RichText is not null)
        {
            RichText.FontSize = size;
            RichText.LineHeight = Math.Round(size * 1.18);
        }
    }

    private static Color ToColor(ChatColor color) => Color.FromArgb(255, color.R, color.G, color.B);
}
