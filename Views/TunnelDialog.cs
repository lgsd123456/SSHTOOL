using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KiroSSH.Models;
using KiroSSH.Services;

namespace KiroSSH.Views
{
    // Manages the saved port-forwarding rules of a session and the tunnels running on its connection.
    public class TunnelDialog : Window
    {
        private sealed class Row
        {
            public PortForward Tunnel;
            public string Text;
            public override string ToString() => Text;
        }

        private readonly SshSession _session;
        private readonly SessionProfile _profile;
        private readonly Action _saveProfile;
        private readonly ListBox _list;
        private readonly ComboBox _type;
        private readonly TextBox _localPort, _remoteHost, _remotePort;
        private readonly TextBlock _help;
        private readonly Button _toggle;
        private string _lastError;
        private PortForward _lastErrorTunnel;

        public TunnelDialog(SshSession session, SessionProfile profile, Action saveProfile, Window owner)
        {
            _session = session;
            _profile = profile;
            _saveProfile = saveProfile;
            _profile.EnsureCollections();
            Title = Lang.F("tn.title", profile.DisplayName);
            Width = 620;
            Height = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            if (owner != null) Owner = owner;

            var root = new DockPanel { Margin = new Thickness(10) };

            var hint = new TextBlock { Text = Lang.Get("tn.hint"), Foreground = Brushes.Gray, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(hint, Dock.Top);
            root.Children.Add(hint);

            // Bottom: action buttons
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            _toggle = new Button { Content = Lang.Get("tn.stop"), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 8, 0), IsEnabled = false };
            _toggle.Click += (s, e) => ToggleSelected();
            var remove = new Button { Content = Lang.Get("tn.remove"), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 8, 0) };
            remove.Click += (s, e) => RemoveSelected();
            var close = new Button { Content = Lang.Get("common.close"), Padding = new Thickness(10, 3, 10, 3), IsCancel = true };
            close.Click += (s, e) => Close();
            buttons.Children.Add(_toggle);
            buttons.Children.Add(remove);
            buttons.Children.Add(close);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);

            // Bottom: new rule form
            var form = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            for (int i = 0; i < 5; i++) form.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            form.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            form.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            form.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _type = new ComboBox { Width = 90 };
            _type.Items.Add("Local");
            _type.Items.Add("Remote");
            _type.Items.Add("Dynamic");
            _type.SelectedIndex = 0;
            _localPort = new TextBox { Width = 70, Text = "8080" };
            _remoteHost = new TextBox { Text = "127.0.0.1", MinWidth = 120 };
            _remotePort = new TextBox { Width = 70, Text = "80" };
            var add = new Button { Content = Lang.Get("tn.add"), Padding = new Thickness(10, 2, 10, 2) };
            add.Click += (s, e) => AddTunnel();
            AddCell(form, 0, 0, new TextBlock { Text = Lang.Get("tn.type") });
            AddCell(form, 0, 1, new TextBlock { Text = Lang.Get("tn.local_port") });
            AddCell(form, 0, 2, new TextBlock { Text = Lang.Get("tn.remote_host") });
            AddCell(form, 0, 3, new TextBlock { Text = Lang.Get("tn.remote_port") });
            AddCell(form, 1, 0, _type);
            AddCell(form, 1, 1, _localPort);
            AddCell(form, 1, 2, _remoteHost);
            AddCell(form, 1, 3, _remotePort);
            AddCell(form, 1, 4, add);
            _help = new TextBlock { Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            Grid.SetRow(_help, 2);
            Grid.SetColumnSpan(_help, 5);
            form.Children.Add(_help);
            DockPanel.SetDock(form, Dock.Bottom);
            root.Children.Add(form);

            _list = new ListBox();
            _list.SelectionChanged += (s, e) => UpdateToggle();
            root.Children.Add(_list);
            Content = root;

            _type.SelectionChanged += (s, e) => UpdateHelp();
            UpdateHelp();
            Refresh();
        }

        private static void AddCell(Grid grid, int row, int col, UIElement element)
        {
            if (element is FrameworkElement fe) fe.Margin = new Thickness(0, 2, 6, 2);
            Grid.SetRow(element, row);
            Grid.SetColumn(element, col);
            grid.Children.Add(element);
        }

        private TunnelType SelectedType => _type.SelectedIndex == 1 ? TunnelType.Remote : _type.SelectedIndex == 2 ? TunnelType.Dynamic : TunnelType.Local;

        private void UpdateHelp()
        {
            var t = SelectedType;
            _remoteHost.IsEnabled = t == TunnelType.Local;
            _remotePort.IsEnabled = t != TunnelType.Dynamic;
            _help.Text = Lang.Get(t == TunnelType.Remote ? "tn.help_remote" : t == TunnelType.Dynamic ? "tn.help_dynamic" : "tn.help_local");
        }

        private string StatusOf(PortForward t)
        {
            if (_session != null && _session.IsTunnelActive(t)) return Lang.Get("tn.active");
            if (ReferenceEquals(t, _lastErrorTunnel) && _lastError != null) return Lang.F("tn.failed", _lastError);
            return Lang.Get("tn.stopped");
        }

        private void Refresh()
        {
            var selected = (_list.SelectedItem as Row)?.Tunnel;
            _list.Items.Clear();
            foreach (var t in _profile.Tunnels)
            {
                var row = new Row { Tunnel = t, Text = t.Describe() + "    [" + StatusOf(t) + "]" };
                _list.Items.Add(row);
                if (ReferenceEquals(t, selected)) _list.SelectedItem = row;
            }
            UpdateToggle();
        }

        private void UpdateToggle()
        {
            var row = _list.SelectedItem as Row;
            _toggle.IsEnabled = row != null && _session != null && _session.Ssh != null && _session.Ssh.IsConnected;
            _toggle.Content = row != null && _session != null && _session.IsTunnelActive(row.Tunnel) ? Lang.Get("tn.stop") : Lang.Get("tn.start");
        }

        private static bool TryPort(string text, out int port) => int.TryParse(text.Trim(), out port) && port > 0 && port <= 65535;

        private void AddTunnel()
        {
            var type = SelectedType;
            if (!TryPort(_localPort.Text, out var lp)) { Warn(Lang.Get("tn.invalid_port")); return; }
            int rp = 0;
            if (type != TunnelType.Dynamic && !TryPort(_remotePort.Text, out rp)) { Warn(Lang.Get("tn.invalid_port")); return; }
            var t = new PortForward
            {
                Type = type,
                LocalPort = lp,
                RemotePort = rp,
                RemoteHost = type == TunnelType.Local ? (_remoteHost.Text.Trim().Length > 0 ? _remoteHost.Text.Trim() : "127.0.0.1") : "127.0.0.1"
            };
            if (_profile.Tunnels.Any(x => x.Key == t.Key)) { Warn(Lang.Get("tn.exists")); return; }
            _profile.Tunnels.Add(t);
            _saveProfile?.Invoke();
            Start(t);
            Refresh();
        }

        private void Start(PortForward t)
        {
            _lastError = null;
            _lastErrorTunnel = null;
            if (_session == null || _session.Ssh == null || !_session.Ssh.IsConnected) return;
            try
            {
                _session.StartTunnel(t);
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                _lastErrorTunnel = t;
            }
        }

        private void ToggleSelected()
        {
            if (!(_list.SelectedItem is Row row)) return;
            if (_session.IsTunnelActive(row.Tunnel)) _session.StopTunnel(row.Tunnel);
            else Start(row.Tunnel);
            Refresh();
        }

        private void RemoveSelected()
        {
            if (!(_list.SelectedItem is Row row)) return;
            _session?.StopTunnel(row.Tunnel);
            _profile.Tunnels.Remove(row.Tunnel);
            _saveProfile?.Invoke();
            Refresh();
        }

        private void Warn(string message) => MessageBox.Show(this, message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
