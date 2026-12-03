using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KiroSSH.Models;
using KiroSSH.Services;
using KiroSSH.Terminal;

namespace KiroSSH.Views
{
    // Search bar, command bar, settings and language, tunnels, import/export, window state and exit.
    public partial class MainWindow
    {
        private readonly List<string> _commandHistory = new List<string>();
        private int _commandHistoryIndex;

        // ---------- Language ----------

        private void ApplyLanguage()
        {
            Title = AppInfo.WindowTitle;
            BtnNew.Content = Lang.Get("tb.new");
            BtnEdit.Content = Lang.Get("tb.edit");
            BtnCopy.Content = Lang.Get("tb.copy");
            BtnDelete.Content = Lang.Get("tb.delete");
            BtnConnect.Content = Lang.Get("tb.connect");
            BtnConnect.ToolTip = Lang.Get("tb.connect_tip");
            BtnSftp.Content = Lang.Get("tb.sftp");
            BtnSftp.ToolTip = Lang.Get("tb.sftp_tip");
            BtnTunnels.Content = Lang.Get("tb.tunnels");
            BtnCommandBar.Content = Lang.Get("tb.cmdbar");
            BtnCommandBar.ToolTip = Lang.Get("tb.cmdbar_tip");
            BtnSettings.Content = Lang.Get("tb.settings");
            BtnImport.Content = Lang.Get("tb.import");
            BtnExport.Content = Lang.Get("tb.export");
            SessionsLabel.Text = Lang.Get("sidebar.sessions");
            SessionFilterHint.Text = Lang.Get("sidebar.filter");
            SearchLabel.Text = Lang.Get("search.find");
            BtnSearchNext.Content = Lang.Get("search.next");
            BtnSearchPrev.Content = Lang.Get("search.prev");
            BtnCommandSend.Content = Lang.Get("cmd.send");
            CommandBox.ToolTip = Lang.Get("cmd.hint");

            int target = CommandTarget.SelectedIndex < 0 ? 0 : CommandTarget.SelectedIndex;
            CommandTarget.Items.Clear();
            CommandTarget.Items.Add(Lang.Get("cmd.target_current"));
            CommandTarget.Items.Add(Lang.Get("cmd.target_all"));
            CommandTarget.SelectedIndex = target;

            if (string.IsNullOrEmpty(StatusText.Text)) Status(Lang.Get("status.ready"));
            BuildSessionListMenu();
            _tray?.RebuildMenu();
            foreach (var tab in _tabs.Keys.ToList()) UpdateTabTitle(tab);
        }

        // ---------- Search ----------

        private void ToggleSearchBar()
        {
            if (SearchBar.Visibility == Visibility.Visible)
            {
                CloseSearchBar();
                return;
            }
            SearchBar.Visibility = Visibility.Visible;
            SearchBox.Focus();
            SearchBox.SelectAll();
        }

        private void CloseSearchBar()
        {
            SearchBar.Visibility = Visibility.Collapsed;
            var term = GetActiveTerminal();
            term?.ClearSearch();
            term?.Focus();
        }

        // Enter searches upward (older output), Shift+Enter downward.
        private void OnSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                DoSearch((Keyboard.Modifiers & ModifierKeys.Shift) != 0);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CloseSearchBar();
                e.Handled = true;
            }
        }

        private void OnSearchNext(object sender, RoutedEventArgs e) => DoSearch(true);
        private void OnSearchPrev(object sender, RoutedEventArgs e) => DoSearch(false);
        private void OnSearchClose(object sender, RoutedEventArgs e) => CloseSearchBar();

        private void DoSearch(bool forward)
        {
            var term = GetActiveTerminal();
            var text = SearchBox.Text;
            if (term == null || string.IsNullOrEmpty(text)) return;
            Status(term.Search(text, forward) ? "" : Lang.F("status.notfound", text));
        }

        // ---------- Command bar ----------

        private void OnCommandBarToggle(object sender, RoutedEventArgs e) => ToggleCommandBar();

        private void OnCommandBarClose(object sender, RoutedEventArgs e)
        {
            CommandBar.Visibility = Visibility.Collapsed;
            _settings.CommandBarVisible = false;
            GetActiveTerminal()?.Focus();
        }

        private void ToggleCommandBar()
        {
            bool show = CommandBar.Visibility != Visibility.Visible;
            CommandBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _settings.CommandBarVisible = show;
            if (show) CommandBox.Focus();
            else GetActiveTerminal()?.Focus();
        }

        private void OnCommandSend(object sender, RoutedEventArgs e) => SendCommandBar();

        private void OnCommandBoxKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    SendCommandBar();
                    e.Handled = true;
                    break;
                case Key.Up:
                    if (_commandHistory.Count > 0)
                    {
                        _commandHistoryIndex = Math.Max(0, _commandHistoryIndex - 1);
                        CommandBox.Text = _commandHistory[_commandHistoryIndex];
                        CommandBox.CaretIndex = CommandBox.Text.Length;
                    }
                    e.Handled = true;
                    break;
                case Key.Down:
                    if (_commandHistory.Count > 0)
                    {
                        _commandHistoryIndex = Math.Min(_commandHistory.Count, _commandHistoryIndex + 1);
                        CommandBox.Text = _commandHistoryIndex < _commandHistory.Count ? _commandHistory[_commandHistoryIndex] : "";
                        CommandBox.CaretIndex = CommandBox.Text.Length;
                    }
                    e.Handled = true;
                    break;
                case Key.Escape:
                    GetActiveTerminal()?.Focus();
                    e.Handled = true;
                    break;
            }
        }

        private void SendCommandBar()
        {
            var text = CommandBox.Text;
            if (string.IsNullOrEmpty(text)) return;
            IEnumerable<TabItem> targets = CommandTarget.SelectedIndex == 1
                ? Tabs.Items.OfType<TabItem>()
                : new[] { Tabs.SelectedItem as TabItem };
            int sent = 0;
            foreach (var tab in targets)
            {
                if (!(tab?.Content is TerminalControl term) || !term.IsAttached || term.IsDisconnected) continue;
                term.Send(text + "\r");
                if (tab.Tag is SshSession session) Task.Run(() => { try { session.ApplyShellCommand(text); } catch { } });
                sent++;
            }
            Status(Lang.F("status.sent", sent));
            if (_commandHistory.Count == 0 || _commandHistory[_commandHistory.Count - 1] != text) _commandHistory.Add(text);
            if (_commandHistory.Count > 100) _commandHistory.RemoveAt(0);
            _commandHistoryIndex = _commandHistory.Count;
            CommandBox.Clear();
        }

        // ---------- Settings ----------

        private void OnSettingsClick(object sender, RoutedEventArgs e)
        {
            var dlg = new SettingsDialog(_settings) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            _settings = dlg.Result;
            AppSettings.Current = _settings;
            _settings.Save();
            Lang.Current = _settings.Language;
            ApplyLanguage();
            foreach (var kv in _tabs.ToList())
            {
                if (!(kv.Key.Content is TerminalControl term)) continue;
                term.ApplySettings(_settings);
                // Turn session logging on or off for open terminals right away.
                if (_settings.LogSessions && kv.Value.Logger == null && term.IsAttached) SetupLogger(kv.Key, kv.Value);
                else if (!_settings.LogSessions) DisposeLogger(kv.Key, kv.Value);
            }
            Status(Lang.Get("status.settings_applied"));
        }

        // ---------- Tunnels ----------

        private void OnTunnelsClick(object sender, RoutedEventArgs e)
        {
            var tab = Tabs.SelectedItem as TabItem;
            var session = tab?.Tag as SshSession;
            if (tab == null || !_tabs.TryGetValue(tab, out var st) || st.Kind != "ssh" || session?.Ssh == null || !session.Ssh.IsConnected)
            {
                ShowMessage(Lang.Get("msg.no_active_ssh"), Lang.Get("tb.tunnels"));
                return;
            }
            var stored = FindStored(st.Profile.Id);
            new TunnelDialog(session, stored ?? st.Profile, stored != null ? SaveSessions : (Action)null, this).ShowDialog();
        }

        // ---------- Import / export ----------

        private void OnExportClick(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "JSON|*.json", FileName = "kirossh_sessions.json" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                SessionImportExport.ExportJson(_sessions, dlg.FileName);
                Status(Lang.F("status.exported", _sessions.Count, dlg.FileName));
            }
            catch (Exception ex)
            {
                ShowMessage(ex.Message, Lang.Get("tb.export"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnImportClick(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "KiroSSH JSON|*.json|Xshell (*.xsh)|*.xsh", Title = Lang.Get("tb.import") };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var imported = dlg.FileName.EndsWith(".xsh", StringComparison.OrdinalIgnoreCase)
                    ? SessionImportExport.ImportXsh(Path.GetDirectoryName(dlg.FileName))
                    : SessionImportExport.ImportJson(dlg.FileName);
                foreach (var p in imported)
                {
                    if (string.IsNullOrWhiteSpace(p.Group) || p.Group == "Default") p.Group = "Imported";
                    _sessions.Add(p);
                }
                SaveSessions();
                Status(Lang.F("status.imported", imported.Count));
            }
            catch (Exception ex)
            {
                ShowMessage(ex.Message, Lang.Get("tb.import"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ---------- Window state, restore, exit ----------

        private void ApplyWindowState()
        {
            var s = _settings;
            if (s.WindowWidth > 300 && s.WindowHeight > 200 && s.WindowLeft.HasValue && s.WindowTop.HasValue
                && !double.IsNaN(s.WindowLeft.Value) && !double.IsNaN(s.WindowTop.Value))
            {
                var rect = new Rect(s.WindowLeft.Value, s.WindowTop.Value, s.WindowWidth, s.WindowHeight);
                var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                var visible = Rect.Intersect(rect, screen);
                // Only restore the position if enough of the window would be on a screen.
                if (!visible.IsEmpty && visible.Width > 150 && visible.Height > 100)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = s.WindowLeft.Value;
                    Top = s.WindowTop.Value;
                    Width = s.WindowWidth;
                    Height = s.WindowHeight;
                }
            }
            if (s.WindowMaximized) WindowState = WindowState.Maximized;
            if (s.SidebarWidth >= 150) SidebarColumn.Width = new GridLength(s.SidebarWidth);
        }

        private void SaveWindowState()
        {
            var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0 && !double.IsNaN(bounds.Left) && !double.IsNaN(bounds.Top))
            {
                _settings.WindowLeft = bounds.Left;
                _settings.WindowTop = bounds.Top;
                _settings.WindowWidth = bounds.Width;
                _settings.WindowHeight = bounds.Height;
            }
            _settings.WindowMaximized = WindowState == WindowState.Maximized;
            if (SidebarColumn.ActualWidth >= 150) _settings.SidebarWidth = SidebarColumn.ActualWidth;
        }

        private void SaveOpenTabs()
        {
            _settings.OpenTabs = Tabs.Items.OfType<TabItem>()
                .Where(t => _tabs.ContainsKey(t) && FindStored(_tabs[t].Profile.Id) != null)
                .Select(t => new OpenTabInfo { SessionId = _tabs[t].Profile.Id, Kind = _tabs[t].Kind })
                .ToList();
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(StatusText.Text)) Status(Lang.Get("status.ready"));
            SessionFilter.Focus();
            if (!_settings.RestoreTabs || _settings.OpenTabs == null) return;
            foreach (var info in _settings.OpenTabs.ToList())
            {
                var stored = FindStored(info.SessionId);
                if (stored == null) continue;
                if (info.Kind == "sftp") await OpenSftpForSession(stored, null);
                else await ConnectNewTerminal(stored);
            }
        }

        // Brings the window back, for example when KiroSSH is started a second time.
        public void BringToFront()
        {
            if (!IsVisible || _tray.IsInTray)
            {
                _tray.ShowWindow();
                return;
            }
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        private void ExitApplication()
        {
            _exiting = true;
            Close();
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (!_exiting && Tabs.Items.Count > 0)
            {
                var answer = ShowMessage(Lang.Get("msg.minimize_tray"), "KiroSSH", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (answer == MessageBoxResult.Yes) { e.Cancel = true; _tray.MinimizeToTray(); return; }
                if (answer != MessageBoxResult.No) { e.Cancel = true; return; }
            }
            _exiting = true;
            SaveWindowState();
            SaveOpenTabs();
            _settings.Save();
            foreach (var tab in Tabs.Items.OfType<TabItem>().ToList()) CloseTab(tab);
            _tray.Dispose();
        }
    }
}
