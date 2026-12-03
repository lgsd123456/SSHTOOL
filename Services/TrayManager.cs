using System;
using System.Drawing;
using System.Windows;
using System.Windows.Forms;

namespace KiroSSH.Services
{
    public class TrayManager : IDisposable
    {
        private readonly Window _window;
        private readonly Action _exit;
        private NotifyIcon _icon;
        private bool _balloonShown;

        public TrayManager(Window window, Action exit)
        {
            _window = window;
            _exit = exit;
            _icon = new NotifyIcon { Text = "KiroSSH", Icon = SystemIcons.Application, Visible = false };
            try
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath))
                {
                    var extracted = Icon.ExtractAssociatedIcon(exePath);
                    if (extracted != null) _icon.Icon = extracted;
                }
            }
            catch
            {
                // Keep the default icon.
            }
            _icon.DoubleClick += (s, e) => ShowWindow();
            RebuildMenu();
        }

        public bool IsInTray => _icon != null && _icon.Visible;

        public void RebuildMenu()
        {
            if (_icon == null) return;
            var menu = new ContextMenuStrip();
            menu.Items.Add(Lang.Get("tray.show"), null, (s, e) => ShowWindow());
            menu.Items.Add(Lang.Get("tray.exit"), null, (s, e) => _exit?.Invoke());
            var old = _icon.ContextMenuStrip;
            _icon.ContextMenuStrip = menu;
            old?.Dispose();
        }

        public void MinimizeToTray()
        {
            _window.Hide();
            _icon.Visible = true;
            if (!_balloonShown)
            {
                _balloonShown = true;
                _icon.ShowBalloonTip(2000, "KiroSSH", Lang.Get("tray.minimized"), ToolTipIcon.Info);
            }
        }

        public void ShowWindow()
        {
            if (_icon != null) _icon.Visible = false;
            _window.Show();
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Activate();
        }

        public void Dispose()
        {
            if (_icon == null) return;
            _icon.Visible = false;
            _icon.ContextMenuStrip?.Dispose();
            _icon.Dispose();
            _icon = null;
        }
    }
}
