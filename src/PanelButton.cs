using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace PanelPilot;

internal enum Symbol { Tab, Back, Next, Reload, Exit }

internal sealed class PanelButton : Button
{
    internal static readonly Color Accent = Color.FromArgb(85, 229, 198);
    readonly Symbol symbol;
    bool hover;
    internal string? OriginLabel;
    internal bool CloseChild;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Current { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int Number { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal PanelState State { get; set; } = PanelState.Ready;

    internal PanelButton(string title, Symbol symbol)
    {
        this.symbol = symbol;
        Text = AccessibleName = title;
        Cursor = Cursors.Hand;
        UseMnemonic = false;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        DoubleBuffered = true;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent!.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float unit = Height / 42f;
        int Px(int n) => (int)Math.Round(n * unit);
        Color ink = !Enabled ? Color.FromArgb(75, 92, 107) :
            Current ? Accent : Color.FromArgb(216, 228, 238);
        Color fill = Current ? Color.FromArgb(20, 61, 64) :
            hover && Enabled ? (symbol == Symbol.Exit ? Color.FromArgb(135, 49, 59) : Color.FromArgb(46, 65, 81)) :
            symbol == Symbol.Tab ? Color.FromArgb(26, 39, 53) : Parent.BackColor;
        using var brush = new SolidBrush(fill);
        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        if (rect.Width < 2 || rect.Height < 2) return;
        var radius = new Size(Px(8), Px(8));
        g.FillRoundedRectangle(brush, rect, radius);
        if (Current || (Focused && ShowFocusCues))
        {
            using var border = new Pen(Current ? Accent : Color.White, unit);
            g.DrawRoundedRectangle(border, rect, radius);
        }
        if (symbol == Symbol.Tab)
        {
            using var label = new Font("Segoe UI", 14 * unit, FontStyle.Bold, GraphicsUnit.Pixel);
            using var number = new Font("Consolas", 12 * unit, FontStyle.Bold, GraphicsUnit.Pixel);
            var (mark, color) = State switch
            {
                PanelState.Loading => ("…", Color.LightSteelBlue),
                PanelState.Blocked => ("×", Color.FromArgb(255, 185, 90)),
                PanelState.Failed => ("!", Color.Salmon),
                _ => (Number.ToString("00"), Current ? Accent : Color.FromArgb(146, 169, 191))
            };
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, mark, number, new Rectangle(Px(6), 0, Px(28), Height),
                color, flags | TextFormatFlags.HorizontalCenter);
            bool showSite = OriginLabel != null && (Current || State == PanelState.Blocked);
            TextRenderer.DrawText(g, Text, label, new Rectangle(Px(38), 0, Width - Px(46), showSite ? Px(25) : Height),
                ink, flags | TextFormatFlags.EndEllipsis);
            if (showSite)
            {
                using var detail = new Font("Segoe UI", 10 * unit, FontStyle.Regular, GraphicsUnit.Pixel);
                var name = OriginLabel!.StartsWith("https://", StringComparison.Ordinal) ? OriginLabel[8..] : OriginLabel;
                if (State == PanelState.Blocked) name = "Gesperrt · " + name;
                TextRenderer.DrawText(g, name, detail, new Rectangle(Px(8), Px(22), Width - Px(16), Px(15)),
                    State == PanelState.Blocked ? Color.Orange : Color.LightSteelBlue, flags | TextFormatFlags.EndEllipsis);
            }
            return;
        }
        g.TranslateTransform(Width / 2f, Height / 2f);
        g.ScaleTransform(unit, unit);
        using var pen = new Pen(ink, 1.9f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        switch (symbol)
        {
            case Symbol.Reload when CloseChild:
                g.DrawLine(pen, -9, 0, 9, 0);
                g.DrawLines(pen, new Point[] { new(-2, -7), new(-9, 0), new(-2, 7) });
                break;
            case Symbol.Reload:
                g.DrawArc(pen, -8, -8, 16, 16, -42, 298);
                g.DrawLines(pen, new Point[] { new(1, -5), new(7, -5), new(7, -11) });
                break;
            case Symbol.Exit:
                g.DrawLine(pen, -6, -6, 6, 6);
                g.DrawLine(pen, 6, -6, -6, 6);
                break;
            default:
                int d = symbol == Symbol.Next ? 1 : -1;
                g.DrawLines(pen, new Point[] { new(-3 * d, -7), new(4 * d, 0), new(-3 * d, 7) });
                break;
        }
    }
}
