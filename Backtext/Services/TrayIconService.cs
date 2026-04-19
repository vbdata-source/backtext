using System;
using System.Drawing;
using System.Windows.Forms;

namespace Backtext.Services;

/// <summary>
/// Einfacher System-Tray-Icon via WinForms NotifyIcon. Rechtsklick = Kontextmenü.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _icon;

    public TrayIconService(
        Action onOpenSettings,
        Action onOpenHistory,
        Action onReplayLast, Func<bool> hasLastAudio,
        Action onCopyLastText, Func<bool> hasLastText,
        Action onExit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Einstellungen öffnen", null, (_, _) => onOpenSettings());
        menu.Items.Add("Verlauf", null, (_, _) => onOpenHistory());

        // Puffer-abhängige Einträge: werden nur angezeigt, wenn etwas im Puffer liegt.
        var sepBuffer = new ToolStripSeparator();
        var replayItem = new ToolStripMenuItem("🔊 Letzte Sprachausgabe wiederholen", null, (_, _) => onReplayLast());
        var copyItem   = new ToolStripMenuItem("📋 Letzten Text in Zwischenablage kopieren", null, (_, _) => onCopyLastText());
        menu.Items.Add(sepBuffer);
        menu.Items.Add(replayItem);
        menu.Items.Add(copyItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => onExit());

        menu.Opening += (_, _) =>
        {
            bool audio = false, text = false;
            try { audio = hasLastAudio(); } catch { }
            try { text  = hasLastText();  } catch { }
            replayItem.Visible = audio;
            copyItem.Visible = text;
            // Separator nur dann, wenn mindestens ein Puffer-Eintrag sichtbar ist.
            sepBuffer.Visible = audio || text;
        };

        _icon = new NotifyIcon
        {
            Icon = BuildIcon(),
            Text = "Backtext – Speech to Text",
            ContextMenuStrip = menu,
            Visible = false
        };
        _icon.DoubleClick += (_, _) => onOpenSettings();
    }

    public void Show() => _icon.Visible = true;

    public void Notify(string title, string text, ToolTipIcon icon = ToolTipIcon.Info)
    {
        try { _icon.ShowBalloonTip(2000, title, text, icon); } catch { }
    }

    private static Icon BuildIcon()
    {
        // Kleines 32x32 Mikro-Icon programmatisch gezeichnet, um keine externe Asset-Datei zu brauchen.
        var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bg = new SolidBrush(Color.FromArgb(255, 79, 140, 255));
            g.FillEllipse(bg, 1, 1, 30, 30);

            using var mic = new SolidBrush(Color.White);
            // Mic-Kapsel
            g.FillRoundedRect(mic, new RectangleF(12, 7, 8, 13), 4);
            // Mic-Bügel
            using var stand = new Pen(Color.White, 2);
            g.DrawArc(stand, 9, 13, 14, 10, 0, 180);
            g.DrawLine(stand, 16, 23, 16, 26);
            g.DrawLine(stand, 13, 26, 19, 26);
        }

        IntPtr hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    public void Dispose()
    {
        try { _icon.Visible = false; } catch { }
        try { _icon.Dispose(); } catch { }
    }
}

internal static class GraphicsExtensions
{
    // Kleine Helper-Extension für abgerundete Rechtecke (gibt es in WinForms nicht out-of-the-box).
    public static void FillRoundedRect(this Graphics g, Brush brush, RectangleF r, float radius)
    {
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddArc(r.X, r.Y, radius * 2, radius * 2, 180, 90);
        path.AddArc(r.Right - radius * 2, r.Y, radius * 2, radius * 2, 270, 90);
        path.AddArc(r.Right - radius * 2, r.Bottom - radius * 2, radius * 2, radius * 2, 0, 90);
        path.AddArc(r.X, r.Bottom - radius * 2, radius * 2, radius * 2, 90, 90);
        path.CloseFigure();
        g.FillPath(brush, path);
    }
}
