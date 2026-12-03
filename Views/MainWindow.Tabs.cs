using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KiroSSH.Models;
using KiroSSH.Services;
using KiroSSH.Terminal;

namespace KiroSSH.Views
{
    // Tab creation, titles, tab context menu, closing and keyboard shortcuts.
    public partial class MainWindow
    {
        private TabItem CreateTab(UIElement content, SshSession session, SessionProfile profile, string kind)
        {
            var tab = new TabItem { Content = content, Tag = session };
            var st = new TabState
            {
                Kind = kind,
                Profile = profile,
                BaseTitle = kind == "sftp" ? "SFTP: " + profile.DisplayName : profile.DisplayName,
                TitleBlock = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }
            };
            var close = new Button
            {
                Content = "✕",
                Width = 18,
                Height = 18,
                Padding = new Thickness(0),
                FontSize = 10,
                Focusable = false,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = Lang.Get("tab.close_tip")
            };
            close.Click += (s, e) => CloseTab(tab);

            var header = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, ToolTip = profile.Endpoint };
            header.Children.Add(st.TitleBlock);
            header.Children.Add(close);
            header.MouseDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Middle) { CloseTab(tab); e.Handled = true; }
            };
            header.ContextMenu = new ContextMenu();
            header.ContextMenuOpening += (s, e) => FillTabMenu(tab, header.ContextMenu);
            tab.Header = header;

            _tabs[tab] = st;
            Tabs.Items.Add(tab);
            UpdateTabTitle(tab);
            return tab;
        }

        private void UpdateTabTitle(TabItem tab)
        {
            if (!_tabs.TryGetValue(tab, out var st)) return;
            bool disconnected = tab.Content is TerminalControl t && t.IsDisconnected;
            st.TitleBlock.Text = (st.CustomTitle ?? st.BaseTitle) + (disconnected ? " " + Lang.Get("tab.disconnected") : "");
            st.TitleBlock.Foreground = disconnected ? Brushes.Gray : SystemColors.ControlTextBrush;
        }

        private void FillTabMenu(TabItem tab, ContextMenu menu)
        {
            menu.Items.Clear();
            if (!_tabs.TryGetValue(tab, out var st)) return;
            var term = tab.Content as TerminalControl;
            int index = Tabs.Items.IndexOf(tab);
            AddMenuItem(menu, Lang.Get("tab.reconnect"), () => _ = ReconnectTerminal(tab, term, true, 0), term != null && term.IsDisconnected && !st.Reconnecting);
            AddMenuItem(menu, Lang.Get("tab.duplicate"), () => DuplicateTab(tab));
            AddMenuItem(menu, Lang.Get("tab.sftp"), () => { Tabs.SelectedItem = tab; _ = OpenSftpFromTerminal(tab); }, term != null && !term.IsDisconnected);
            menu.Items.Add(new Separator());
            AddMenuItem(menu, Lang.Get("tab.rename"), () => RenameTab(tab));
            menu.Items.Add(new Separator());
            AddMenuItem(menu, Lang.Get("tab.close"), () => CloseTab(tab));
            AddMenuItem(menu, Lang.Get("tab.close_others"), () => CloseOtherTabs(tab), Tabs.Items.Count > 1);
            AddMenuItem(menu, Lang.Get("tab.close_right"), () => CloseTabsToTheRight(tab), index >= 0 && index < Tabs.Items.Count - 1);
        }

        private void DuplicateTab(TabItem tab)
        {
            if (!_tabs.TryGetValue(tab, out var st)) return;
            var stored = FindStored(st.Profile.Id);
            if (st.Kind == "sftp") _ = OpenSftpForSession(stored, st.Profile.DeepCopy());
            else _ = ConnectNewTerminal(stored, st.Profile.DeepCopy());
        }

        private void RenameTab(TabItem tab)
        {
            if (!_tabs.TryGetValue(tab, out var st)) return;
            var name = InputBox.Show(Lang.Get("tab.rename"), Lang.Get("tab.rename_prompt"), st.CustomTitle ?? st.BaseTitle, this);
            if (name == null) return;
            st.CustomTitle = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            UpdateTabTitle(tab);
        }

        private void CloseOtherTabs(TabItem keep)
        {
            foreach (var t in Tabs.Items.OfType<TabItem>().Where(x => x != keep).ToList()) CloseTab(t);
        }

        private void CloseTabsToTheRight(TabItem tab)
        {
            int index = Tabs.Items.IndexOf(tab);
            foreach (var t in Tabs.Items.OfType<TabItem>().Skip(index + 1).ToList()) CloseTab(t);
        }

        private bool IsSessionUsedByOtherTabs(SshSession session, TabItem except = null)
        {
            return Tabs.Items.OfType<TabItem>().Any(t => t != except && ReferenceEquals(t.Tag, session));
        }

        private void CloseTab(TabItem tab)
        {
            var session = tab.Tag as SshSession;
            if (_tabs.TryGetValue(tab, out var st))
            {
                st.AutoReconnectCts?.Cancel();
                UnbindConnectionLost(st);
                DisposeLogger(tab, st);
                _tabs.Remove(tab);
            }
            Tabs.Items.Remove(tab);
            try
            {
                if (tab.Content is TerminalControl tc) tc.Close();
                if (tab.Content is IDisposable d) d.Dispose();
                if (session != null && !IsSessionUsedByOtherTabs(session)) session.Dispose();
            }
            catch
            {
                // Closing must never fail because the connection is already broken.
            }
        }

        private void SwitchTab(int direction)
        {
            int count = Tabs.Items.Count;
            if (count == 0) return;
            Tabs.SelectedIndex = ((Tabs.SelectedIndex + direction) % count + count) % count;
        }

        private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // SelectionChanged also bubbles up from lists inside the tabs.
            if (!ReferenceEquals(e.OriginalSource, Tabs)) return;
            Dispatcher.BeginInvoke(new Action(() => (Tabs.SelectedContent as TerminalControl)?.Focus()), DispatcherPriority.Input);
        }

        private TerminalControl GetActiveTerminal() => (Tabs.SelectedItem as TabItem)?.Content as TerminalControl;

        // Shortcuts use Ctrl+Shift so plain Ctrl+W / Ctrl+F still reach the shell (bash uses them).
        private void OnMainKeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            bool ctrl = (mods & ModifierKeys.Control) != 0;
            bool shift = (mods & ModifierKeys.Shift) != 0;
            bool alt = (mods & ModifierKeys.Alt) != 0;

            if (ctrl && !alt && key == Key.Tab)
            {
                SwitchTab(shift ? -1 : 1);
                e.Handled = true;
                return;
            }
            if (!ctrl || !shift || alt) return;
            var tab = Tabs.SelectedItem as TabItem;
            switch (key)
            {
                case Key.W:
                    if (tab != null) CloseTab(tab);
                    e.Handled = true;
                    break;
                case Key.F:
                    ToggleSearchBar();
                    e.Handled = true;
                    break;
                case Key.B:
                    ToggleCommandBar();
                    e.Handled = true;
                    break;
                case Key.D:
                    if (tab != null) DuplicateTab(tab);
                    e.Handled = true;
                    break;
            }
        }
    }
}
