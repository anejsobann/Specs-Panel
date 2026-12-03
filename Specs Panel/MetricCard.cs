using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace SpecsPanel;

internal sealed class MetricCard : Control
{
    private const double HistorySeconds = 60;
    private const double ChartTransitionMilliseconds = 450;
    private const double ReadingTransitionMilliseconds = 950;
    private static readonly Color TextColor = Color.FromArgb(237, 245, 255);
    private static readonly Color Subtle = Color.FromArgb(163, 180, 202);
    private readonly Color accent;
    private readonly string title;
    private readonly string unit;
    private readonly string readingLabel;
    private readonly Queue<(long Timestamp, DateTime RecordedAt, float? Value)> history = new();
    private readonly System.Windows.Forms.Timer? animationTimer;
    private string device = "Detecting device…";
    private string detail = "—";
    private float? value;
    private float transitionFrom;
    private float chartTransitionFrom;
    private long transitionStarted;
    private long previousSampleTime;
    private (double Min, double Max) previousRange;
    private float? previewTemperature;
    private TemperatureAlert alert;
    private Point? chartPointer;

    public MetricCard(string title, string unit, Color accent)
    {
        this.title = title;
        this.unit = unit;
        this.accent = accent;
        readingLabel = unit == "%" ? "USAGE" : "TEMPERATURE";
        AccessibleName = title;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        if (unit == "°C")
        {
            animationTimer = new() { Interval = 16 };
            animationTimer.Tick += (_, _) =>
            {
                if (TransitionProgress(ReadingTransitionMilliseconds) >= 1)
                    animationTimer.Stop();
                Invalidate();
            };
        }
    }

    public void SetReading(float? next, string deviceName, string detailText, TemperatureAlert temperatureAlert = TemperatureAlert.Normal)
    {
        var now = Stopwatch.GetTimestamp();
        if (animationTimer is not null)
        {
            var progress = TransitionProgress(ChartTransitionMilliseconds);
            var current = DisplayedValue(TransitionProgress(ReadingTransitionMilliseconds), transitionFrom);
            if (device == deviceName && current is float from && next is float to &&
                float.IsFinite(from) && float.IsFinite(to))
            {
                previousRange = ChartRange(progress);
                chartTransitionFrom = DisplayedValue(progress, chartTransitionFrom) ?? from;
                transitionFrom = from;
                transitionStarted = now;
                previousSampleTime = history.Last().Timestamp;
                animationTimer.Start();
            }
            else
                animationTimer.Stop();
        }
        if (device != deviceName)
            history.Clear();
        while (history.TryPeek(out var sample) && Stopwatch.GetElapsedTime(sample.Timestamp, now).TotalSeconds > HistorySeconds)
            history.Dequeue();
        history.Enqueue((now, DateTime.Now, next));

        value = next;
        device = deviceName;
        detail = detailText;
        alert = temperatureAlert;
        UpdateAccessibleDescription();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            animationTimer?.Dispose();
        base.Dispose(disposing);
    }

    private float CardScale
    {
        get
        {
            var width = Parent is TableLayoutPanel row
                ? row.Controls.OfType<MetricCard>().Min(card => card.Width)
                : Width;
            return Math.Clamp(Math.Min(width / 274f, Height / 365f), .38f, 2.15f);
        }
    }

    private RectangleF ChartBounds(float scale) =>
        new(19 * scale, 225 * scale, Width - 38 * scale, Height - 266 * scale);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var chart = ChartBounds(CardScale);
        Point? pointer = chart.Height > 8 && chart.Contains(e.X, e.Y) ? e.Location : null;
        if (chartPointer == pointer)
            return;

        chartPointer = pointer;
        InvalidateChart(chart);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (chartPointer is null)
            return;

        chartPointer = null;
        InvalidateChart(ChartBounds(CardScale));
    }

    private void InvalidateChart(RectangleF chart) =>
        Invalidate(Rectangle.Ceiling(RectangleF.Inflate(chart, 10, 10)));

    private double TransitionProgress(double durationMilliseconds)
    {
        if (animationTimer?.Enabled != true)
            return 1;

        var elapsed = Stopwatch.GetElapsedTime(transitionStarted).TotalMilliseconds;
        var progress = Math.Min(elapsed / durationMilliseconds, 1);
        return progress * progress * (3 - 2 * progress);
    }

    private float? DisplayedValue(double progress, float from) =>
        progress < 1 && value is float target
            ? from + (target - from) * (float)progress
            : value;

    public void SetTemperaturePreview(float? simulatedTemperature)
    {
        if (previewTemperature == simulatedTemperature)
            return;
        previewTemperature = simulatedTemperature;
        UpdateAccessibleDescription();
        Invalidate();
    }

    private void UpdateAccessibleDescription()
    {
        if (previewTemperature is float simulated)
        {
            AccessibleDescription = $"Test only, simulated critical temperature {FormatReading(simulated)}";
            return;
        }
        AccessibleDescription = $"{device}, {readingLabel.ToLowerInvariant()} {(value is float measurement ? FormatReading(measurement) : "unavailable")}, {detail}";
        if (alert != TemperatureAlert.Normal)
            AccessibleDescription += alert == TemperatureAlert.Critical ? ", critical temperature" : ", high temperature";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 35 || Height < 45)
            return;

        var canvas = e.Graphics;
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        var scale = CardScale;
        float pad = 19 * scale;
        float bodyWidth = Width - 2 * pad;
        using var outline = CardOutline(Width - 1f, Height - 1f, 16 * scale);
        using var fill = new LinearGradientBrush(ClientRectangle, Color.FromArgb(22, 35, 52), Color.FromArgb(10, 17, 29), 70f);
        using var border = new Pen(Color.FromArgb(100, accent));
        using var highlight = new Pen(accent, Math.Max(1.5f, 2 * scale));
        canvas.FillPath(fill, outline);
        canvas.DrawPath(border, outline);
        canvas.DrawLine(highlight, pad, 2 * scale, pad + 47 * scale, 2 * scale);

        DrawText(canvas, title, accent, 18 * scale, FontStyle.Bold,
            new(pad, 17 * scale, bodyWidth, 28 * scale));
        DrawText(canvas, device, Subtle, 13 * scale, FontStyle.Regular,
            new(pad, 50 * scale, bodyWidth, 26 * scale));
        DrawText(canvas, previewTemperature.HasValue ? "SIMULATED TEMPERATURE" : readingLabel, Subtle, 10.5f * scale, FontStyle.Bold,
            new(pad, 88 * scale, bodyWidth, 18 * scale));
        var shownAlert = previewTemperature.HasValue ? TemperatureAlert.Critical : alert;
        var readingColor = shownAlert switch
        {
            TemperatureAlert.Warning => Color.FromArgb(255, 116, 126),
            TemperatureAlert.Critical => Color.FromArgb(255, 73, 98),
            _ => TextColor
        };
        var progress = TransitionProgress(ChartTransitionMilliseconds);
        var displayedValue = DisplayedValue(TransitionProgress(ReadingTransitionMilliseconds), transitionFrom);
        DrawText(canvas, (previewTemperature ?? displayedValue) is float measurement ? FormatReading(measurement) : "—", readingColor,
            46 * scale, FontStyle.Bold, new(pad, 106 * scale, bodyWidth, 65 * scale));
        DrawText(canvas, detail, accent, 12 * scale, FontStyle.Regular,
            new(pad, 173 * scale, bodyWidth, 25 * scale));

        var chart = ChartBounds(scale);
        if (chart.Height > 8)
        {
            DrawHistory(canvas, chart, scale, progress, DisplayedValue(progress, chartTransitionFrom));
            DrawText(canvas, "LAST 60 SECONDS", Subtle, 10.5f * scale, FontStyle.Bold,
                new(pad, chart.Bottom + 10 * scale, bodyWidth, 20 * scale));
        }
    }

    internal static GraphicsPath CardOutline(float width, float height, float corner)
    {
        var path = new GraphicsPath();
        PointF[] points = [new(0, 0), new(width - corner, 0), new(width, corner),
            new(width, height), new(corner, height), new(0, height - corner)];
        path.AddPolygon(points);
        return path;
    }

    private void DrawHistory(Graphics canvas, RectangleF chart, float scale, double progress, float? displayedValue)
    {
        using var well = new SolidBrush(Color.FromArgb(83, 5, 11, 22));
        using var grid = new Pen(Color.FromArgb(54, 129, 152, 179));
        using var trend = new Pen(accent, Math.Max(1.4f, 2 * scale)) { LineJoin = LineJoin.Round };
        using var dot = new SolidBrush(accent);
        canvas.FillRectangle(well, chart);
        for (var row = 0; row <= 4; row++)
        {
            var y = chart.Top + chart.Height * row / 4;
            canvas.DrawLine(grid, chart.Left, y, chart.Right, y);
        }
        for (var column = 0; column <= 6; column++)
        {
            var x = chart.Left + chart.Width * column / 6;
            canvas.DrawLine(grid, x, chart.Top, x, chart.Bottom);
        }

        if (history.Count == 0)
            return;

        var (min, max) = ChartRange(progress);
        var latestTimestamp = history.Last().Timestamp;
        var now = progress < 1
            ? previousSampleTime + (long)((latestTimestamp - previousSampleTime) * progress)
            : latestTimestamp;
        using var area = new LinearGradientBrush(chart, Color.FromArgb(80, accent), Color.FromArgb(0, accent), 90f);
        var segment = new List<PointF>();
        var pointer = chartPointer is Point position && chart.Contains(position.X, position.Y) ? position : (Point?)null;
        var nearestDistance = float.PositiveInfinity;
        (float X, float? Y, DateTime RecordedAt, float? Value) selected = default;
        float SampleX(long timestamp)
        {
            var fraction = Math.Clamp(1 - Stopwatch.GetElapsedTime(timestamp, now).TotalSeconds / HistorySeconds, 0, 1);
            return chart.Left + chart.Width * (float)fraction;
        }

        foreach (var sample in history)
        {
            var isLatest = sample.Timestamp == latestTimestamp;
            var timestamp = isLatest ? now : sample.Timestamp;
            var x = SampleX(timestamp);
            float? y = null;
            if ((isLatest ? displayedValue : sample.Value) is float pointValue)
            {
                var relative = Math.Clamp((pointValue - min) / (max - min), 0, 1);
                y = chart.Bottom - chart.Height * (float)relative;
                segment.Add(new(x, y.Value));
            }
            else
            {
                DrawSegment(canvas, segment, chart.Bottom, area, trend, dot);
                segment.Clear();
            }

            if (pointer is Point cursor)
            {
                var distance = Math.Abs(cursor.X - x);
                if (distance <= nearestDistance)
                {
                    nearestDistance = distance;
                    selected = (x, y, sample.RecordedAt, sample.Value);
                }
            }
        }
        DrawSegment(canvas, segment, chart.Bottom, area, trend, dot);

        if (pointer is Point hover && hover.X >= SampleX(history.Peek().Timestamp) - 4 * scale)
            DrawChartHover(canvas, chart, scale, selected.X, selected.Y, selected.RecordedAt, selected.Value);
    }

    private void DrawChartHover(Graphics canvas, RectangleF chart, float scale, float x, float? y,
        DateTime recordedAt, float? measurement)
    {
        using var guide = new Pen(Color.FromArgb(180, accent));
        canvas.DrawLine(guide, x, chart.Top, x, chart.Bottom);
        if (y is float pointY)
        {
            var radius = Math.Max(2, 3.5f * scale);
            using var marker = new SolidBrush(TextColor);
            canvas.FillEllipse(marker, x - radius, pointY - radius, 2 * radius, 2 * radius);
        }

        var reading = measurement is float current ? FormatReading(current) : "Unavailable";
        var label = $"{recordedAt:HH:mm:ss}  ·  {reading}";
        var fontSize = Math.Max(8, 12 * scale);
        using var font = new Font("Bahnschrift", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        var textSize = TextRenderer.MeasureText(label, font, Size.Empty,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        var padding = Math.Max(3, 5 * scale);
        var width = Math.Min(chart.Width, textSize.Width + 2 * padding);
        var height = Math.Min(chart.Height, textSize.Height + 2 * padding);
        var left = x + padding + width <= chart.Right ? x + padding : x - padding - width;
        var bounds = new RectangleF(Math.Clamp(left, chart.Left, chart.Left + (chart.Width - width)), chart.Top, width, height);
        using var background = new SolidBrush(Color.FromArgb(10, 17, 29));
        canvas.FillRectangle(background, bounds);
        bounds.Inflate(-padding, 0);
        DrawText(canvas, label, TextColor, fontSize, FontStyle.Bold, bounds);
    }

    private string FormatReading(float measurement) => $"{measurement:0} {unit}";

    private (double Min, double Max) ChartRange(double progress)
    {
        if (unit == "%")
            return (0, 100);

        var highest = history.Max(sample => sample.Value) ?? 0;
        var lowest = history.Min(sample => sample.Value) ?? 0;
        var min = Math.Max(0, Math.Floor(lowest / 10 - 1) * 10);
        var max = Math.Max(min + 30, Math.Ceiling(highest / 10 + 1) * 10);
        return progress < 1
            ? (previousRange.Min + (min - previousRange.Min) * progress,
                previousRange.Max + (max - previousRange.Max) * progress)
            : (min, max);
    }

    private static void DrawSegment(Graphics canvas, List<PointF> points, float baseline, Brush fill, Pen line, Brush dot)
    {
        if (points.Count == 0)
            return;
        if (points.Count > 1)
        {
            PointF[] polygon = [new(points[0].X, baseline), .. points, new(points[^1].X, baseline)];
            canvas.FillPolygon(fill, polygon);
            canvas.DrawLines(line, points.ToArray());
        }
        var point = points[^1];
        var radius = line.Width * 1.25f;
        canvas.FillEllipse(dot, point.X - radius, point.Y - radius, 2 * radius, 2 * radius);
    }

    private static void DrawText(Graphics canvas, string text, Color color, float size, FontStyle style,
        RectangleF bounds)
    {
        using var font = new Font("Bahnschrift", size, style, GraphicsUnit.Pixel);
        TextRenderer.DrawText(canvas, text, font, Rectangle.Round(bounds), color,
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
    }
}
