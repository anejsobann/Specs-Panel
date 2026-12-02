namespace SpecsPanel;

internal sealed class DashboardGrid : DataGridView
{
    private int wheelRemainder;

    public DashboardGrid() => DoubleBuffered = true;

    private int ScrollRange => Math.Max(0,
        VerticalScrollBar.Maximum - VerticalScrollBar.LargeChange + 1 - VerticalScrollBar.Minimum);

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!VerticalScrollBar.Visible || ModifierKeys != Keys.None)
        {
            base.OnMouseWheel(e);
            return;
        }

        if (e is HandledMouseEventArgs handled)
            handled.Handled = true;

        wheelRemainder += e.Delta;
        var rows = wheelRemainder / SystemInformation.MouseWheelScrollDelta;
        wheelRemainder %= SystemInformation.MouseWheelScrollDelta;
        if (rows != 0 && SystemInformation.MouseWheelScrollLines != 0)
            ScrollTo(FirstDisplayedScrollingRowIndex - rows);
    }

    private void ScrollTo(int target)
    {
        var current = FirstDisplayedScrollingRowIndex;
        if (current < 0)
            return;

        var first = VerticalScrollBar.Minimum;
        var last = Math.Clamp(first + ScrollRange, first, RowCount - 1);
        var next = Math.Clamp(target, first, last);
        if (next != current)
            FirstDisplayedScrollingRowIndex = next;
    }

    public Control CreateThemedView(Color accent)
    {
        var host = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        var nativeBar = VerticalScrollBar;
        var scrollbar = new ThemedScrollBar(this, nativeBar, accent);
        host.Controls.Add(this);
        host.Controls.Add(scrollbar);
        scrollbar.BringToFront();

        void UpdateBounds()
        {
            scrollbar.Bounds = nativeBar.Bounds;
            scrollbar.Visible = nativeBar.Visible;
            scrollbar.Invalidate();
        }

        nativeBar.LocationChanged += (_, _) => UpdateBounds();
        nativeBar.SizeChanged += (_, _) => UpdateBounds();
        nativeBar.VisibleChanged += (_, _) => UpdateBounds();
        nativeBar.ValueChanged += (_, _) => scrollbar.Invalidate();
        Layout += (_, _) => UpdateBounds();
        RowsAdded += (_, _) => scrollbar.Invalidate();
        RowsRemoved += (_, _) => scrollbar.Invalidate();
        UpdateBounds();
        return host;
    }

    private sealed class ThemedScrollBar : Control
    {
        private readonly DashboardGrid grid;
        private readonly ScrollBar nativeBar;
        private readonly Color accent;
        private (int Y, int Row, double RowsPerPixel)? drag;
        private bool hovered;

        public ThemedScrollBar(DashboardGrid grid, ScrollBar nativeBar, Color accent)
        {
            this.grid = grid;
            this.nativeBar = nativeBar;
            this.accent = accent;
            TabStop = false;
            BackColor = Color.FromArgb(11, 19, 31);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        private Rectangle Track => Rectangle.Inflate(ClientRectangle, -Math.Max(2, Width / 4), -2);

        private Rectangle Thumb
        {
            get
            {
                var track = Track;
                var range = grid.ScrollRange;
                if (track.Height <= 0 || range == 0)
                    return Rectangle.Empty;

                var page = Math.Max(1, nativeBar.LargeChange);
                var height = Math.Clamp((int)(track.Height * ((double)page / (range + page))),
                    Math.Min(track.Height, 24 * DeviceDpi / 96), track.Height);
                var fraction = Math.Clamp((double)(nativeBar.Value - nativeBar.Minimum) / range, 0, 1);
                return new Rectangle(track.Left, track.Top + (int)Math.Round((track.Height - height) * fraction),
                    track.Width, height);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var trackBrush = new SolidBrush(Color.FromArgb(26, 40, 58));
            e.Graphics.FillRectangle(trackBrush, Track);
            var thumb = Thumb;
            if (thumb.IsEmpty)
                return;

            using var thumbBrush = new SolidBrush(hovered || drag.HasValue
                ? accent : Color.FromArgb(145, accent));
            e.Graphics.FillRectangle(thumbBrush, thumb);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var thumb = Thumb;
            if (e.Button != MouseButtons.Left || thumb.IsEmpty)
                return;

            grid.Focus();
            if (e.Y >= thumb.Top && e.Y < thumb.Bottom)
            {
                var travel = Math.Max(1, Track.Height - thumb.Height);
                var rowsPerPixel = Math.Min((double)grid.ScrollRange / travel, 96.0 / (3 * DeviceDpi));
                drag = (e.Y, grid.FirstDisplayedScrollingRowIndex, rowsPerPixel);
                Capture = true;
                Invalidate();
            }
            else
                grid.ScrollTo(grid.FirstDisplayedScrollingRowIndex +
                    (e.Y < thumb.Top ? -1 : 1) * Math.Min(3, nativeBar.LargeChange));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag is not { } start)
                return;

            var rows = (int)Math.Round((e.Y - start.Y) * start.RowsPerPixel);
            grid.ScrollTo(start.Row + rows);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
                Capture = false;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture)
                return;

            drag = null;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e) => grid.OnMouseWheel(e);

    }
}
