using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

using Drawplate.Models.Formatting;

namespace Drawplate.Console.Ui;

/// <summary>Two-line synchronized progress display with 60fps-capable time-based Aurora shimmer.</summary>
internal sealed class LiveProgress
{
    private const int DefaultBarWidth = 28;
    private const int CompactBarWidth = 20;
    private static readonly TimeSpan MinimumInterval = TimeSpan.FromMilliseconds(100);

    private readonly TextWriter _output;
    private readonly Theme _theme;
    private readonly TimeProvider _timeProvider;
    private readonly GlyphSet _glyphs;
    private long _startTimestamp;
    private long _lastDraw;
    private bool _hasDrawn;
    private int _drawCount;
    private int _activeIndex = -1;
    private double _shownFraction;

    public LiveProgress(TextWriter output, Theme theme, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _output = output;
        _theme = theme;
        _timeProvider = timeProvider;
        _glyphs = theme.Utf8Glyphs ? Glyphs.Utf8 : Glyphs.Ascii;
    }

    public void Draw(int index, int total, string name, double? fraction, double? speed, TimeSpan elapsed, TimeSpan? remaining)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_theme.CanRedraw)
        {
            return;
        }

        var now = _timeProvider.GetTimestamp();
        if (_hasDrawn && _timeProvider.GetElapsedTime(_lastDraw, now) < MinimumInterval)
        {
            return;
        }

        if (!_hasDrawn)
        {
            _startTimestamp = now;
        }

        var dt = _hasDrawn ? _timeProvider.GetElapsedTime(_lastDraw, now).TotalSeconds : 0.1;
        var animSeconds = _timeProvider.GetElapsedTime(_startTimestamp, now).TotalSeconds + (_drawCount * 0.04);
        _lastDraw = now;
        _hasDrawn = true;

        if (_activeIndex != index)
        {
            _activeIndex = index;
            _shownFraction = 0.0;
        }

        var normalized = fraction.HasValue ? Math.Clamp(fraction.Value, 0.0, 1.0) : (double?)null;
        if (normalized.HasValue)
        {
            _shownFraction = normalized.Value <= 0.0
                ? 0.0
                : Gradient.Glide(_shownFraction, normalized.Value, Math.Max(0.05, dt), rate: 10.0);
        }

        var frame = _drawCount;
        var spinnerColor = Gradient.Wave(Palette.AuroraBright, animSeconds * 0.25, 0.0);
        var spinner = _glyphs.Spinner[Math.Abs(frame) % _glyphs.Spinner.Length];
        var safeName = Sanitizer.ForDisplay(name);
        var terminalWidth = ReferenceEquals(_output, global::System.Console.Out)
            ? HelpPager.SafeWindowSize(_theme.Width).Width
            : _theme.Width;
        var maxWidth = Math.Max(12, terminalWidth - 1);

        var countText = $"[{index.ToString(CultureInfo.InvariantCulture)}/{total.ToString(CultureInfo.InvariantCulture)}]";
        var firstPlain = $"{spinner} {countText} {safeName}";
        var first = _theme.Colors
            ? AnsiText.ClipVisible(
                $"{spinnerColor.Fg()}{spinner}{Rgb.Reset} {Palette.Sky.Fg()}{countText}{Rgb.Reset} {Palette.TextPrimary.Fg()}{safeName}{Rgb.Reset}",
                maxWidth)
            : AnsiText.ClipVisible(firstPlain, maxWidth);

        var barWidth = _theme.Colors && _theme.Utf8Glyphs && maxWidth >= 66 ? DefaultBarWidth : CompactBarWidth;
        string bar;
        if (_theme.Colors && _theme.Utf8Glyphs)
        {
            bar = normalized.HasValue
                ? Gradient.BarAt(barWidth, _shownFraction, Palette.Aurora, animSeconds, utf8: true)
                : Gradient.IndeterminateBarAt(barWidth, animSeconds, utf8: true);
        }
        else if (_theme.Colors)
        {
            bar = normalized.HasValue
                ? Gradient.BarAt(barWidth, normalized.Value, Palette.Aurora, animSeconds, utf8: false)
                : new string('-', barWidth);
        }
        else
        {
            var filled = normalized.HasValue
                ? Math.Clamp((int)Math.Round(barWidth * normalized.Value, MidpointRounding.AwayFromZero), 0, barWidth)
                : 0;
            bar = Repeat(_glyphs.BarFull, filled) + Repeat(_glyphs.BarEmpty, barWidth - filled);
        }

        var percent = normalized.HasValue
            ? $"{Math.Round(normalized.Value * 100, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture)}%"
            : "--%";
        var speedText = speed.HasValue ? $"{speed.Value.ToString("0.0", CultureInfo.InvariantCulture)}x" : "--x";
        var elapsedText = HumanFormat.Time(elapsed);

        var etaText = remaining is { } eta ? HumanFormat.Time(eta) : null;

        string second;
        if (maxWidth < 76)
        {
            second = CompactMetrics(percent, speedText, elapsedText, etaText, maxWidth, _theme.Colors);
        }
        else if (_theme.Colors && _theme.Utf8Glyphs)
        {
            var sb = new StringBuilder(160);
            sb.Append(bar)
                .Append("  ")
                .Append(Palette.Cyan.Fg()).Append(percent.PadLeft(4)).Append(Rgb.Reset)
                .Append("  ")
                .Append(Palette.Emerald.Fg()).Append(speedText).Append(Rgb.Reset)
                .Append("  ")
                .Append(Palette.TextMuted.Fg()).Append("elapsed ").Append(Palette.TextSecondary.Fg()).Append(elapsedText).Append(Rgb.Reset);
            if (etaText is not null)
            {
                sb.Append("  ").Append(Palette.TextMuted.Fg()).Append("eta ").Append(Palette.Sky.Fg()).Append(etaText).Append(Rgb.Reset);
            }

            second = AnsiText.ClipVisible(sb.ToString(), maxWidth);
        }
        else if (_theme.Colors)
        {
            var sb = new StringBuilder(160);
            sb.Append(Palette.TextSecondary.Fg()).Append(bar).Append("  ").Append(percent).Append(Rgb.Reset)
                .Append("  ")
                .Append(Palette.Emerald.Fg()).Append(speedText).Append(Rgb.Reset)
                .Append("  ")
                .Append(Palette.TextMuted.Fg()).Append("elapsed ").Append(Palette.TextSecondary.Fg()).Append(elapsedText).Append(Rgb.Reset);
            if (etaText is not null)
            {
                sb.Append("  ").Append(Palette.TextMuted.Fg()).Append("eta ").Append(Palette.Sky.Fg()).Append(etaText).Append(Rgb.Reset);
            }

            second = AnsiText.ClipVisible(sb.ToString(), maxWidth);
        }
        else
        {
            second = $"{bar}  {percent}  {speedText}  elapsed {elapsedText}";
            if (etaText is not null)
            {
                second += $"  eta {etaText}";
            }

            second = AnsiText.ClipVisible(second, maxWidth);
        }

        var frameBuilder = new StringBuilder(256);
        if (_theme.Colors)
        {
            frameBuilder.Append("\u001b[?2026h");
        }

        if (_drawCount > 0)
        {
            frameBuilder.Append("\r\u001b[2K\u001b[1A\r\u001b[2K");
        }

        frameBuilder.Append(first).Append('\n').Append(second);
        if (_theme.Colors)
        {
            frameBuilder.Append("\u001b[K\u001b[?2026l");
        }

        _output.Write(frameBuilder.ToString());
        _output.Flush();
        _drawCount++;
    }

    internal static string CompactMetrics(string percent, string speed, string elapsed, string? eta, int maxWidth, bool colors)
    {
        var fields = new List<string>();
        var usedWidth = 0;
        if (eta is not null)
        {
            fields.Add($"eta {eta}");
            usedWidth = fields[0].Length;
        }

        var elapsedField = $"elapsed {elapsed}";
        var percentField = percent;
        var speedField = speed;
        AddIfFits(fields, elapsedField, maxWidth, ref usedWidth);
        AddIfFits(fields, percentField, maxWidth, ref usedWidth);
        AddIfFits(fields, speedField, maxWidth, ref usedWidth);

        var text = string.Join("  ", fields);
        return colors ? $"{Palette.TextSecondary.Fg()}{text}{Rgb.Reset}" : text;
    }

    private static void AddIfFits(List<string> fields, string field, int maxWidth, ref int usedWidth)
    {
        var separatorLength = fields.Count == 0 ? 0 : 2;
        if (usedWidth + separatorLength + field.Length <= maxWidth)
        {
            fields.Add(field);
            usedWidth += separatorLength + field.Length;
        }
    }

    public void Clear()
    {
        if (!_theme.CanRedraw || _drawCount == 0)
        {
            return;
        }

        _output.Write("\r\u001b[2K\u001b[1A\r\u001b[2K\r\u001b[0m");
        _output.Flush();
        _drawCount = 0;
        _hasDrawn = false;
    }

    private static string Repeat(string value, int count) =>
        count <= 0 ? string.Empty : string.Concat(System.Linq.Enumerable.Repeat(value, count));
}
