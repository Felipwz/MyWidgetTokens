using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Pill.Core;

namespace Pill.App;

sealed class TrayIcon : IDisposable
{
    static readonly int[] OpacityChoices = [60, 70, 85, 100];

    readonly NotifyIcon _icon;
    readonly Icon _image;

    public TrayIcon(PillSettings settings, Action refresh, Action<double> setOpacity,
        Action<bool> setLocked, Action exit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Atualizar agora", null, (_, _) => refresh());

        var opacity = new ToolStripMenuItem("Opacidade");
        foreach (var pct in OpacityChoices)
        {
            var value = pct / 100.0;
            var item = new ToolStripMenuItem($"{pct}%");
            item.Click += (_, _) => setOpacity(value);
            opacity.DropDownItems.Add(item);
        }
        opacity.DropDownOpening += (_, _) =>
        {
            for (int i = 0; i < OpacityChoices.Length; i++)
                ((ToolStripMenuItem)opacity.DropDownItems[i]).Checked =
                    Math.Abs(settings.Opacity - OpacityChoices[i] / 100.0) < 0.001;
        };
        menu.Items.Add(opacity);

        var locked = new ToolStripMenuItem("Fixar posição") { CheckOnClick = true, Checked = settings.Locked };
        locked.CheckedChanged += (_, _) => setLocked(locked.Checked);
        menu.Items.Add(locked);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => exit());

        _image = DrawIcon();
        _icon = new NotifyIcon
        {
            Icon = _image,
            Text = "MyWidgetTokens",
            ContextMenuStrip = menu,
            Visible = true,
        };
    }

    /// <summary>Dark circle with a green dot, drawn at runtime (no binary asset in the repo).</summary>
    static Icon DrawIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var background = new SolidBrush(Color.FromArgb(32, 32, 32));
            g.FillEllipse(background, 1, 1, 30, 30);
            using var dot = new SolidBrush(Color.FromArgb(0x4A, 0xDE, 0x80));
            g.FillEllipse(dot, 10, 10, 12, 12);
        }
        return Icon.FromHandle(bitmap.GetHicon());
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _image.Dispose();
    }
}
