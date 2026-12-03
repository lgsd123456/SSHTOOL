using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KiroSSH.Models;
using KiroSSH.Services;

namespace KiroSSH.Views
{
    public class SessionDialog : Window
    {
        private readonly SessionProfile _existing;
        private readonly TextBox _name, _host, _port, _user, _keyPath, _timeout, _keepalive, _startup, _proxyHost, _proxyPort, _proxyUser;
        private readonly PasswordBox _pass, _passphrase, _proxyPass;
        private readonly ComboBox _auth, _group, _proxyType;
        private readonly CheckBox _autoReconnect;
        private readonly Button _testButton;
        private readonly Button _browse;

        public SessionProfile Result { get; private set; }

        public SessionDialog(SessionProfile existing, IEnumerable<string> groups = null, bool isCopy = false)
        {
            _existing = existing;
            Title = existing == null ? Lang.Get("sd.new") : Lang.Get(isCopy ? "sd.copy" : "sd.edit");
            Width = 540;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;

            _name = new TextBox();
            _host = new TextBox();
            _port = new TextBox { Text = "22" };
            _user = new TextBox();
            _auth = new ComboBox();
            _auth.Items.Add(Lang.Get("sd.auth_password"));
            _auth.Items.Add(Lang.Get("sd.auth_key"));
            _auth.SelectedIndex = 0;
            _pass = new PasswordBox { ToolTip = Lang.Get("sd.password_hint") };
            _keyPath = new TextBox();
            _passphrase = new PasswordBox { ToolTip = Lang.Get("sd.password_hint") };
            _group = new ComboBox { IsEditable = true, IsTextSearchEnabled = true };
            _group.Items.Add("Default");
            if (groups != null)
            {
                foreach (var g in groups.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    if (!ContainsGroup(g)) _group.Items.Add(g);
                }
            }
            _group.Text = "Default";

            _timeout = new TextBox { Text = "20" };
            _keepalive = new TextBox { Text = "10" };
            _startup = new TextBox
            {
                AcceptsReturn = true,
                Height = 80,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas"),
                ToolTip = Lang.Get("sd.startup_hint")
            };
            _autoReconnect = new CheckBox { Content = Lang.Get("sd.autoreconnect") };

            _proxyType = new ComboBox();
            foreach (var t in new[] { "None", "SOCKS5", "SOCKS4", "HTTP" }) _proxyType.Items.Add(t);
            _proxyType.SelectedIndex = 0;
            _proxyHost = new TextBox();
            _proxyPort = new TextBox { Text = "1080" };
            _proxyUser = new TextBox();
            _proxyPass = new PasswordBox();

            // General tab
            var general = NewGrid();
            int r = 0;
            AddRow(general, r++, Lang.Get("sd.name"), _name);
            AddRow(general, r++, Lang.Get("sd.host"), _host);
            AddRow(general, r++, Lang.Get("sd.port"), _port);
            AddRow(general, r++, Lang.Get("sd.user"), _user);
            AddRow(general, r++, Lang.Get("sd.auth"), _auth);
            AddRow(general, r++, Lang.Get("sd.password"), _pass);
            var keyRow = new DockPanel();
            _browse = new Button { Content = Lang.Get("common.browse"), Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(8, 1, 8, 1) };
            _browse.Click += (s, e) => Browse();
            DockPanel.SetDock(_browse, Dock.Right);
            keyRow.Children.Add(_browse);
            keyRow.Children.Add(_keyPath);
            AddRow(general, r++, Lang.Get("sd.key"), keyRow);
            AddRow(general, r++, Lang.Get("sd.passphrase"), _passphrase);
            AddRow(general, r++, Lang.Get("sd.group"), _group);

            // Advanced tab
            var advanced = NewGrid();
            r = 0;
            AddRow(advanced, r++, Lang.Get("sd.timeout"), _timeout);
            AddRow(advanced, r++, Lang.Get("sd.keepalive"), _keepalive);
            AddRow(advanced, r++, Lang.Get("sd.startup"), _startup);
            AddRow(advanced, r++, "", new TextBlock { Text = Lang.Get("sd.startup_hint"), Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap });
            AddRow(advanced, r++, "", _autoReconnect);

            // Proxy tab
            var proxy = NewGrid();
            r = 0;
            AddRow(proxy, r++, Lang.Get("sd.proxy_type"), _proxyType);
            AddRow(proxy, r++, Lang.Get("sd.proxy_host"), _proxyHost);
            AddRow(proxy, r++, Lang.Get("sd.proxy_port"), _proxyPort);
            AddRow(proxy, r++, Lang.Get("sd.proxy_user"), _proxyUser);
            AddRow(proxy, r++, Lang.Get("sd.proxy_pass"), _proxyPass);

            var tabs = new TabControl { Margin = new Thickness(10, 10, 10, 0) };
            tabs.Items.Add(new TabItem { Header = Lang.Get("sd.general"), Content = general });
            tabs.Items.Add(new TabItem { Header = Lang.Get("sd.advanced"), Content = advanced });
            tabs.Items.Add(new TabItem { Header = Lang.Get("sd.proxy"), Content = proxy });

            var bottom = new DockPanel { Margin = new Thickness(10) };
            _testButton = new Button { Content = Lang.Get("sd.test"), Padding = new Thickness(10, 3, 10, 3) };
            _testButton.Click += async (s, e) => await TestAsync();
            DockPanel.SetDock(_testButton, Dock.Left);
            bottom.Children.Add(_testButton);
            var ok = new Button { Content = Lang.Get("common.ok"), Width = 90, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = Lang.Get("common.cancel"), Width = 90, IsCancel = true };
            ok.Click += (s, e) => OnOk();
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(ok);
            right.Children.Add(cancel);
            bottom.Children.Add(right);

            var root = new DockPanel();
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);
            root.Children.Add(tabs);
            Content = root;

            _auth.SelectionChanged += (s, e) => UpdateAuthFields();
            _proxyType.SelectionChanged += (s, e) => UpdateProxyFields();

            if (existing != null) Populate(existing);
            UpdateAuthFields();
            UpdateProxyFields();
            Loaded += (s, e) => (existing == null ? _host : _name).Focus();
        }

        private static Grid NewGrid()
        {
            var grid = new Grid { Margin = new Thickness(10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return grid;
        }

        private static void AddRow(Grid grid, int row, string label, UIElement control)
        {
            while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
            Grid.SetRow(lbl, row);
            grid.Children.Add(lbl);
            if (control is FrameworkElement fe) fe.Margin = new Thickness(0, 4, 0, 4);
            Grid.SetRow(control, row);
            Grid.SetColumn(control, 1);
            grid.Children.Add(control);
        }

        private void UpdateAuthFields()
        {
            bool key = _auth.SelectedIndex == 1;
            _pass.IsEnabled = !key;
            _keyPath.IsEnabled = key;
            _browse.IsEnabled = key;
            _passphrase.IsEnabled = key;
        }

        private void UpdateProxyFields()
        {
            bool on = _proxyType.SelectedIndex > 0;
            _proxyHost.IsEnabled = on;
            _proxyPort.IsEnabled = on;
            _proxyUser.IsEnabled = on;
            _proxyPass.IsEnabled = on;
        }

        private void Browse()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = Lang.Get("sd.key") };
            var sshDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
            if (System.IO.Directory.Exists(sshDir)) dlg.InitialDirectory = sshDir;
            if (dlg.ShowDialog(this) == true) _keyPath.Text = dlg.FileName;
        }

        private void Populate(SessionProfile p)
        {
            _name.Text = p.Name;
            _host.Text = p.Host;
            _port.Text = p.Port.ToString();
            _user.Text = p.Username;
            _auth.SelectedIndex = p.Auth == AuthMethod.PrivateKey ? 1 : 0;
            _pass.Password = p.Password ?? "";
            _keyPath.Text = p.PrivateKeyPath ?? "";
            _passphrase.Password = p.Passphrase ?? "";
            var group = string.IsNullOrWhiteSpace(p.Group) ? "Default" : p.Group.Trim();
            if (!ContainsGroup(group)) _group.Items.Add(group);
            _group.Text = group;
            _timeout.Text = p.ConnectionTimeout.ToString();
            _keepalive.Text = p.KeepAliveInterval.ToString();
            _startup.Text = p.StartupCommand ?? "";
            _autoReconnect.IsChecked = p.AutoReconnect;
            var pt = (p.ProxyType ?? "None").Trim();
            _proxyType.SelectedIndex = 0;
            for (int i = 0; i < _proxyType.Items.Count; i++)
            {
                if (string.Equals((string)_proxyType.Items[i], pt, StringComparison.OrdinalIgnoreCase)) { _proxyType.SelectedIndex = i; break; }
            }
            _proxyHost.Text = p.ProxyHost ?? "";
            _proxyPort.Text = p.ProxyPort.ToString();
            _proxyUser.Text = p.ProxyUsername ?? "";
            _proxyPass.Password = p.ProxyPassword ?? "";
        }

        // Builds a profile from the form; shows a message and returns null when a field is invalid.
        private SessionProfile BuildProfile()
        {
            if (string.IsNullOrWhiteSpace(_host.Text)) { Warn(Lang.Get("sd.host_required")); return null; }
            if (!int.TryParse(_port.Text.Trim(), out var port) || port <= 0 || port > 65535) { Warn(Lang.Get("sd.invalid_port")); return null; }
            if (!int.TryParse(_timeout.Text.Trim(), out var timeout) || timeout <= 0) { Warn(Lang.F("sd.invalid_number", Lang.Get("sd.timeout"))); return null; }
            if (!int.TryParse(_keepalive.Text.Trim(), out var keepalive) || keepalive <= 0) { Warn(Lang.F("sd.invalid_number", Lang.Get("sd.keepalive"))); return null; }
            int proxyPort = 1080;
            if (_proxyType.SelectedIndex > 0 && (!int.TryParse(_proxyPort.Text.Trim(), out proxyPort) || proxyPort <= 0 || proxyPort > 65535))
            {
                Warn(Lang.Get("sd.invalid_port"));
                return null;
            }

            // Start from the existing profile so tunnels and bookmarks are kept.
            var p = _existing != null ? _existing.DeepCopy() : new SessionProfile();
            p.Host = _host.Text.Trim();
            p.Name = string.IsNullOrWhiteSpace(_name.Text) ? p.Host : _name.Text.Trim();
            p.Port = port;
            p.Username = _user.Text.Trim();
            p.Auth = _auth.SelectedIndex == 1 ? AuthMethod.PrivateKey : AuthMethod.Password;
            p.Password = _pass.Password;
            p.PrivateKeyPath = _keyPath.Text.Trim();
            p.Passphrase = _passphrase.Password;
            p.Group = string.IsNullOrWhiteSpace(_group.Text) ? "Default" : _group.Text.Trim();
            p.ConnectionTimeout = timeout;
            p.KeepAliveInterval = keepalive;
            p.StartupCommand = _startup.Text ?? "";
            p.AutoReconnect = _autoReconnect.IsChecked == true;
            p.ProxyType = (string)_proxyType.SelectedItem ?? "None";
            p.ProxyHost = _proxyHost.Text.Trim();
            p.ProxyPort = proxyPort;
            p.ProxyUsername = _proxyUser.Text.Trim();
            p.ProxyPassword = _proxyPass.Password;
            p.EnsureCollections();
            return p;
        }

        private void Warn(string message)
        {
            MessageBox.Show(this, message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private async Task TestAsync()
        {
            var p = BuildProfile();
            if (p == null) return;
            _testButton.IsEnabled = false;
            _testButton.Content = Lang.Get("sd.testing");
            try
            {
                var info = await Task.Run(() => SshSession.TestConnection(p));
                MessageBox.Show(this, Lang.F("sd.test_ok", info), Lang.Get("sd.test"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Lang.F("sd.test_fail", ex.Message), Lang.Get("sd.test"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _testButton.IsEnabled = true;
                _testButton.Content = Lang.Get("sd.test");
            }
        }

        private void OnOk()
        {
            var p = BuildProfile();
            if (p == null) return;
            Result = p;
            DialogResult = true;
        }

        private bool ContainsGroup(string groupName)
        {
            foreach (var item in _group.Items)
            {
                if (string.Equals(item as string, groupName, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
