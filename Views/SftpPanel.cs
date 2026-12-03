using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using KiroSSH.Models;
using KiroSSH.Services;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;

namespace KiroSSH.Views
{
    public class SftpPanel : UserControl, IDisposable
    {
        private const string DrivesView = "::drives";
        private const string RemoteDragFormat = "KiroSSH.RemoteEntries";

        private sealed class Pane
        {
            public bool IsLocal;
            public ListView List;
            public TextBox PathBox;
            public TextBlock Footer;
            public Button Back, Forward;
            public string Dir;
            public string SortKey = "Name";
            public bool SortDescending;
            public List<FileEntry> Items = new List<FileEntry>();
            public readonly NavigationHistory History = new NavigationHistory();
            public readonly Dictionary<GridViewColumn, string> ColumnKeys = new Dictionary<GridViewColumn, string>();
            public readonly Dictionary<GridViewColumn, string> ColumnLabels = new Dictionary<GridViewColumn, string>();
            public Point DragStart;
            public bool DragArmed;
            public ListViewItem PendingSingleSelect;
        }

        private sealed class TransferItem
        {
            public string Src;
            public string Dest;
            public long Size;
            public bool IsDir;
        }

        private sealed class BatchResult
        {
            public int Done, Skipped, Failed;
            public bool Cancelled, Aborted;
        }

        private readonly SftpClient _sftp;
        private readonly Window _owner;
        private readonly SessionProfile _profile;
        private readonly Action _saveProfile;
        private readonly SemaphoreSlim _transferLock = new SemaphoreSlim(1, 1);
        private readonly RemoteFileEditor _editor;
        private readonly Pane _local = new Pane { IsLocal = true };
        private readonly Pane _remote = new Pane { IsLocal = false };
        private readonly string _remoteHome;
        private TextBlock _status;
        private List<FileEntry> _draggedRemote;
        private bool _disposed;

        public event Action<string> LocalDirectoryChanged;

        public SftpPanel(SftpClient sftp, Window owner, string initialLocalDirectory, string initialRemoteDirectory,
            SessionProfile bookmarkProfile = null, Action saveProfile = null)
        {
            _sftp = sftp;
            _owner = owner;
            _profile = bookmarkProfile;
            _saveProfile = saveProfile;
            _profile?.EnsureCollections();
            try { _remoteHome = _sftp.WorkingDirectory; } catch { _remoteHome = "/"; }

            _editor = new RemoteFileEditor(sftp);
            _editor.Uploaded += (path, size) => Dispatcher.BeginInvoke((Action)(() =>
            {
                SetStatus(Lang.F("sftp.edit_uploaded", path, size));
                if (PathUtil.RemoteParent(path) == _remote.Dir) Refresh(_remote);
            }));
            _editor.UploadFailed += (path, message) => Dispatcher.BeginInvoke((Action)(() =>
            {
                SetStatus(Lang.F("sftp.edit_failed", path, message));
                MessageBox.Show(OwnerWindow, Lang.F("sftp.edit_failed", path, message), Lang.Get("sftp.remote"), MessageBoxButton.OK, MessageBoxImage.Error);
            }));

            Content = Build();

            var local = !string.IsNullOrEmpty(initialLocalDirectory) && Directory.Exists(initialLocalDirectory)
                ? initialLocalDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            NavigateLocal(local, true, true, false);

            foreach (var candidate in new[] { initialRemoteDirectory, _remoteHome, "/" })
            {
                if (!string.IsNullOrEmpty(candidate) && NavigateRemote(candidate, true, true, false)) break;
            }
        }

        private Window OwnerWindow => Window.GetWindow(this) ?? _owner;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _editor.Dispose();
        }

        private void SetStatus(string text) => _status.Text = text;

        // ---------- UI construction ----------

        private UIElement Build()
        {
            var root = new DockPanel();
            _status = new TextBlock { Margin = new Thickness(6, 3, 6, 3), Foreground = Brushes.DimGray, TextTrimming = TextTrimming.CharacterEllipsis };
            var statusBorder = new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 1, 0, 0), Child = _status };
            DockPanel.SetDock(statusBorder, Dock.Bottom);
            root.Children.Add(statusBorder);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var left = BuildPane(_local);
            grid.Children.Add(left);

            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
            var up = new Button { Content = Lang.Get("sftp.upload"), ToolTip = Lang.Get("sftp.upload_tip"), Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(8, 4, 8, 4) };
            up.Click += (s, e) => Upload();
            var down = new Button { Content = Lang.Get("sftp.download"), ToolTip = Lang.Get("sftp.download_tip"), Padding = new Thickness(8, 4, 8, 4) };
            down.Click += (s, e) => Download();
            mid.Children.Add(up);
            mid.Children.Add(down);
            Grid.SetColumn(mid, 1);
            grid.Children.Add(mid);

            var right = BuildPane(_remote);
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);

            root.Children.Add(grid);
            return root;
        }

        private static Button IconButton(string text, string tip, Action action)
        {
            var b = new Button { Content = text, ToolTip = tip, MinWidth = 26, Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 0, 3, 0) };
            b.Click += (s, e) => action();
            return b;
        }

        private UIElement BuildPane(Pane pane)
        {
            var grid = new Grid { Margin = new Thickness(2) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
            var title = new TextBlock { Text = Lang.Get(pane.IsLocal ? "sftp.local" : "sftp.remote"), FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0) };
            DockPanel.SetDock(title, Dock.Left);
            header.Children.Add(title);
            var bar = new StackPanel { Orientation = Orientation.Horizontal };
            pane.Back = IconButton("◀", Lang.Get("sftp.back"), () => GoBack(pane));
            pane.Forward = IconButton("▶", Lang.Get("sftp.forward"), () => GoForward(pane));
            bar.Children.Add(pane.Back);
            bar.Children.Add(pane.Forward);
            bar.Children.Add(IconButton("↑", Lang.Get("sftp.up"), () => GoUp(pane)));
            bar.Children.Add(IconButton("↻", Lang.Get("sftp.refresh"), () => Refresh(pane)));
            bar.Children.Add(IconButton(Lang.Get("sftp.newfolder"), Lang.Get("sftp.newfolder"), () => NewFolder(pane)));
            if (!pane.IsLocal && _profile != null)
            {
                Button bookmarks = null;
                bookmarks = IconButton("★ " + Lang.Get("sftp.bookmarks"), Lang.Get("sftp.bookmarks"), () => ShowBookmarks(bookmarks));
                bar.Children.Add(bookmarks);
            }
            header.Children.Add(bar);
            grid.Children.Add(header);

            pane.PathBox = new TextBox { Margin = new Thickness(0, 0, 0, 3) };
            pane.PathBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { Navigate(pane, pane.PathBox.Text, true, false, false); pane.List.Focus(); e.Handled = true; }
                else if (e.Key == Key.Escape) { RestorePathBox(pane); pane.List.Focus(); e.Handled = true; }
            };
            Grid.SetRow(pane.PathBox, 1);
            grid.Children.Add(pane.PathBox);

            pane.List = MakeList(pane);
            Grid.SetRow(pane.List, 2);
            grid.Children.Add(pane.List);

            pane.Footer = new TextBlock { Foreground = Brushes.Gray, Margin = new Thickness(2, 2, 2, 0) };
            Grid.SetRow(pane.Footer, 3);
            grid.Children.Add(pane.Footer);

            var border = new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Child = grid };
            border.MouseDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.XButton1) { GoBack(pane); e.Handled = true; }
                else if (e.ChangedButton == MouseButton.XButton2) { GoForward(pane); e.Handled = true; }
            };
            return border;
        }

        private ListView MakeList(Pane pane)
        {
            var gv = new GridView();
            AddColumn(pane, gv, "Name", Lang.Get("sftp.col_name"), "DisplayName", 260);
            AddColumn(pane, gv, "Size", Lang.Get("sftp.col_size"), "SizeText", 90);
            AddColumn(pane, gv, "Modified", Lang.Get("sftp.col_modified"), "Modified", 135);
            var lv = new ListView { View = gv, SelectionMode = SelectionMode.Extended, AllowDrop = true };
            lv.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler((s, e) => OnHeaderClick(pane, e)));
            lv.MouseDoubleClick += (s, e) =>
            {
                var item = ItemsControl.ContainerFromElement(lv, e.OriginalSource as DependencyObject) as ListViewItem;
                if (item?.Content is FileEntry fe) OpenItem(pane, fe);
            };
            lv.KeyDown += (s, e) => OnListKeyDown(pane, e);
            lv.SelectionChanged += (s, e) => UpdateFooter(pane);
            lv.ContextMenu = new ContextMenu();
            lv.ContextMenuOpening += (s, e) => FillContextMenu(pane, lv.ContextMenu);
            lv.PreviewMouseLeftButtonDown += (s, e) => OnPreviewMouseDown(pane, e);
            lv.PreviewMouseMove += (s, e) => OnPreviewMouseMove(pane, e);
            lv.PreviewMouseLeftButtonUp += (s, e) => OnPreviewMouseUp(pane);
            lv.DragOver += (s, e) => OnDragOver(pane, e);
            lv.Drop += (s, e) => OnDrop(pane, e);
            return lv;
        }

        private static void AddColumn(Pane pane, GridView gv, string key, string label, string binding, double width)
        {
            var col = new GridViewColumn { Header = label, Width = width, DisplayMemberBinding = new Binding(binding) };
            pane.ColumnKeys[col] = key;
            pane.ColumnLabels[col] = label;
            gv.Columns.Add(col);
        }

        private void OnHeaderClick(Pane pane, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is GridViewColumnHeader header) || header.Column == null) return;
            if (!pane.ColumnKeys.TryGetValue(header.Column, out var key)) return;
            if (pane.SortKey == key) pane.SortDescending = !pane.SortDescending;
            else { pane.SortKey = key; pane.SortDescending = false; }
            Show(pane, pane.Items, SelectedNames(pane));
        }

        private void UpdateHeaders(Pane pane)
        {
            foreach (var kv in pane.ColumnKeys)
            {
                var label = pane.ColumnLabels[kv.Key];
                kv.Key.Header = kv.Value == pane.SortKey ? label + (pane.SortDescending ? " ▼" : " ▲") : label;
            }
        }

        // ---------- Listing and navigation ----------

        private void Show(Pane pane, List<FileEntry> items, ICollection<string> selectNames)
        {
            pane.Items = items;
            var sorted = FileEntry.Sort(items, pane.SortKey, pane.SortDescending);
            pane.List.ItemsSource = sorted;
            if (selectNames != null && selectNames.Count > 0)
            {
                foreach (var item in sorted)
                {
                    if (selectNames.Contains(item.Name)) pane.List.SelectedItems.Add(item);
                }
                if (pane.List.SelectedItem != null) pane.List.ScrollIntoView(pane.List.SelectedItem);
            }
            UpdateHeaders(pane);
            UpdateFooter(pane);
        }

        private HashSet<string> SelectedNames(Pane pane) =>
            new HashSet<string>(pane.List.SelectedItems.Cast<FileEntry>().Select(x => x.Name));

        private void UpdateFooter(Pane pane)
        {
            int count = pane.Items.Count(x => !x.IsParent);
            pane.Footer.Text = Lang.F("sftp.items", count, Selected(pane).Count);
        }

        private void RestorePathBox(Pane pane)
        {
            pane.PathBox.Text = pane.IsLocal && pane.Dir == DrivesView ? Lang.Get("sftp.computer") : pane.Dir ?? "";
        }

        private void UpdateNav(Pane pane)
        {
            pane.Back.IsEnabled = pane.History.CanGoBack;
            pane.Forward.IsEnabled = pane.History.CanGoForward;
        }

        private bool Navigate(Pane pane, string path, bool record, bool quiet, bool keepSelection) =>
            pane.IsLocal ? NavigateLocal(path, record, quiet, keepSelection) : NavigateRemote(path, record, quiet, keepSelection);

        private void ShowCannotOpen(string path, string message, bool local)
        {
            MessageBox.Show(OwnerWindow, Lang.F("sftp.cannot_open", path, message), Lang.Get(local ? "sftp.local" : "sftp.remote"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private bool NavigateLocal(string path, bool record, bool quiet, bool keepSelection)
        {
            string target = path?.Trim().Trim('"');
            if (string.IsNullOrEmpty(target) || target == Lang.Get("sftp.computer")) target = DrivesView;
            List<FileEntry> items;
            try
            {
                if (target != DrivesView)
                {
                    target = Environment.ExpandEnvironmentVariables(target);
                    // A relative path is relative to the folder being shown, not to the program.
                    if (!Path.IsPathRooted(target) && _local.Dir != null && _local.Dir != DrivesView) target = Path.Combine(_local.Dir, target);
                    target = Path.GetFullPath(target);
                    if (!Directory.Exists(target)) throw new DirectoryNotFoundException(target);
                }
                items = ListLocal(target);
            }
            catch (Exception ex)
            {
                if (!quiet) ShowCannotOpen(path, ex.Message, true);
                RestorePathBox(_local);
                return false;
            }
            var keep = keepSelection && target == _local.Dir ? SelectedNames(_local) : null;
            _local.Dir = target;
            RestorePathBox(_local);
            Show(_local, items, keep);
            if (record) _local.History.Visit(target);
            UpdateNav(_local);
            if (target != DrivesView) LocalDirectoryChanged?.Invoke(target);
            return true;
        }

        private static List<FileEntry> ListLocal(string path)
        {
            var items = new List<FileEntry>();
            if (path == DrivesView)
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!d.IsReady) continue;
                        var label = d.Name;
                        try { if (!string.IsNullOrEmpty(d.VolumeLabel)) label += " (" + d.VolumeLabel + ")"; } catch { }
                        items.Add(new FileEntry { Name = label, IsDirectory = true, IsDrive = true, FullPath = d.RootDirectory.FullName });
                    }
                    catch
                    {
                        // Drive not accessible.
                    }
                }
                return items;
            }

            var parent = Directory.GetParent(path);
            items.Add(new FileEntry { Name = "..", IsDirectory = true, FullPath = parent != null ? parent.FullName : DrivesView });
            foreach (var info in new DirectoryInfo(path).EnumerateFileSystemInfos())
            {
                try
                {
                    var attrs = info.Attributes;
                    // Hide protected operating-system files, like Explorer does.
                    if ((attrs & FileAttributes.Hidden) != 0 && (attrs & FileAttributes.System) != 0) continue;
                    bool isDir = (attrs & FileAttributes.Directory) != 0;
                    items.Add(new FileEntry
                    {
                        Name = info.Name,
                        IsDirectory = isDir,
                        Size = isDir ? 0 : ((FileInfo)info).Length,
                        ModifiedTime = info.LastWriteTime,
                        FullPath = info.FullName
                    });
                }
                catch
                {
                    // Entries such as reserved device names ("nul") cannot be read; skip them.
                }
            }
            return items;
        }

        private bool NavigateRemote(string path, bool record, bool quiet, bool keepSelection)
        {
            if (_sftp == null || !_sftp.IsConnected)
            {
                if (!quiet) MessageBox.Show(OwnerWindow, Lang.Get("msg.sftp_unavailable"), Lang.Get("sftp.remote"));
                return false;
            }
            string target = string.IsNullOrWhiteSpace(path) ? "/" : path.Trim();
            if (target == "~") target = _remoteHome ?? "/";
            else if (target.StartsWith("~/", StringComparison.Ordinal)) target = PathUtil.RemoteJoin(_remoteHome ?? "/", target.Substring(2));
            else if (!target.StartsWith("/", StringComparison.Ordinal)) target = PathUtil.RemoteJoin(_remote.Dir ?? "/", target);
            target = PathUtil.NormalizeUnixPath(target);

            List<FileEntry> items;
            try
            {
                items = ListRemote(target);
            }
            catch (Exception ex)
            {
                if (!quiet) ShowCannotOpen(target, ex.Message, false);
                RestorePathBox(_remote);
                return false;
            }
            var keep = keepSelection && target == _remote.Dir ? SelectedNames(_remote) : null;
            _remote.Dir = target;
            RestorePathBox(_remote);
            Show(_remote, items, keep);
            if (record) _remote.History.Visit(target);
            UpdateNav(_remote);
            return true;
        }

        private List<FileEntry> ListRemote(string path)
        {
            var items = new List<FileEntry>();
            if (path != "/") items.Add(new FileEntry { Name = "..", IsDirectory = true, FullPath = PathUtil.RemoteParent(path) });
            foreach (var f in _sftp.ListDirectory(path))
            {
                if (f.Name == "." || f.Name == "..") continue;
                var entry = BuildRemoteEntry(f);
                if (entry != null) items.Add(entry);
            }
            return items;
        }

        private FileEntry BuildRemoteEntry(ISftpFile f)
        {
            try
            {
                bool isDir = false, isLink = false;
                try { isDir = f.IsDirectory; } catch { }
                try { isLink = f.IsSymbolicLink; } catch { }
                if (isLink)
                {
                    // Show symlinks to folders (e.g. /bin) as folders so they can be opened.
                    try { isDir = _sftp.GetAttributes(f.FullName).IsDirectory; } catch { }
                }
                long size = 0;
                try { size = f.Length; } catch { }
                DateTime modified = DateTime.MinValue;
                try { modified = f.LastWriteTime; } catch { }
                return new FileEntry { Name = f.Name, IsDirectory = isDir, IsSymlink = isLink, Size = size, ModifiedTime = modified, FullPath = f.FullName };
            }
            catch
            {
                return null;
            }
        }

        private void Refresh(Pane pane)
        {
            if (pane.Dir != null) Navigate(pane, pane.Dir, false, false, true);
        }

        private void RefreshAndSelect(Pane pane, string name)
        {
            if (pane.Dir == null) return;
            Navigate(pane, pane.Dir, false, false, false);
            if (name != null) Show(pane, pane.Items, new HashSet<string> { name });
        }

        private void GoUp(Pane pane)
        {
            if (pane.Dir == null) return;
            if (pane.IsLocal)
            {
                if (pane.Dir == DrivesView) return;
                var parent = Directory.GetParent(pane.Dir);
                NavigateLocal(parent != null ? parent.FullName : DrivesView, true, false, false);
            }
            else if (pane.Dir != "/")
            {
                NavigateRemote(PathUtil.RemoteParent(pane.Dir), true, false, false);
            }
        }

        private void GoBack(Pane pane)
        {
            var target = pane.History.PeekBack();
            if (target != null && Navigate(pane, target, false, false, false)) pane.History.GoBack();
            UpdateNav(pane);
        }

        private void GoForward(Pane pane)
        {
            var target = pane.History.PeekForward();
            if (target != null && Navigate(pane, target, false, false, false)) pane.History.GoForward();
            UpdateNav(pane);
        }

        private static List<FileEntry> Selected(Pane pane) =>
            pane.List.SelectedItems.Cast<FileEntry>().Where(x => !x.IsParent && !x.IsDrive).ToList();

        private void OpenItem(Pane pane, FileEntry entry)
        {
            if (entry == null) return;
            if (entry.IsDirectory)
            {
                Navigate(pane, entry.FullPath, true, false, false);
                return;
            }
            if (pane.IsLocal)
            {
                try { Process.Start(new ProcessStartInfo(entry.FullPath) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(OwnerWindow, Lang.F("sftp.op_failed", ex.Message), Lang.Get("sftp.local")); }
            }
            else
            {
                _ = EditRemoteAsync(entry);
            }
        }

        // ---------- Keyboard, menus, bookmarks ----------

        private void OnListKeyDown(Pane pane, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
            if (alt && key == Key.Left) { GoBack(pane); e.Handled = true; return; }
            if (alt && key == Key.Right) { GoForward(pane); e.Handled = true; return; }
            if (alt && key == Key.Up) { GoUp(pane); e.Handled = true; return; }
            switch (key)
            {
                case Key.Enter:
                    var sel = pane.List.SelectedItems.Cast<FileEntry>().ToList();
                    if (sel.Count == 1) OpenItem(pane, sel[0]);
                    else if (sel.Count > 1) { if (pane.IsLocal) Upload(); else Download(); }
                    e.Handled = true;
                    break;
                case Key.Back: GoUp(pane); e.Handled = true; break;
                case Key.F5: Refresh(pane); e.Handled = true; break;
                case Key.F2: Rename(pane); e.Handled = true; break;
                case Key.Delete: _ = DeleteAsync(pane); e.Handled = true; break;
            }
        }

        private static void AddMenuItem(ItemsControl menu, string header, bool enabled, Action action)
        {
            // A TextBlock header keeps underscores in paths from being treated as access keys.
            var item = new MenuItem { Header = new TextBlock { Text = header }, IsEnabled = enabled };
            item.Click += (s, e) => action();
            menu.Items.Add(item);
        }

        private void FillContextMenu(Pane pane, ContextMenu menu)
        {
            menu.Items.Clear();
            var sel = Selected(pane);
            var first = sel.FirstOrDefault();
            bool one = sel.Count == 1;
            bool realFolder = pane.Dir != null && pane.Dir != DrivesView;
            if (pane.IsLocal)
            {
                AddMenuItem(menu, Lang.Get("sftp.upload"), sel.Count > 0 && _remote.Dir != null, Upload);
                AddMenuItem(menu, Lang.Get("sftp.open"), one, () => OpenItem(pane, first));
            }
            else
            {
                AddMenuItem(menu, Lang.Get("sftp.download"), sel.Count > 0 && _local.Dir != null && _local.Dir != DrivesView, Download);
                AddMenuItem(menu, Lang.Get("sftp.edit"), one && !first.IsDirectory, () => _ = EditRemoteAsync(first));
                AddMenuItem(menu, Lang.Get("sftp.open"), one && first.IsDirectory, () => OpenItem(pane, first));
            }
            menu.Items.Add(new Separator());
            AddMenuItem(menu, Lang.Get("sftp.rename"), one, () => Rename(pane));
            AddMenuItem(menu, Lang.Get("sftp.delete"), sel.Count > 0, () => _ = DeleteAsync(pane));
            AddMenuItem(menu, Lang.Get("sftp.newfolder"), realFolder, () => NewFolder(pane));
            menu.Items.Add(new Separator());
            AddMenuItem(menu, Lang.Get("sftp.copy_path"), sel.Count > 0 || realFolder, () => CopyPaths(pane, sel));
            if (pane.IsLocal)
                AddMenuItem(menu, Lang.Get("sftp.show_explorer"), realFolder, () => ShowInExplorer(first?.FullPath ?? pane.Dir));
            else if (_profile != null)
                AddMenuItem(menu, Lang.Get("sftp.add_bookmark"), pane.Dir != null && !_profile.RemoteBookmarks.Contains(pane.Dir), AddBookmark);
            AddMenuItem(menu, Lang.Get("sftp.refresh"), pane.Dir != null, () => Refresh(pane));
        }

        private void CopyPaths(Pane pane, List<FileEntry> sel)
        {
            var text = sel.Count > 0 ? string.Join(Environment.NewLine, sel.Select(x => x.FullPath)) : pane.Dir;
            try { Clipboard.SetText(text); } catch { }
        }

        private static void ShowInExplorer(string path)
        {
            try
            {
                if (File.Exists(path) || Directory.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch
            {
                // Explorer could not be started.
            }
        }

        private void ShowBookmarks(Button anchor)
        {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            var list = _profile.RemoteBookmarks;
            if (list.Count == 0) menu.Items.Add(new MenuItem { Header = new TextBlock { Text = Lang.Get("sftp.no_bookmarks") }, IsEnabled = false });
            foreach (var b in list.ToList())
            {
                var target = b;
                AddMenuItem(menu, target, true, () => NavigateRemote(target, true, false, false));
            }
            menu.Items.Add(new Separator());
            bool has = _remote.Dir != null && list.Contains(_remote.Dir);
            AddMenuItem(menu, Lang.Get("sftp.add_bookmark"), _remote.Dir != null && !has, AddBookmark);
            AddMenuItem(menu, Lang.Get("sftp.remove_bookmark"), has, () =>
            {
                list.Remove(_remote.Dir);
                _saveProfile?.Invoke();
            });
            menu.IsOpen = true;
        }

        private void AddBookmark()
        {
            if (_profile == null || _remote.Dir == null || _profile.RemoteBookmarks.Contains(_remote.Dir)) return;
            _profile.RemoteBookmarks.Add(_remote.Dir);
            _saveProfile?.Invoke();
            SetStatus(Lang.Get("sftp.add_bookmark") + ": " + _remote.Dir);
        }

        // ---------- File operations ----------

        private void NewFolder(Pane pane)
        {
            if (pane.Dir == null || pane.Dir == DrivesView) return;
            var name = InputBox.Show(Lang.Get("sftp.newfolder"), Lang.Get("sftp.newfolder_prompt"), "new_folder", OwnerWindow);
            if (string.IsNullOrWhiteSpace(name)) return;
            name = name.Trim();
            try
            {
                if (pane.IsLocal) Directory.CreateDirectory(Path.Combine(pane.Dir, name));
                else _sftp.CreateDirectory(PathUtil.RemoteJoin(pane.Dir, name));
                RefreshAndSelect(pane, name);
            }
            catch (Exception ex)
            {
                MessageBox.Show(OwnerWindow, Lang.F("sftp.op_failed", ex.Message), Lang.Get("sftp.newfolder"));
            }
        }

        private void Rename(Pane pane)
        {
            var sel = Selected(pane);
            if (sel.Count != 1) return;
            var fe = sel[0];
            var name = InputBox.Show(Lang.Get("sftp.rename"), Lang.Get("sftp.rename_prompt"), fe.Name, OwnerWindow);
            if (string.IsNullOrWhiteSpace(name) || name == fe.Name) return;
            name = name.Trim();
            try
            {
                if (pane.IsLocal)
                {
                    var target = Path.Combine(pane.Dir, name);
                    if (fe.IsDirectory) Directory.Move(fe.FullPath, target);
                    else File.Move(fe.FullPath, target);
                }
                else
                {
                    _sftp.RenameFile(fe.FullPath, PathUtil.RemoteJoin(pane.Dir, name));
                }
                RefreshAndSelect(pane, name);
            }
            catch (Exception ex)
            {
                MessageBox.Show(OwnerWindow, Lang.F("sftp.op_failed", ex.Message), Lang.Get("sftp.rename"));
            }
        }

        private async Task DeleteAsync(Pane pane)
        {
            var sel = Selected(pane);
            if (sel.Count == 0) return;
            var question = pane.IsLocal
                ? Lang.F("sftp.confirm_delete", sel.Count) + "\n\n" + Lang.Get("sftp.recycle")
                : Lang.F("sftp.confirm_delete_remote", sel.Count);
            if (MessageBox.Show(OwnerWindow, question, Lang.Get("sftp.delete"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            var errors = new List<string>();
            Cursor = Cursors.Wait;
            try
            {
                if (pane.IsLocal)
                {
                    foreach (var fe in sel)
                    {
                        try
                        {
                            // Local deletes go to the Recycle Bin so they can be undone.
                            if (fe.IsDirectory)
                                Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(fe.FullPath, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                            else
                                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(fe.FullPath, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                        }
                        catch (Exception ex)
                        {
                            errors.Add(fe.Name + ": " + ex.Message);
                        }
                    }
                }
                else
                {
                    await Task.Run(() =>
                    {
                        foreach (var fe in sel)
                        {
                            try { RemoteDelete(fe.FullPath, fe.IsDirectory && !fe.IsSymlink); }
                            catch (Exception ex) { errors.Add(fe.Name + ": " + ex.Message); }
                        }
                    });
                }
            }
            finally
            {
                Cursor = null;
            }
            Refresh(pane);
            if (errors.Count > 0)
                MessageBox.Show(OwnerWindow, Lang.F("sftp.op_failed", string.Join("\n", errors.Take(10))), Lang.Get("sftp.delete"));
        }

        private void RemoteDelete(string path, bool isDir)
        {
            if (isDir)
            {
                foreach (var f in _sftp.ListDirectory(path))
                {
                    if (f.Name == "." || f.Name == "..") continue;
                    // Never follow symlinks when deleting recursively; delete the link itself.
                    RemoteDelete(f.FullName, f.IsDirectory && !f.IsSymbolicLink);
                }
                _sftp.DeleteDirectory(path);
            }
            else
            {
                _sftp.DeleteFile(path);
            }
        }

        private async Task EditRemoteAsync(FileEntry entry)
        {
            if (entry == null || entry.IsDirectory) return;
            SetStatus(Lang.F("sftp.edit_opening", entry.Name));
            try
            {
                await _editor.OpenAsync(entry.FullPath);
                SetStatus(Lang.F("sftp.edit_watching", entry.FullPath));
            }
            catch (Exception ex)
            {
                SetStatus(Lang.F("sftp.op_failed", ex.Message));
                MessageBox.Show(OwnerWindow, Lang.F("sftp.op_failed", ex.Message), Lang.Get("sftp.edit"));
            }
        }

        // ---------- Drag and drop ----------

        private void OnPreviewMouseDown(Pane pane, MouseButtonEventArgs e)
        {
            pane.DragArmed = false;
            pane.PendingSingleSelect = null;
            if (e.ClickCount != 1) return;
            var item = ItemsControl.ContainerFromElement(pane.List, e.OriginalSource as DependencyObject) as ListViewItem;
            if (item == null || !(item.Content is FileEntry fe) || fe.IsParent || fe.IsDrive) return;
            pane.DragArmed = true;
            pane.DragStart = e.GetPosition(pane.List);
            // Keep a multi-selection when pressing on one of its items, so all of them can be dragged.
            if (item.IsSelected && pane.List.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None)
            {
                pane.PendingSingleSelect = item;
                e.Handled = true;
            }
        }

        private void OnPreviewMouseUp(Pane pane)
        {
            // A click without dragging on a multi-selection selects just that item.
            if (pane.PendingSingleSelect != null)
            {
                var item = pane.PendingSingleSelect;
                pane.PendingSingleSelect = null;
                pane.List.SelectedItems.Clear();
                item.IsSelected = true;
                item.Focus();
            }
            pane.DragArmed = false;
        }

        private void OnPreviewMouseMove(Pane pane, MouseEventArgs e)
        {
            if (!pane.DragArmed || e.LeftButton != MouseButtonState.Pressed) return;
            var pos = e.GetPosition(pane.List);
            if (Math.Abs(pos.X - pane.DragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(pos.Y - pane.DragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            pane.DragArmed = false;
            pane.PendingSingleSelect = null;
            var sel = Selected(pane);
            if (sel.Count == 0) return;
            if (pane.IsLocal)
            {
                var data = new DataObject(DataFormats.FileDrop, sel.Select(x => x.FullPath).ToArray());
                DragDrop.DoDragDrop(pane.List, data, DragDropEffects.Copy);
            }
            else
            {
                _draggedRemote = sel;
                DragDrop.DoDragDrop(pane.List, new DataObject(RemoteDragFormat, "remote"), DragDropEffects.Copy);
                _draggedRemote = null;
            }
        }

        private void OnDragOver(Pane pane, DragEventArgs e)
        {
            bool ok = pane.IsLocal
                ? e.Data.GetDataPresent(RemoteDragFormat) && _draggedRemote != null && _local.Dir != DrivesView
                : e.Data.GetDataPresent(DataFormats.FileDrop) && _remote.Dir != null;
            e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnDrop(Pane pane, DragEventArgs e)
        {
            e.Handled = true;
            if (pane.IsLocal)
            {
                if (_draggedRemote != null && e.Data.GetDataPresent(RemoteDragFormat)) StartDownload(_draggedRemote.ToList(), _local.Dir);
            }
            else if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                StartUpload(files.ToList(), _remote.Dir);
            }
        }

        // ---------- Transfers ----------

        private void Upload()
        {
            var sel = Selected(_local);
            if (sel.Count == 0) { MessageBox.Show(OwnerWindow, Lang.Get("sftp.select_local"), Lang.Get("sftp.upload")); return; }
            StartUpload(sel.Select(x => x.FullPath).ToList(), _remote.Dir);
        }

        private void Download()
        {
            var sel = Selected(_remote);
            if (sel.Count == 0) { MessageBox.Show(OwnerWindow, Lang.Get("sftp.select_remote"), Lang.Get("sftp.download")); return; }
            StartDownload(sel, _local.Dir);
        }

        private void StartUpload(List<string> localPaths, string remoteDir)
        {
            if (remoteDir == null) return;
            _ = RunTransferBatchAsync(Lang.Get("sftp.uploading"), true, () => CollectUpload(localPaths, remoteDir));
        }

        private void StartDownload(List<FileEntry> entries, string localDir)
        {
            if (string.IsNullOrEmpty(localDir) || localDir == DrivesView)
            {
                MessageBox.Show(OwnerWindow, Lang.Get("sftp.choose_local_folder"), Lang.Get("sftp.download"));
                return;
            }
            _ = RunTransferBatchAsync(Lang.Get("sftp.downloading"), false, () => CollectDownload(entries, localDir));
        }

        private static List<TransferItem> CollectUpload(List<string> paths, string remoteDir)
        {
            var items = new List<TransferItem>();
            foreach (var p in paths)
            {
                if (Directory.Exists(p))
                {
                    var name = new DirectoryInfo(p).Name;
                    if (name.EndsWith("\\", StringComparison.Ordinal)) continue; // drive root
                    CollectLocalDir(p, PathUtil.RemoteJoin(remoteDir, name), items);
                }
                else if (File.Exists(p))
                {
                    items.Add(new TransferItem { Src = p, Dest = PathUtil.RemoteJoin(remoteDir, Path.GetFileName(p)), Size = new FileInfo(p).Length });
                }
            }
            return items;
        }

        private static void CollectLocalDir(string dir, string remoteBase, List<TransferItem> items)
        {
            // Folders are listed too, so empty folders are created and existing ones are merged.
            items.Add(new TransferItem { Src = dir, Dest = remoteBase, IsDir = true });
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir))
                {
                    try { items.Add(new TransferItem { Src = file, Dest = PathUtil.RemoteJoin(remoteBase, Path.GetFileName(file)), Size = new FileInfo(file).Length }); }
                    catch { }
                }
                foreach (var sub in Directory.EnumerateDirectories(dir))
                    CollectLocalDir(sub, PathUtil.RemoteJoin(remoteBase, Path.GetFileName(sub)), items);
            }
            catch
            {
                // Unreadable folder: its contents are skipped.
            }
        }

        private List<TransferItem> CollectDownload(List<FileEntry> entries, string localDir)
        {
            var items = new List<TransferItem>();
            foreach (var e in entries)
            {
                var local = Path.Combine(localDir, PathUtil.SanitizeWindowsFileName(e.Name));
                if (e.IsDirectory) CollectRemoteDir(e.FullPath, local, items);
                else items.Add(new TransferItem { Src = e.FullPath, Dest = local, Size = e.Size });
            }
            return items;
        }

        private void CollectRemoteDir(string remotePath, string localBase, List<TransferItem> items)
        {
            items.Add(new TransferItem { Src = remotePath, Dest = localBase, IsDir = true });
            foreach (var f in _sftp.ListDirectory(remotePath))
            {
                if (f.Name == "." || f.Name == "..") continue;
                var local = Path.Combine(localBase, PathUtil.SanitizeWindowsFileName(f.Name));
                if (f.IsSymbolicLink)
                {
                    // Follow links to files, but not links to folders (they can loop).
                    try
                    {
                        var attrs = _sftp.GetAttributes(f.FullName);
                        if (!attrs.IsDirectory) items.Add(new TransferItem { Src = f.FullName, Dest = local, Size = attrs.Size });
                    }
                    catch { }
                }
                else if (f.IsDirectory) CollectRemoteDir(f.FullName, local, items);
                else items.Add(new TransferItem { Src = f.FullName, Dest = local, Size = f.Length });
            }
        }

        private async Task RunTransferBatchAsync(string title, bool isUpload, Func<List<TransferItem>> collect)
        {
            var tw = new TransferWindow(title, OwnerWindow);
            tw.Show();
            if (_transferLock.CurrentCount == 0) tw.SetQueued();
            await _transferLock.WaitAsync();
            var result = new BatchResult();
            Exception fatal = null;
            bool empty = false;
            try
            {
                if (tw.Token.IsCancellationRequested)
                {
                    result.Cancelled = true;
                }
                else
                {
                    var decisions = new BatchDecisions();
                    var resolver = new TransferResolver(tw, decisions);
                    await Task.Run(() =>
                    {
                        try
                        {
                            var items = collect();
                            if (items.Count == 0) { empty = true; return; }
                            int total = items.Count(x => !x.IsDir);
                            int index = 0;
                            foreach (var item in items)
                            {
                                if (tw.Token.IsCancellationRequested) { result.Cancelled = true; break; }
                                if (item.IsDir)
                                {
                                    string dirName = isUpload ? Path.GetFileName(item.Src) : PathUtil.RemoteFileName(item.Src);
                                    RunWithRetry(dirName, () => CreateDirectory(item.Dest, isUpload), result, resolver, decisions, tw, countDone: false);
                                }
                                else
                                {
                                    index++;
                                    ProcessFile(item, isUpload, result, resolver, decisions, tw, index, total);
                                }
                                if (result.Cancelled || result.Aborted) break;
                            }
                        }
                        catch (Exception ex)
                        {
                            fatal = ex;
                        }
                    });
                }
            }
            finally
            {
                _transferLock.Release();
                tw.Complete();
            }

            if (fatal != null) MessageBox.Show(OwnerWindow, Lang.F("sftp.op_failed", fatal.Message), title, MessageBoxButton.OK, MessageBoxImage.Error);
            if (empty) SetStatus(Lang.Get("sftp.nothing"));
            else if (result.Cancelled) SetStatus(Lang.F("sftp.transfer_cancelled", title, result.Done));
            else SetStatus(Lang.F("sftp.transfer_done", title, result.Done, result.Skipped, result.Failed));
            Refresh(isUpload ? _remote : _local);
        }

        private void ProcessFile(TransferItem item, bool isUpload, BatchResult result, TransferResolver resolver,
            BatchDecisions decisions, TransferWindow tw, int index, int total)
        {
            string name = isUpload ? Path.GetFileName(item.Src) : PathUtil.RemoteFileName(item.Src);
            tw.UpdateFile(name, index, total);
            string dest = item.Dest;
            bool existed = DestExists(dest, isUpload);
            if (existed)
            {
                var folder = isUpload ? PathUtil.RemoteParent(dest) : Path.GetDirectoryName(dest);
                switch (resolver.ResolveConflict(name, folder))
                {
                    case ConflictAction.Cancel: result.Cancelled = true; return;
                    case ConflictAction.Skip: result.Skipped++; return;
                    case ConflictAction.Rename: dest = UniqueDest(dest, isUpload); existed = false; break;
                }
            }
            RunWithRetry(name, () => TransferOne(item.Src, dest, item.Size, isUpload, existed, tw), result, resolver, decisions, tw, countDone: true);
        }

        // Runs an action; on failure asks (or applies the remembered choice) to retry, skip or abort.
        private static void RunWithRetry(string name, Action action, BatchResult result, TransferResolver resolver,
            BatchDecisions decisions, TransferWindow tw, bool countDone)
        {
            for (int attempt = 0; ; attempt++)
            {
                if (tw.Token.IsCancellationRequested) { result.Cancelled = true; return; }
                try
                {
                    action();
                    if (countDone) result.Done++;
                    return;
                }
                catch (Exception ex)
                {
                    if (tw.Token.IsCancellationRequested) { result.Cancelled = true; return; }
                    var choice = decisions.AutoDecideError(attempt) ?? resolver.AskError(name, ex.Message);
                    if (choice == ErrorAction.Retry) continue;
                    result.Failed++;
                    if (choice == ErrorAction.Abort) result.Aborted = true;
                    return;
                }
            }
        }

        private void TransferOne(string src, string dest, long size, bool isUpload, bool existed, TransferWindow tw)
        {
            var start = DateTime.Now;
            var token = tw.Token;
            if (isUpload)
            {
                EnsureRemoteDirectory(PathUtil.RemoteParent(dest));
                try
                {
                    using (var fs = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var cs = new CancellableStream(fs, token))
                        _sftp.UploadFile(cs, dest, true, sent => tw.UpdateFileProgress((long)sent, size, start));
                }
                catch
                {
                    // Remove a partial upload, but never a file that existed before (it was replaced in place).
                    if (!existed) { try { _sftp.DeleteFile(dest); } catch { } }
                    throw;
                }
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                // Download to a temp name first so a failed or cancelled download never destroys an existing file.
                var part = dest + ".kiropart";
                try
                {
                    using (var fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                    using (var cs = new CancellableStream(fs, token))
                        _sftp.DownloadFile(src, cs, recv => tw.UpdateFileProgress((long)recv, size, start));
                    File.Move(part, dest, true);
                }
                catch
                {
                    try { if (File.Exists(part)) File.Delete(part); } catch { }
                    throw;
                }
            }
        }

        private void CreateDirectory(string path, bool remote)
        {
            if (remote)
            {
                EnsureRemoteDirectory(path);
            }
            else
            {
                if (File.Exists(path)) throw new IOException(Lang.F("sftp.exists_as_file", path));
                Directory.CreateDirectory(path);
            }
        }

        private void EnsureRemoteDirectory(string path)
        {
            if (string.IsNullOrEmpty(path) || path == "/" || path == ".") return;
            try
            {
                var attrs = _sftp.GetAttributes(path);
                if (attrs.IsDirectory) return;
                throw new IOException(Lang.F("sftp.exists_as_file", path));
            }
            catch (SftpPathNotFoundException)
            {
                // Create it below.
            }
            EnsureRemoteDirectory(PathUtil.RemoteParent(path));
            _sftp.CreateDirectory(path);
        }

        private bool DestExists(string dest, bool remote)
        {
            if (!remote) return File.Exists(dest) || Directory.Exists(dest);
            try
            {
                _sftp.GetAttributes(dest);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private string UniqueDest(string dest, bool remote)
        {
            string dir = remote ? PathUtil.RemoteParent(dest) : Path.GetDirectoryName(dest);
            string name = remote ? PathUtil.RemoteFileName(dest) : Path.GetFileName(dest);
            var unique = PathUtil.MakeUniqueName(name, n => DestExists(remote ? PathUtil.RemoteJoin(dir, n) : Path.Combine(dir, n), remote));
            if (unique == null) return dest;
            return remote ? PathUtil.RemoteJoin(dir, unique) : Path.Combine(dir, unique);
        }
    }
}
