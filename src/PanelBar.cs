using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;

namespace PanelPilot;

internal sealed class PanelBar : Form
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    readonly FirefoxHost host;
    readonly PanelSession session;
    readonly Configuration config;
    readonly PanelButton[] tabs;
    readonly PanelButton back, next, reload, exit;
    readonly Icon appIcon = new(typeof(PanelBar), "PanelPilot.ico");
    readonly ToolTip tips = new();
    readonly System.Windows.Forms.Timer heartbeat = new() { Interval = 240 };
    int first, capacity = 1, active = -1;
    float scale;
    bool showWordmark;

    public PanelBar(FirefoxHost host, PanelSession session, Configuration config)
    {
        this.host = host;
        this.session = session;
        this.config = config;
        Text = "PanelPilot";
        Icon = appIcon;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = true;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(16, 25, 35);

        tabs = config.Panels.Select((panel, i) =>
        {
            var button = AddButton(panel.Name, Symbol.Tab, () => ExecuteAsync(() => session.SelectAsync(i)));
            button.Number = i + 1;
            return button;
        }).ToArray();
        back = AddButton("Vorherige Panels", Symbol.Back, () => Page(-1));
        next = AddButton("Weitere Panels", Symbol.Next, () => Page(1));
        reload = AddButton("Startseite des Panels neu laden", Symbol.Reload,
            () => ExecuteAsync(() => session.ReloadAsync(session.Active)));
        exit = AddButton("PanelPilot beenden", Symbol.Exit, () =>
        {
            if (MessageBox.Show(this, "Alle Panels schließen?", "PanelPilot",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                Close();
            return Task.CompletedTask;
        });
        heartbeat.Tick += (_, _) => RefreshPanels();
    }

    public void ShowAboveFirefox()
    {
        if (config.Monitor is int monitor)
        {
            var screens = Screen.AllScreens;
            if (monitor < 1 || monitor > screens.Length)
                throw new InvalidDataException($"„monitor“ muss zwischen 1 und {screens.Length} liegen.");
            var area = screens[monitor - 1].Bounds;
            if (!SetWindowPos(host.Window, IntPtr.Zero, area.X, area.Y, area.Width, area.Height, 0x0014))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        PositionBar();
        // A visible, unowned top-level window is discoverable via Process.MainWindowHandle.
        // SimulatorSeatControl can now focus PanelPilot.exe, even with other Firefox windows.
        Show();
        RefreshPanels();
        heartbeat.Start();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        // Let the activating application finish its SetForegroundWindow first.
        if (IsHandleCreated) BeginInvoke(SyncWindows);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (host is not null && WindowState == FormWindowState.Minimized && !IsIconic(host.Window))
            ShowWindowAsync(host.Window, 6); // SW_MINIMIZE
    }

    void SyncWindows()
    {
        if (IsDisposed || !IsHandleCreated || !host.Running || !Enabled) return;
        var foreground = GetForegroundWindow();
        if (foreground == Handle && WindowState != FormWindowState.Minimized)
        {
            // A pointer press on the toolbar can also activate it. Let the
            // button receive the corresponding release before moving focus.
            if (Control.MouseButtons != MouseButtons.None) return;
            // SW_RESTORE is asynchronous. Do not send focus to the still
            // minimized browser or mirror that transient state onto the bar.
            if (IsIconic(host.Window))
            {
                ShowWindowAsync(host.Window, 9);
                return;
            }
            SetForegroundWindow(host.Window);
            foreground = GetForegroundWindow();
        }
        if (foreground == host.Window)
        {
            if (IsIconic(host.Window)) return;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            // Firefox's fullscreen window may itself sit in the topmost band.
            // Keep the bar there only while this particular kiosk has the focus.
            if (!TopMost) TopMost = true;
            else if (GetAncestor(WindowFromPoint(new Point(Left + 5, Top + 5)), 2) == host.Window)
            {
                // A fullscreen transition can reorder two topmost windows
                // after the bar has already been restored. Keep keyboard focus.
                const uint noSize = 1, noMove = 2, noActivate = 16;
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, noSize | noMove | noActivate);
            }
        }
        else
        {
            if (TopMost) TopMost = false;
            if (IsIconic(host.Window) && foreground != Handle && WindowState != FormWindowState.Minimized)
                WindowState = FormWindowState.Minimized;
        }
    }

    // The pipe runs off the UI thread. Never activate the toolbar to select a tab.
    internal Task SelectRemoteAsync(int index) => InvokeAsync(async (CancellationToken token) =>
    {
        if (!Enabled || session.Closed) throw new InvalidOperationException();
        var previous = GetForegroundWindow();
        try { await session.SelectAsync(index); }
        finally
        {
            // Firefox may raise its kiosk on browsingContext.activate. Respect a
            // third window if the user has since changed the foreground app.
            if (previous != IntPtr.Zero && previous != host.Window && previous != Handle &&
                GetForegroundWindow() == host.Window && !IsIconic(previous))
                SetForegroundWindow(previous);
            if (!IsDisposed) RefreshPanels();
        }
    });

    async Task ExecuteAsync(Func<Task> action)
    {
        try
        {
            await action();
            if (!IsDisposed) RefreshPanels();
        }
        catch (Exception ex)
        {
            if (!IsDisposed && host.Running) session.Error = ex;
        }
    }

    PanelButton AddButton(string title, Symbol symbol, Func<Task> click)
    {
        var b = new PanelButton(title, symbol);
        b.Click += async (_, _) => await click();
        Controls.Add(b);
        tips.SetToolTip(b, title);
        return b;
    }

    Task Page(int direction)
    {
        first = Math.Clamp(first + direction * capacity, 0, (tabs.Length - 1) / capacity * capacity);
        LayoutBar();
        return Task.CompletedTask;
    }

    void RefreshPanels()
    {
        if (!host.Running || session.Closed || session.Error is not null)
        {
            Close();
            return;
        }
        SyncWindows();
        if (WindowState == FormWindowState.Minimized) return;
        PositionBar();
        if (active != session.Active)
        {
            active = session.Active;
            first = active / capacity * capacity;
            LayoutBar();
        }
        bool returnToPanel = session.Child(active) != null;
        if (reload.CloseChild != returnToPanel)
        {
            reload.CloseChild = returnToPanel;
            reload.AccessibleName = returnToPanel ? "Zusatzfenster schließen und zum Panel zurückkehren" : reload.Text;
            tips.SetToolTip(reload, reload.AccessibleName);
            reload.Invalidate();
        }
        for (int i = 0; i < tabs.Length; i++)
        {
            var state = session.State(i);
            var b = tabs[i];
            string? site = state == PanelState.Blocked ? session.DeniedOrigin(i) :
                config.Panels[i].Mode == "strict" ? null : session.Origin(i);
            if (b.Current == (active == i) && b.State == state && b.OriginLabel == site) continue;
            b.Current = active == i;
            b.State = state;
            b.OriginLabel = site;
            b.AccessibleName = b.Text + (site == null ? "" : " · " + site) + (state switch
            {
                PanelState.Loading => " · Lädt …",
                PanelState.Blocked => " · Ziel gesperrt",
                PanelState.Failed => " · Laden fehlgeschlagen",
                _ => ""
            });
            tips.SetToolTip(b, b.AccessibleName);
            b.Invalidate();
        }
    }

    int Px(int units) => (int)Math.Round(units * scale);

    void PositionBar()
    {
        var area = Screen.FromHandle(host.Window).Bounds;
        var dpi = GetDpiForWindow(host.Window);
        if (dpi == 0) return;
        scale = dpi / 96f;
        var target = new Rectangle(area.X, area.Y, area.Width, Px(FirefoxHost.BarHeight));
        if (Bounds == target && capacity > 0) return;
        Bounds = target;
        LayoutBar();
    }

    void LayoutBar()
    {
        int pad = Px(5), side = Height - 2 * pad;
        showWordmark = Width >= Px(710);
        int x = showWordmark ? Px(159) : Px(52);
        int limit = Width - 2 * (side + pad) - pad;
        exit.Bounds = new Rectangle(Width - side - pad, pad, side, side);
        reload.Bounds = new Rectangle(exit.Left - side - pad, pad, side, side);
        bool overflow = tabs.Length * Px(132) > limit - x;
        back.Visible = next.Visible = overflow;
        if (overflow)
        {
            back.Bounds = new Rectangle(x, pad, side, side);
            x += side + pad;
            limit -= side + pad;
            next.Bounds = new Rectangle(limit, pad, side, side);
        }
        int count = Math.Max(1, (limit - x) / Px(132));
        if (capacity != count)
        {
            capacity = count;
            first = session.Active / capacity * capacity;
        }
        back.Enabled = first > 0;
        next.Enabled = first + capacity < tabs.Length;
        int cell = Math.Min(Px(192), (limit - x) / Math.Min(capacity, tabs.Length));
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i].Visible = i >= first && i < first + capacity;
            if (tabs[i].Visible)
                tabs[i].Bounds = new Rectangle(x + (i - first) * cell, pad, cell - pad, side);
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(scale, scale);
        using var accent = new SolidBrush(PanelButton.Accent);
        g.FillPolygon(accent, new Point[] { new(13, 30), new(40, 12), new(32, 40), new(26, 29) });
        using var cut = new Pen(BackColor, 2);
        g.DrawLine(cut, 24, 31, 34, 20);
        g.ResetTransform();
        if (showWordmark)
        {
            using var font = new Font("Segoe UI", 15 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            TextRenderer.DrawText(g, "PanelPilot", font, new Rectangle(Px(48), 0, Px(104), Height),
                Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { heartbeat.Dispose(); tips.Dispose(); appIcon.Dispose(); }
        base.Dispose(disposing);
    }
}
