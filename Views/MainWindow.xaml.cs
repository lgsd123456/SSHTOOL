using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KiroSSH.Models;
using KiroSSH.Services;
using KiroSSH.Terminal;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace KiroSSH.Views
{
    // Sessions, connecting, reconnecting and SFTP opening.
    // Tabs: MainWindow.Tabs.cs. Search, command bar, settings, window state: MainWindow.Tools.cs.
    public partial class MainWindow : Window
    {
        private sealed class TabState
        {
            public string Kind;                // "ssh" or "sftp"
            public SessionProfile Profile;     // runtime copy (may hold secrets typed at the prompt)
            public string BaseTitle;
            public string CustomTitle;
            public TextBlock TitleBlock;
            public Action ConnectionLostHandler;
            public SshSession HandlerSession;
            public SessionLogger Logger;
            public bool Reconnecting;
            public CancellationTokenSource AutoReconnectCts;
        }

        private static readonly int[] AutoReconnectDelaysSeconds = { 3, 5, 10, 20, 30 };

        private readonly SessionStore _store = new SessionStore();
        private readonly HostKeyStore _hostKeys = new HostKeyStore();
        private readonly ObservableCollection<SessionProfile> _sessions = new ObservableCollection<SessionProfile>();
        private readonly ICollectionView _sessionView;
        private readonly Dictionary<TabItem, TabState> _tabs = new Dictionary<TabItem, TabState>();
        private readonly TrayManager _tray;
        private AppSettings _settings;
        private bool _exiting;

        public MainWindow()
        {
            _settings = AppSettings.Current;
            Lang.Current = _settings.Language;
            InitializeComponent();
            VersionText.Text = "v" + AppInfo.Version;

            foreach (var p in _store.Load()) _sessions.Add(p);
            _sessionView = CollectionViewSource.GetDefaultView(_sessions);
            _sessionView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SessionProfile.Group)));
            _sessionView.SortDescriptions.Add(new SortDescription(nameof(SessionProfile.Group), ListSortDirection.Ascending));
            _sessionView.SortDescriptions.Add(new SortDescription(nameof(SessionProfile.DisplayName), ListSortDirection.Ascending));
            _sessionView.Filter = FilterSession;
            SessionList.ItemsSource = _sessionView;

            _tray = new TrayManager(this, ExitApplication);
            ApplyWindowState();
            ApplyLanguage();
            CommandBar.Visibility = _settings.CommandBarVisible ? Visibility.Visible : Visibility.Collapsed;

            Closing += OnClosing;
            PreviewKeyDown += OnMainKeyDown;
            Loaded += OnLoaded;
        }

        private SessionProfile SelectedSession => SessionList.SelectedItem as SessionProfile;

        private void Status(string text) { StatusText.Text = text; }

        private MessageBoxResult ShowMessage(string text, string caption, MessageBoxButton buttons = MessageBoxButton.OK,
            MessageBoxImage icon = MessageBoxImage.Information, MessageBoxResult defaultResult = MessageBoxResult.None)
        {
            return IsVisible
                ? MessageBox.Show(this, text, caption, buttons, icon, defaultResult)
                : MessageBox.Show(text, caption, buttons, icon, defaultResult);
        }

        private SessionProfile FindStored(string id) => id == null ? null : _sessions.FirstOrDefault(x => x.Id == id);

        private void SaveSessions()
        {
            try
            {
                _store.Save(_sessions);
            }
            catch (Exception ex)
            {
                ShowMessage(ex.Message, Lang.Get("tb.settings"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
            _sessionView.Refresh();
        }

        private string[] GetGroups()
        {
            return _sessions.Select(x => string.IsNullOrWhiteSpace(x.Group) ? "Default" : x.Group.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        // ---------- Session list ----------

        private void OnNew(object sender, RoutedEventArgs e)
        {
            var dlg = new SessionDialog(null, GetGroups()) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            _sessions.Add(dlg.Result);
            SaveSessions();
            SelectSession(dlg.Result);
        }

        private void OnEdit(object sender, RoutedEventArgs e)
        {
            var p = SelectedSession;
            if (p == null) { ShowMessage(Lang.Get("msg.select_session"), Lang.Get("tb.edit")); return; }
            var dlg = new SessionDialog(p, GetGroups()) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            int idx = _sessions.IndexOf(p);
            _sessions[idx] = dlg.Result;
            SaveSessions();
            SelectSession(dlg.Result);
        }

        private void OnCopy(object sender, RoutedEventArgs e)
        {
            var p = SelectedSession;
            if (p == null) { ShowMessage(Lang.Get("msg.select_session"), Lang.Get("tb.copy")); return; }
            var dlg = new SessionDialog(p.Clone(), GetGroups(), isCopy: true) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            _sessions.Add(dlg.Result);
            SaveSessions();
            SelectSession(dlg.Result);
        }

        private void OnDelete(object sender, RoutedEventArgs e)
        {
            var p = SelectedSession;
            if (p == null) return;
            if (ShowMessage(Lang.F("msg.delete_session", p.DisplayName), Lang.Get("tb.delete"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            _sessions.Remove(p);
            SaveSessions();
        }

        private void SelectSession(SessionProfile p)
        {
            SessionList.SelectedItem = p;
            if (p != null) SessionList.ScrollIntoView(p);
        }

        private bool FilterSession(object o)
        {
            var filter = SessionFilter?.Text?.Trim();
            if (string.IsNullOrEmpty(filter)) return true;
            var p = o as SessionProfile;
            if (p == null) return false;
            return Contains(p.Name, filter) || Contains(p.Host, filter) || Contains(p.Username, filter) || Contains(p.Group, filter);
        }

        private static bool Contains(string s, string part) => s != null && s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        private SessionProfile FirstVisibleSession() => _sessionView?.Cast<SessionProfile>().FirstOrDefault();

        private void OnSessionFilterChanged(object sender, TextChangedEventArgs e)
        {
            SessionFilterHint.Visibility = string.IsNullOrEmpty(SessionFilter.Text) ? Visibility.Visible : Visibility.Collapsed;
            if (_sessionView == null) return;
            _sessionView.Refresh();
            if (SelectedSession == null || !FilterSession(SelectedSession)) SessionList.SelectedItem = FirstVisibleSession();
        }

        private async void OnSessionFilterKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Down)
            {
                if (SessionList.SelectedItem == null) SessionList.SelectedItem = FirstVisibleSession();
                FocusSelectedSession();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                var p = SelectedSession ?? FirstVisibleSession();
                if (p != null) await ConnectNewTerminal(p);
            }
            else if (e.Key == Key.Escape)
            {
                SessionFilter.Clear();
                e.Handled = true;
            }
        }

        private void FocusSelectedSession()
        {
            SessionList.UpdateLayout();
            if (SessionList.SelectedItem != null && SessionList.ItemContainerGenerator.ContainerFromItem(SessionList.SelectedItem) is ListBoxItem item)
                item.Focus();
            else
                SessionList.Focus();
        }

        private async void OnSessionListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (SelectedSession != null) await ConnectNewTerminal(SelectedSession);
            }
            else if (e.Key == Key.Delete) { e.Handled = true; OnDelete(sender, null); }
            else if (e.Key == Key.F2) { e.Handled = true; OnEdit(sender, null); }
        }

        private async void OnSessionDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // Ignore double-clicks on group headers.
            var item = FindAncestor<ListBoxItem>(e.OriginalSource);
            if (item?.Content is SessionProfile p) await ConnectNewTerminal(p);
        }

        private static T FindAncestor<T>(object source) where T : DependencyObject
        {
            var d = source as DependencyObject;
            while (d != null)
            {
                if (d is T found) return found;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        private void BuildSessionListMenu()
        {
            var menu = new ContextMenu();
            AddMenuItem(menu, Lang.Get("menu.connect"), () => { if (SelectedSession != null) _ = ConnectNewTerminal(SelectedSession); });
            AddMenuItem(menu, Lang.Get("menu.sftp"), () => { if (SelectedSession != null) _ = OpenSftpForSession(SelectedSession, null); });
            menu.Items.Add(new Separator());
            AddMenuItem(menu, Lang.Get("menu.edit"), () => OnEdit(null, null));
            AddMenuItem(menu, Lang.Get("menu.copy"), () => OnCopy(null, null));
            AddMenuItem(menu, Lang.Get("menu.delete"), () => OnDelete(null, null));
            menu.Opened += (s, e) =>
            {
                foreach (var item in menu.Items.OfType<MenuItem>()) item.IsEnabled = SelectedSession != null;
            };
            SessionList.ContextMenu = menu;
        }

        private static MenuItem AddMenuItem(ItemsControl menu, string header, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (s, e) => action();
            menu.Items.Add(item);
            return item;
        }

        // ---------- Connecting ----------

        private SshSession CreateSession(SessionProfile p)
        {
            var session = new SshSession(p);
            session.SetHostKeyCallback(VerifyHostKey);
            return session;
        }

        private async void OnConnectClick(object sender, RoutedEventArgs e)
        {
            var p = SelectedSession;
            if (p == null) { ShowMessage(Lang.Get("msg.select_session"), Lang.Get("tb.connect")); return; }
            await ConnectNewTerminal(p);
        }

        // Fills in a missing password or key passphrase by asking the user. Returns null when cancelled.
        private SessionProfile PrepareSecrets(SessionProfile p, SessionProfile stored)
        {
            if (p.Auth == AuthMethod.PrivateKey)
            {
                if (string.IsNullOrWhiteSpace(p.PrivateKeyPath) || !File.Exists(p.PrivateKeyPath))
                {
                    ShowMessage(Lang.F("msg.key_missing", p.PrivateKeyPath), Lang.Get("msg.conn_title"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return null;
                }
                string error = null;
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    try
                    {
                        using (string.IsNullOrEmpty(p.Passphrase) ? new PrivateKeyFile(p.PrivateKeyPath) : new PrivateKeyFile(p.PrivateKeyPath, p.Passphrase)) { }
                        return p;
                    }
                    catch (SshPassPhraseNullOrEmptyException)
                    {
                        error = null;
                    }
                    catch (Exception ex)
                    {
                        if (string.IsNullOrEmpty(p.Passphrase))
                        {
                            // Not a passphrase problem: the key file itself is unreadable.
                            ShowMessage(Lang.F("msg.key_error", ex.Message), Lang.Get("msg.conn_title"), MessageBoxButton.OK, MessageBoxImage.Error);
                            return null;
                        }
                        error = ex.Message;
                    }
                    var r = PromptDialog.Ask(this, Lang.Get("pr.passphrase_title"), Lang.F("pr.passphrase_msg", Path.GetFileName(p.PrivateKeyPath)), error, stored != null);
                    if (r == null) return null;
                    p.Passphrase = r.Value;
                    if (r.Save && stored != null) { stored.Passphrase = r.Value; SaveSessions(); }
                }
                return null;
            }

            if (string.IsNullOrEmpty(p.Password))
            {
                var r = PromptDialog.Ask(this, Lang.Get("pr.password_title"), Lang.F("pr.password_msg", p.Endpoint), null, stored != null);
                if (r == null) return null;
                p.Password = r.Value;
                if (r.Save && stored != null) { stored.Password = r.Value; SaveSessions(); }
            }
            return p;
        }

        // Connects a shell (shell = true) or a standalone SFTP session. Asks again for the password
        // when the server rejects it. Returns (null, null) when cancelled or failed.
        private async Task<(SshSession session, SessionProfile profile)> ConnectAsync(SessionProfile stored, bool shell, bool interactive, SessionProfile runtime = null)
        {
            var p = runtime ?? stored?.DeepCopy();
            if (p == null) return (null, null);
            if (interactive)
            {
                p = PrepareSecrets(p, stored);
                if (p == null) return (null, null);
            }

            for (int attempt = 0; ; attempt++)
            {
                Status(Lang.F(shell ? "status.connecting" : "status.sftp_opening", p.Endpoint));
                var session = CreateSession(p);
                try
                {
                    await Task.Run(() =>
                    {
                        if (shell) session.ConnectShell();
                        else session.ConnectSftp();
                    });
                    return (session, p);
                }
                catch (SshAuthenticationException ex) when (interactive && p.Auth == AuthMethod.Password && attempt < 3)
                {
                    session.Dispose();
                    var r = PromptDialog.Ask(this, Lang.Get("pr.password_title"), Lang.F("pr.password_msg", p.Endpoint), ex.Message, stored != null);
                    if (r == null) { Status(Lang.F("status.conn_failed", ex.Message)); return (null, null); }
                    p.Password = r.Value;
                    if (r.Save && stored != null) { stored.Password = r.Value; SaveSessions(); }
                }
                catch (Exception ex)
                {
                    session.Dispose();
                    Status(Lang.F("status.conn_failed", ex.Message));
                    if (interactive) ShowMessage(p.Endpoint + "\n\n" + ex.Message, Lang.Get("msg.conn_title"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return (null, null);
                }
            }
        }

        private async Task ConnectNewTerminal(SessionProfile stored, SessionProfile runtime = null)
        {
            var (session, profile) = await ConnectAsync(stored, true, true, runtime);
            if (session == null) return;
            var term = new TerminalControl { Profile = profile };
            term.ApplySettings(_settings);
            var tab = CreateTab(term, session, profile, "ssh");
            WireTerminal(tab, term);
            AttachTerminal(tab, term, session);
            Tabs.SelectedItem = tab;
        }

        private void WireTerminal(TabItem tab, TerminalControl term)
        {
            term.Disconnected += () => OnTerminalDisconnected(tab, term);
            term.CommandSubmitted += command =>
            {
                // Read the session from the tab: after a reconnect it is a new object.
                if (tab.Tag is SshSession s) Task.Run(() => { try { s.ApplyShellCommand(command); } catch { } });
            };
            term.ReconnectRequested += () => { _ = ReconnectTerminal(tab, term, true, 0); };
            term.OutputStarted += () => RunStartupCommands(tab, term);
        }

        private void AttachTerminal(TabItem tab, TerminalControl term, SshSession session)
        {
            if (!_tabs.TryGetValue(tab, out var st)) return;
            term.SetSession(session);
            BindConnectionLost(tab, term, session);
            SetupLogger(tab, st);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (term.IsAttached || !_tabs.ContainsKey(tab)) return;
                try
                {
                    int cols = term.Cols > 0 ? term.Cols : 80;
                    int rows = term.Rows > 0 ? term.Rows : 24;
                    term.Attach(session.OpenShell(cols, rows));
                    Status(Lang.F("status.connected", st.Profile.Endpoint));
                }
                catch (Exception ex)
                {
                    term.MarkDisconnected();
                    Status(Lang.F("status.conn_failed", ex.Message));
                }
                UpdateTabTitle(tab);
            }), DispatcherPriority.Loaded);
            StartSavedTunnels(st, session);
        }

        private async void StartSavedTunnels(TabState st, SshSession session)
        {
            var tunnels = (FindStored(st.Profile.Id) ?? st.Profile).Tunnels?.ToList();
            if (tunnels == null || tunnels.Count == 0) return;
            try
            {
                var errors = await Task.Run(() => session.StartTunnels(tunnels));
                Status(errors.Count > 0
                    ? Lang.F("status.tunnel_errors", string.Join("; ", errors))
                    : Lang.F("status.tunnels_started", tunnels.Count));
            }
            catch (Exception ex)
            {
                Status(Lang.F("status.tunnel_errors", ex.Message));
            }
        }

        private void RunStartupCommands(TabItem tab, TerminalControl term)
        {
            if (!_tabs.TryGetValue(tab, out var st)) return;
            var text = st.Profile.StartupCommand;
            if (string.IsNullOrWhiteSpace(text)) return;
            var session = tab.Tag as SshSession;
            foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                term.Send(line + "\r");
                try { session?.ApplyShellCommand(line); } catch { }
            }
        }

        private void SetupLogger(TabItem tab, TabState st)
        {
            DisposeLogger(tab, st);
            if (!_settings.LogSessions || !(tab.Content is TerminalControl term)) return;
            try
            {
                st.Logger = new SessionLogger(_settings.LogDirectory, st.Profile.DisplayName);
                term.SetLogger(st.Logger);
                Status(Lang.F("status.logging", st.Logger.FilePath));
            }
            catch (Exception ex)
            {
                st.Logger = null;
                Status(ex.Message);
            }
        }

        private void DisposeLogger(TabItem tab, TabState st)
        {
            if (st.Logger == null) return;
            (tab.Content as TerminalControl)?.SetLogger(null);
            try { st.Logger.Dispose(); } catch { }
            st.Logger = null;
        }

        private void BindConnectionLost(TabItem tab, TerminalControl term, SshSession session)
        {
            if (!_tabs.TryGetValue(tab, out var st)) return;
            UnbindConnectionLost(st);
            Action handler = () => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!term.IsDisconnected) term.ForceDisconnect();
            }));
            st.ConnectionLostHandler = handler;
            st.HandlerSession = session;
            session.ConnectionLost += handler;
        }

        private static void UnbindConnectionLost(TabState st)
        {
            if (st.HandlerSession != null && st.ConnectionLostHandler != null) st.HandlerSession.ConnectionLost -= st.ConnectionLostHandler;
            st.HandlerSession = null;
            st.ConnectionLostHandler = null;
        }

        private void OnTerminalDisconnected(TabItem tab, TerminalControl term)
        {
            if (_exiting || !_tabs.TryGetValue(tab, out var st)) return;
            UpdateTabTitle(tab);
            DisposeLogger(tab, st);
            Status(Lang.F("status.disconnected", st.Profile.DisplayName));
            if (st.Profile.AutoReconnect && !st.Reconnecting && st.AutoReconnectCts == null)
                _ = AutoReconnectLoop(tab, term, st);
        }

        private async Task AutoReconnectLoop(TabItem tab, TerminalControl term, TabState st)
        {
            var cts = new CancellationTokenSource();
            st.AutoReconnectCts = cts;
            try
            {
                for (int i = 0; i < AutoReconnectDelaysSeconds.Length; i++)
                {
                    Status(Lang.F("status.reconnect_in", st.Profile.DisplayName, AutoReconnectDelaysSeconds[i]));
                    try { await Task.Delay(AutoReconnectDelaysSeconds[i] * 1000, cts.Token); }
                    catch (TaskCanceledException) { return; }
                    if (!_tabs.ContainsKey(tab) || !term.IsDisconnected) return;
                    if (await ReconnectTerminal(tab, term, false, i + 1)) return;
                }
                Status(Lang.F("status.reconnect_gave_up", st.Profile.DisplayName));
            }
            finally
            {
                if (st.AutoReconnectCts == cts) st.AutoReconnectCts = null;
                cts.Dispose();
            }
        }

        private async Task<bool> ReconnectTerminal(TabItem tab, TerminalControl term, bool interactive, int attempt)
        {
            if (!_tabs.TryGetValue(tab, out var st) || st.Reconnecting) return false;
            st.Reconnecting = true;
            try
            {
                var old = tab.Tag as SshSession;
                UnbindConnectionLost(st);
                DisposeLogger(tab, st);
                tab.Tag = null;
                if (old != null && !IsSessionUsedByOtherTabs(old, tab)) old.Dispose();
                term.ResetForReconnect();

                var name = st.Profile.DisplayName;
                Status(attempt > 0 ? Lang.F("status.reconnecting_n", name, attempt) : Lang.F("status.reconnecting", name));
                if (attempt > 0) term.WriteNotice(Lang.F("status.reconnecting_n", name, attempt));

                // Use the saved session (it may have been edited), keeping secrets typed earlier.
                var stored = FindStored(st.Profile.Id);
                var runtime = st.Profile;
                if (stored != null)
                {
                    runtime = stored.DeepCopy();
                    if (string.IsNullOrEmpty(runtime.Password)) runtime.Password = st.Profile.Password;
                    if (string.IsNullOrEmpty(runtime.Passphrase)) runtime.Passphrase = st.Profile.Passphrase;
                }

                var (session, profile) = await ConnectAsync(stored, true, interactive, runtime);
                if (session == null)
                {
                    term.MarkDisconnected();
                    UpdateTabTitle(tab);
                    return false;
                }
                if (!_tabs.ContainsKey(tab))
                {
                    session.Dispose();
                    return false;
                }
                st.Profile = profile;
                st.BaseTitle = profile.DisplayName;
                term.Profile = profile;
                tab.Tag = session;
                AttachTerminal(tab, term, session);
                UpdateTabTitle(tab);
                return true;
            }
            finally
            {
                st.Reconnecting = false;
            }
        }

        // ---------- SFTP ----------

        private async void OnSftpClick(object sender, RoutedEventArgs e)
        {
            if (Tabs.SelectedItem is TabItem tab && tab.Content is TerminalControl)
            {
                await OpenSftpFromTerminal(tab);
                return;
            }
            var p = SelectedSession;
            if (p == null) { ShowMessage(Lang.Get("msg.select_session"), Lang.Get("tb.sftp")); return; }
            await OpenSftpForSession(p, null);
        }

        // Opens SFTP over the terminal's connection, starting in the shell's current folder.
        private async Task OpenSftpFromTerminal(TabItem tab)
        {
            if (!_tabs.TryGetValue(tab, out var st) || !(tab.Content is TerminalControl term)) return;
            var source = tab.Tag as SshSession;
            if (term.IsDisconnected || source == null || source.Ssh == null || !source.Ssh.IsConnected)
            {
                ShowMessage(Lang.Get("msg.sftp_disconnected"), Lang.Get("tb.sftp"));
                return;
            }
            var home = source.HomeDirectory;
            var remoteDir = term.TryGetWorkingDirectoryFromPrompt(home) ?? source.CurrentDirectory ?? home;
            Status(Lang.F("status.sftp_opening", st.Profile.Endpoint));

            var session = source;
            try
            {
                await Task.Run(() => source.EnsureSftpChannel());
            }
            catch
            {
                // Fall back to a separate SFTP login.
                var r = await ConnectAsync(FindStored(st.Profile.Id), false, true, st.Profile.DeepCopy());
                if (r.session == null) return;
                session = r.session;
            }
            CreateSftpTab(session, st.Profile, remoteDir);
        }

        private async Task OpenSftpForSession(SessionProfile stored, SessionProfile runtime)
        {
            var (session, profile) = await ConnectAsync(stored, false, true, runtime);
            if (session == null) return;
            CreateSftpTab(session, profile, null);
        }

        private void CreateSftpTab(SshSession session, SessionProfile profile, string remoteDir)
        {
            if (session.Sftp == null || !session.Sftp.IsConnected)
            {
                ShowMessage(Lang.Get("msg.sftp_unavailable"), Lang.Get("tb.sftp"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var stored = FindStored(profile.Id);
            var lastLocal = _settings.LastLocalDirectory;
            var panel = new SftpPanel(session.Sftp, this, Directory.Exists(lastLocal) ? lastLocal : null, remoteDir,
                stored, stored != null ? SaveSessions : (Action)null);
            panel.LocalDirectoryChanged += dir => _settings.LastLocalDirectory = dir;
            var tab = CreateTab(panel, session, profile, "sftp");
            Tabs.SelectedItem = tab;
            Status(Lang.F("status.sftp_connected", profile.Endpoint));
        }

        // ---------- Host keys ----------

        private bool VerifyHostKey(HostKeyInfo info)
        {
            var result = _hostKeys.Verify(info.Host, info.Port, info.Md5);
            if (result == HostKeyStore.VerifyResult.Trusted) return true;
            var hostText = info.Host + (info.Port == 22 ? "" : ":" + info.Port);
            var message = Lang.F(result == HostKeyStore.VerifyResult.Unknown ? "hk.unknown" : "hk.changed", hostText, info.KeyType, info.Sha256, info.Md5);
            var icon = result == HostKeyStore.VerifyResult.Changed ? MessageBoxImage.Warning : MessageBoxImage.Question;
            var answer = MessageBoxResult.No;
            Dispatcher.Invoke(() => answer = ShowMessage(message, Lang.Get("hk.title"), MessageBoxButton.YesNo, icon, MessageBoxResult.No));
            if (answer != MessageBoxResult.Yes) return false;
            _hostKeys.Trust(info.Host, info.Port, info.Md5);
            return true;
        }
    }
}
