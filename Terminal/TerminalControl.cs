using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KiroSSH.Models;
using KiroSSH.Services;
using Renci.SshNet;

namespace KiroSSH.Terminal
{
    public class TerminalControl : FrameworkElement
    {
        private const double MinFontSize = 6;
        private const double MaxFontSize = 48;
        private const string WordDelimiters = " \t\"'`()[]{}<>|;,=";

        private readonly TerminalScreen _screen;
        private readonly AnsiParser _parser;
        private readonly StringBuilder _currentCommand = new StringBuilder();
        private readonly object _pendingLock = new object();
        private readonly StringBuilder _pending = new StringBuilder();
        private bool _flushScheduled;

        private ShellStream _stream;
        private SshSession _sshSession;
        private volatile SessionLogger _logger;
        private volatile bool _running;
        private bool _attached;
        private bool _outputStartedRaised;
        private volatile int _generation;

        // Appearance
        private string _fontFamily = "Consolas";
        private double _baseFontSize = 15.0;
        private double _fontSize = 15.0;
        private int _defaultFg = 0xD4D4D4;
        private int _defaultBg = 0x1E1E1E;
        private int _cursorColor = 0xD4D4D4;
        private double _cellW = 9;
        private double _cellH = 18;
        private double _dpi = 1.0;
        private bool _metrics;
        private Typeface _tfNormal, _tfBold, _tfItalic, _tfBoldItalic;
        private readonly Dictionary<int, SolidColorBrush> _brushCache = new Dictionary<int, SolidColorBrush>();

        private int _scrollOffset;

        // Selection, in absolute rows / cell columns (inclusive).
        private int _selAnchorCol, _selAnchorRow, _selEndCol, _selEndRow;
        private bool _selectionActive;
        private bool _mouseSelecting;
        private DispatcherTimer _scrollTimer;
        private int _scrollDirection;

        // Search
        private string _searchTerm;
        private int _matchRow = -1;
        private int _matchCol = -1;
        private int _matchEndCol = -1;

        public event Action Disconnected;
        public event Action<string> CommandSubmitted;
        public event Action ReconnectRequested;
        public event Action OutputStarted;

        public TerminalControl()
        {
            Focusable = true;
            FocusVisualStyle = null;
            _screen = new TerminalScreen(80, 24);
            _parser = new AnsiParser(_screen);
            ApplySettings(AppSettings.Current);
        }

        public int Cols => _screen.Cols;
        public int Rows => _screen.Rows;
        public SessionProfile Profile { get; set; }
        public bool IsAttached => _attached;
        public bool IsDisconnected { get; private set; }
        public double CurrentFontSize => _fontSize;

        // ---------- Appearance ----------

        public void ApplySettings(AppSettings s)
        {
            if (s == null) return;
            _fontFamily = string.IsNullOrWhiteSpace(s.FontFamily) ? "Consolas" : s.FontFamily.Trim();
            _baseFontSize = ClampFont(s.FontSize);
            _fontSize = _baseFontSize;
            int fg = AppSettings.ParseColor(s.ForegroundColor);
            int bg = AppSettings.ParseColor(s.BackgroundColor);
            int cur = AppSettings.ParseColor(s.CursorColor);
            if (fg >= 0) _defaultFg = fg;
            if (bg >= 0) _defaultBg = bg;
            if (cur >= 0) _cursorColor = cur;
            _screen.MaxHistory = s.ScrollbackLines > 0 ? s.ScrollbackLines : 5000;
            BuildTypefaces();
            Relayout();
        }

        private static double ClampFont(double size)
        {
            if (double.IsNaN(size) || size <= 0) return 15;
            return Math.Max(MinFontSize, Math.Min(MaxFontSize, size));
        }

        private void BuildTypefaces()
        {
            // Fallback fonts cover CJK glyphs that the main font may not have.
            var family = new FontFamily(_fontFamily + ", Consolas, Microsoft YaHei UI, SimSun");
            _tfNormal = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            _tfBold = new Typeface(family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            _tfItalic = new Typeface(family, FontStyles.Italic, FontWeights.Normal, FontStretches.Normal);
            _tfBoldItalic = new Typeface(family, FontStyles.Italic, FontWeights.Bold, FontStretches.Normal);
        }

        public void ZoomBy(double delta)
        {
            var size = ClampFont(_fontSize + delta);
            if (Math.Abs(size - _fontSize) < 0.01) return;
            _fontSize = size;
            Relayout();
        }

        public void ResetZoom()
        {
            if (Math.Abs(_fontSize - _baseFontSize) < 0.01) return;
            _fontSize = _baseFontSize;
            Relayout();
        }

        private void Relayout()
        {
            _metrics = false;
            UpdateGrid();
        }

        private void EnsureMetrics()
        {
            if (_metrics) return;
            _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var ft = new FormattedText("M", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _tfNormal, _fontSize, Brushes.White, _dpi);
            _cellW = ft.WidthIncludingTrailingWhitespace;
            _cellH = Math.Ceiling(ft.Height);
            if (_cellW < 1) _cellW = 9;
            if (_cellH < 1) _cellH = 18;
            _metrics = true;
        }

        private void UpdateGrid()
        {
            if (ActualWidth < 20 || ActualHeight < 20) { InvalidateVisual(); return; }
            EnsureMetrics();
            int cols = Math.Max(1, (int)(ActualWidth / _cellW));
            int rows = Math.Max(1, (int)(ActualHeight / _cellH));
            if (cols != _screen.Cols || rows != _screen.Rows)
            {
                _screen.Resize(cols, rows);
                _sshSession?.ResizePty(cols, rows);
            }
            ClampScroll();
            InvalidateVisual();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            UpdateGrid();
        }

        // ---------- Connection ----------

        public void SetSession(SshSession session) { _sshSession = session; }

        public void SetLogger(SessionLogger logger) { _logger = logger; }

        public void Attach(ShellStream stream)
        {
            if (_attached || stream == null || IsDisconnected) return;
            _attached = true;
            _stream = stream;
            _running = true;
            _outputStartedRaised = false;
            int generation = ++_generation;
            var reader = new Thread(() => ReadLoop(stream, generation)) { IsBackground = true, Name = "TerminalReader" };
            reader.Start();
            Focus();
        }

        public void ResetForReconnect()
        {
            _running = false;
            _attached = false;
            IsDisconnected = false;
            _stream = null;
            _currentCommand.Clear();
            _scrollOffset = 0;
            InvalidateVisual();
        }

        public void ForceDisconnect() { HandleDisconnected(); }

        public void MarkDisconnected()
        {
            if (IsDisconnected) return;
            IsDisconnected = true;
            _attached = false;
            _running = false;
            _stream = null;
            WriteNotice(Lang.Get("term.lost"));
        }

        public void WriteNotice(string text)
        {
            _parser.Feed("\r\n\x1b[0m\x1b[33m*** " + text + " ***\x1b[0m\r\n");
            _scrollOffset = 0;
            InvalidateVisual();
        }

        private void ReadLoop(ShellStream stream, int generation)
        {
            var decoder = Encoding.UTF8.GetDecoder();
            var buf = new byte[16384];
            var chars = new char[buf.Length + 4];
            try
            {
                while (_running && generation == _generation)
                {
                    int n = stream.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    int cc = decoder.GetChars(buf, 0, n, chars, 0, false);
                    if (cc <= 0) continue;
                    var text = new string(chars, 0, cc);
                    _logger?.Write(text);
                    EnqueueOutput(text);
                }
            }
            catch
            {
                // Stream closed or connection dropped.
            }
            // A reader from a previous connection must not mark the new one as disconnected.
            if (generation == _generation) HandleDisconnected();
        }

        // Batches output so heavy output (e.g. cat of a big file) does not flood the UI thread.
        private void EnqueueOutput(string text)
        {
            lock (_pendingLock)
            {
                _pending.Append(text);
                if (_flushScheduled) return;
                _flushScheduled = true;
            }
            Dispatcher.BeginInvoke((Action)FlushOutput, DispatcherPriority.Normal);
        }

        private void FlushOutput()
        {
            string text;
            lock (_pendingLock)
            {
                text = _pending.ToString();
                _pending.Clear();
                _flushScheduled = false;
            }
            if (text.Length == 0) return;
            int before = _screen.History.Count;
            _parser.Feed(text);
            int added = _screen.History.Count - before;
            // Keep the user's place when they have scrolled up to read history.
            if (_scrollOffset > 0 && added > 0) _scrollOffset += added;
            ClampScroll();
            if (!_outputStartedRaised)
            {
                _outputStartedRaised = true;
                OutputStarted?.Invoke();
            }
            InvalidateVisual();
        }

        private void HandleDisconnected()
        {
            if (IsDisconnected) return;
            IsDisconnected = true;
            _attached = false;
            _running = false;
            _stream = null;
            Dispatcher.BeginInvoke((Action)(() =>
            {
                WriteNotice(Lang.Get("term.lost"));
                Disconnected?.Invoke();
            }));
        }

        public void Send(string s)
        {
            var stream = _stream;
            if (stream == null || IsDisconnected || string.IsNullOrEmpty(s)) return;
            try
            {
                var b = Encoding.UTF8.GetBytes(s);
                stream.Write(b, 0, b.Length);
                stream.Flush();
            }
            catch
            {
                HandleDisconnected();
            }
        }

        public void SendBytes(byte[] b)
        {
            var stream = _stream;
            if (stream == null || IsDisconnected) return;
            try
            {
                stream.Write(b, 0, b.Length);
                stream.Flush();
            }
            catch
            {
                HandleDisconnected();
            }
        }

        public void Close()
        {
            _running = false;
            var stream = _stream;
            try { stream?.Close(); } catch { }
        }

        public void ClearScrollback()
        {
            _screen.ClearHistory();
            _scrollOffset = 0;
            ClearSelection();
            ClearSearch();
            InvalidateVisual();
        }

        // ---------- Prompt parsing (used to open SFTP at the shell's folder) ----------

        public string TryGetWorkingDirectoryFromPrompt(string homeDirectory)
        {
            int total = _screen.TotalRows;
            int start = Math.Max(0, total - 40);
            for (int row = total - 1; row >= start; row--)
            {
                var line = GetRowText(row, out _).TrimEnd();
                if (line.Length == 0) continue;
                var path = ParsePromptPath(line);
                if (path == null) continue;
                return ExpandRemotePath(path, homeDirectory);
            }
            return null;
        }

        private static string ParsePromptPath(string line)
        {
            if (line.Length == 0) return null;
            char last = line[line.Length - 1];
            if (last != '$' && last != '#') return null;

            if (line.StartsWith("[", StringComparison.Ordinal))
            {
                // [user@host dir]$
                int close = line.LastIndexOf(']');
                if (close <= 1) return null;
                var inner = line.Substring(1, close - 1).Trim();
                int at = inner.LastIndexOf('@');
                if (at < 0) return null;
                var tail = inner.Substring(at + 1).Trim();
                int space = tail.IndexOf(' ');
                if (space <= 0) return null;
                return tail.Substring(space + 1).Trim();
            }

            // user@host:dir$
            int colon = line.LastIndexOf(':');
            if (colon < 0 || colon >= line.Length - 1) return null;
            var path = line.Substring(colon + 1, line.Length - colon - 2).Trim();
            return path.Length > 0 ? path : null;
        }

        private static string ExpandRemotePath(string path, string homeDirectory)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            if (path == "~") return homeDirectory;
            if (path.StartsWith("~/", StringComparison.Ordinal))
                return string.IsNullOrEmpty(homeDirectory) ? path : homeDirectory + path.Substring(1);
            return path.StartsWith("/", StringComparison.Ordinal) ? path : null;
        }

        // Row text without the filler cells of wide characters; map[i] = cell column of char i.
        private string GetRowText(int absRow, out List<int> map)
        {
            map = new List<int>();
            var row = _screen.GetAbsoluteRow(absRow);
            if (row == null) return "";
            var sb = new StringBuilder(row.Length);
            for (int x = 0; x < row.Length; x++)
            {
                char ch = row[x].Ch;
                if (ch == '\0') continue;
                sb.Append(ch);
                map.Add(x);
            }
            return sb.ToString();
        }

        // ---------- Mouse ----------

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();

            if (e.ChangedButton == MouseButton.Right)
            {
                ShowContextMenu();
                e.Handled = true;
                return;
            }
            if (e.ChangedButton != MouseButton.Left) return;

            var (col, row) = PointToCell(e.GetPosition(this));
            if (e.ClickCount == 2) { SelectWordAt(col, row); e.Handled = true; return; }
            if (e.ClickCount >= 3) { SelectLineAt(row); e.Handled = true; return; }

            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && _selectionActive)
            {
                _selEndCol = col;
                _selEndRow = row;
            }
            else
            {
                _selAnchorCol = _selEndCol = col;
                _selAnchorRow = _selEndRow = row;
                _selectionActive = false;
            }
            _mouseSelecting = true;
            CaptureMouse();
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_mouseSelecting || e.LeftButton != MouseButtonState.Pressed) return;
            var pos = e.GetPosition(this);
            var (col, row) = PointToCell(pos);
            if (col != _selEndCol || row != _selEndRow)
            {
                _selEndCol = col;
                _selEndRow = row;
                if (col != _selAnchorCol || row != _selAnchorRow) _selectionActive = true;
                InvalidateVisual();
            }
            // Dragging above or below the terminal scrolls through history.
            if (pos.Y < 0) { _scrollDirection = 1; EnsureScrollTimer(); }
            else if (pos.Y > ActualHeight) { _scrollDirection = -1; EnsureScrollTimer(); }
            else StopScrollTimer();
            e.Handled = true;
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.ChangedButton != MouseButton.Left || !_mouseSelecting) return;
            _mouseSelecting = false;
            StopScrollTimer();
            ReleaseMouseCapture();
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                ZoomBy(e.Delta > 0 ? 1 : -1);
            }
            else if (_screen.IsAltScreen && _attached)
            {
                // Full-screen programs (less, man, vim) have no scrollback; send arrow keys instead.
                Send(e.Delta > 0 ? "\x1b[A\x1b[A\x1b[A" : "\x1b[B\x1b[B\x1b[B");
            }
            else
            {
                _scrollOffset += e.Delta > 0 ? 3 : -3;
                ClampScroll();
                InvalidateVisual();
            }
            e.Handled = true;
        }

        private void EnsureScrollTimer()
        {
            if (_scrollTimer != null) return;
            _scrollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _scrollTimer.Tick += OnScrollTimerTick;
            _scrollTimer.Start();
        }

        private void StopScrollTimer()
        {
            if (_scrollTimer == null) return;
            _scrollTimer.Stop();
            _scrollTimer.Tick -= OnScrollTimerTick;
            _scrollTimer = null;
        }

        private void OnScrollTimerTick(object sender, EventArgs e)
        {
            if (!_mouseSelecting) { StopScrollTimer(); return; }
            _scrollOffset += _scrollDirection > 0 ? 2 : -2;
            ClampScroll();
            var (col, row) = PointToCell(Mouse.GetPosition(this));
            _selEndCol = col;
            _selEndRow = row;
            _selectionActive = true;
            InvalidateVisual();
        }

        private void ClampScroll()
        {
            int max = _screen.History.Count;
            if (_scrollOffset > max) _scrollOffset = max;
            if (_scrollOffset < 0) _scrollOffset = 0;
        }

        private int VisibleStartRow()
        {
            int start = _screen.TotalRows - _screen.Rows - _scrollOffset;
            return start < 0 ? 0 : start;
        }

        private (int col, int absRow) PointToCell(Point point)
        {
            EnsureMetrics();
            int col = (int)(point.X / _cellW);
            int row = (int)(point.Y / _cellH);
            col = Math.Max(0, Math.Min(_screen.Cols - 1, col));
            row = Math.Max(0, Math.Min(_screen.Rows - 1, row));
            return (col, VisibleStartRow() + row);
        }

        // ---------- Keyboard ----------

        protected override void OnTextInput(TextCompositionEventArgs e)
        {
            if (_stream == null || IsDisconnected) { e.Handled = true; return; }
            string t = e.Text;
            if (string.IsNullOrEmpty(t)) return;
            if (t.Length == 1 && t[0] < 32) { e.Handled = true; return; }
            if (_selectionActive) ClearSelection();
            _currentCommand.Append(t);
            Send(t);
            _scrollOffset = 0;
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            bool ctrl = (mods & ModifierKeys.Control) != 0;
            bool shift = (mods & ModifierKeys.Shift) != 0;
            bool alt = (mods & ModifierKeys.Alt) != 0;

            // Font size
            if (ctrl && !alt && (key == Key.OemPlus || key == Key.Add)) { ZoomBy(1); e.Handled = true; return; }
            if (ctrl && !alt && (key == Key.OemMinus || key == Key.Subtract)) { ZoomBy(-1); e.Handled = true; return; }
            if (ctrl && !alt && (key == Key.D0 || key == Key.NumPad0)) { ResetZoom(); e.Handled = true; return; }

            // Scrollback navigation
            if (shift && !ctrl && key == Key.PageUp) { _scrollOffset += Math.Max(1, _screen.Rows - 1); ClampScroll(); InvalidateVisual(); e.Handled = true; return; }
            if (shift && !ctrl && key == Key.PageDown) { _scrollOffset -= Math.Max(1, _screen.Rows - 1); ClampScroll(); InvalidateVisual(); e.Handled = true; return; }

            // Clipboard
            if (ctrl && shift && key == Key.C) { CopySelection(); e.Handled = true; return; }
            if (ctrl && key == Key.Insert) { CopySelection(); e.Handled = true; return; }
            if ((ctrl && shift && key == Key.V) || (shift && key == Key.Insert) || (ctrl && !shift && key == Key.V))
            {
                PasteFromClipboard();
                e.Handled = true;
                return;
            }

            if (IsDisconnected)
            {
                if (key == Key.Enter) { ReconnectRequested?.Invoke(); e.Handled = true; return; }
                base.OnKeyDown(e);
                return;
            }
            if (_stream == null) { base.OnKeyDown(e); return; }

            if (ctrl && !shift && key == Key.C)
            {
                if (_selectionActive)
                {
                    // Copy, then clear the selection so the next Ctrl+C interrupts again.
                    CopySelection();
                    ClearSelection();
                }
                else
                {
                    _currentCommand.Clear();
                    SendBytes(new byte[] { 3 });
                    _scrollOffset = 0;
                }
                e.Handled = true;
                return;
            }

            // Alt+letter / Alt+digit = Meta prefix (used by bash word movement, etc.)
            if (alt && !ctrl && ((key >= Key.A && key <= Key.Z) || (key >= Key.D0 && key <= Key.D9)))
            {
                char c = key >= Key.A && key <= Key.Z
                    ? (char)((shift ? 'A' : 'a') + (key - Key.A))
                    : (char)('0' + (key - Key.D0));
                Send("\x1b" + c);
                _scrollOffset = 0;
                e.Handled = true;
                return;
            }

            if (ctrl && !alt && key >= Key.A && key <= Key.Z)
            {
                SendBytes(new byte[] { (byte)((key - Key.A) + 1) });
                _scrollOffset = 0;
                e.Handled = true;
                return;
            }
            if (ctrl && key == Key.OemOpenBrackets) { Send("\x1b"); e.Handled = true; return; }
            if (ctrl && key == Key.Space) { SendBytes(new byte[] { 0 }); e.Handled = true; return; }

            // xterm modifier parameter: 1 + shift(1) + alt(2) + ctrl(4)
            int modParam = 1 + (shift ? 1 : 0) + (alt ? 2 : 0) + (ctrl ? 4 : 0);
            string seq = null;
            switch (key)
            {
                case Key.Enter:
                    var command = _currentCommand.ToString();
                    _currentCommand.Clear();
                    CommandSubmitted?.Invoke(command);
                    seq = "\r";
                    break;
                case Key.Back:
                    if (_currentCommand.Length > 0) _currentCommand.Length--;
                    SendBytes(new byte[] { 127 });
                    _scrollOffset = 0;
                    e.Handled = true;
                    return;
                case Key.Tab:
                    _currentCommand.Clear();
                    seq = shift ? "\x1b[Z" : "\t";
                    break;
                case Key.Escape: seq = "\x1b"; break;
                case Key.Up: seq = CursorKey('A', modParam); break;
                case Key.Down: seq = CursorKey('B', modParam); break;
                case Key.Right: seq = CursorKey('C', modParam); break;
                case Key.Left: seq = CursorKey('D', modParam); break;
                case Key.Home: seq = CursorKey('H', modParam); break;
                case Key.End: seq = CursorKey('F', modParam); break;
                case Key.PageUp: seq = "\x1b[5~"; break;
                case Key.PageDown: seq = "\x1b[6~"; break;
                case Key.Insert: seq = "\x1b[2~"; break;
                case Key.Delete: seq = modParam > 1 ? "\x1b[3;" + modParam + "~" : "\x1b[3~"; break;
                case Key.F1: seq = "\x1bOP"; break;
                case Key.F2: seq = "\x1bOQ"; break;
                case Key.F3: seq = "\x1bOR"; break;
                case Key.F4: seq = "\x1bOS"; break;
                case Key.F5: seq = "\x1b[15~"; break;
                case Key.F6: seq = "\x1b[17~"; break;
                case Key.F7: seq = "\x1b[18~"; break;
                case Key.F8: seq = "\x1b[19~"; break;
                case Key.F9: seq = "\x1b[20~"; break;
                case Key.F10: seq = "\x1b[21~"; break;
                case Key.F11: seq = "\x1b[23~"; break;
                case Key.F12: seq = "\x1b[24~"; break;
            }
            if (key == Key.Up || key == Key.Down || key == Key.Left || key == Key.Right || key == Key.Home || key == Key.End)
                _currentCommand.Clear();

            if (seq != null)
            {
                Send(seq);
                _scrollOffset = 0;
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        private static string CursorKey(char final, int modParam)
        {
            return modParam > 1 ? "\x1b[1;" + modParam + final : "\x1b[" + final;
        }

        // ---------- Context menu ----------

        private void ShowContextMenu()
        {
            var menu = new ContextMenu { PlacementTarget = this };
            AddItem(menu, Lang.Get("term.copy"), _selectionActive, () => CopySelection());
            AddItem(menu, Lang.Get("term.paste"), _attached && SafeClipboardHasText(), PasteFromClipboard);
            menu.Items.Add(new Separator());
            AddItem(menu, Lang.Get("term.select_all"), true, SelectAll);
            AddItem(menu, Lang.Get("term.clear_sel"), _selectionActive, ClearSelection);
            menu.Items.Add(new Separator());
            AddItem(menu, Lang.Get("term.clear_scrollback"), _screen.History.Count > 0, ClearScrollback);
            menu.Items.Add(new Separator());
            AddItem(menu, Lang.Get("term.zoom_in"), true, () => ZoomBy(1));
            AddItem(menu, Lang.Get("term.zoom_out"), true, () => ZoomBy(-1));
            AddItem(menu, Lang.Get("term.zoom_reset"), Math.Abs(_fontSize - _baseFontSize) > 0.01, ResetZoom);
            menu.IsOpen = true;
        }

        private static void AddItem(ContextMenu menu, string header, bool enabled, Action action)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (s, e) => action();
            menu.Items.Add(item);
        }

        private static bool SafeClipboardHasText()
        {
            try { return Clipboard.ContainsText(); } catch { return false; }
        }

        // ---------- Selection ----------

        private void SelectAll()
        {
            _selAnchorCol = 0;
            _selAnchorRow = 0;
            _selEndCol = _screen.Cols - 1;
            _selEndRow = _screen.TotalRows - 1;
            _selectionActive = true;
            InvalidateVisual();
        }

        private void ClearSelection()
        {
            _selectionActive = false;
            InvalidateVisual();
        }

        private bool IsWordChar(char c) => c != '\0' && WordDelimiters.IndexOf(c) < 0;

        private void SelectWordAt(int col, int absRow)
        {
            var row = _screen.GetAbsoluteRow(absRow);
            if (row == null || row.Length == 0) return;
            if (col >= row.Length) col = row.Length - 1;
            // A filler cell belongs to the wide character on its left.
            if (row[col].Ch == '\0' && col > 0) col--;
            if (!IsWordChar(row[col].Ch)) return;
            int start = col, end = col;
            while (start > 0 && (IsWordChar(row[start - 1].Ch) || row[start - 1].Ch == '\0')) start--;
            while (end < row.Length - 1 && (IsWordChar(row[end + 1].Ch) || row[end + 1].Ch == '\0')) end++;
            _selAnchorRow = _selEndRow = absRow;
            _selAnchorCol = start;
            _selEndCol = end;
            _selectionActive = true;
            InvalidateVisual();
        }

        private void SelectLineAt(int absRow)
        {
            _selAnchorRow = _selEndRow = absRow;
            _selAnchorCol = 0;
            _selEndCol = _screen.Cols - 1;
            _selectionActive = true;
            InvalidateVisual();
        }

        private void NormalizeSelection(out int r1, out int c1, out int r2, out int c2)
        {
            r1 = _selAnchorRow; c1 = _selAnchorCol; r2 = _selEndRow; c2 = _selEndCol;
            if (r1 > r2 || (r1 == r2 && c1 > c2))
            {
                (r1, r2) = (r2, r1);
                (c1, c2) = (c2, c1);
            }
        }

        private bool CopySelection()
        {
            var text = GetSelectedText();
            if (string.IsNullOrEmpty(text)) return false;
            try { Clipboard.SetText(text); return true; } catch { return false; }
        }

        private string GetSelectedText()
        {
            if (!_selectionActive) return null;
            NormalizeSelection(out int r1, out int c1, out int r2, out int c2);
            var sb = new StringBuilder();
            for (int r = r1; r <= r2; r++)
            {
                var row = _screen.GetAbsoluteRow(r);
                var line = new StringBuilder();
                if (row != null)
                {
                    int start = r == r1 ? c1 : 0;
                    int end = r == r2 ? c2 : row.Length - 1;
                    for (int x = Math.Max(0, start); x <= end && x < row.Length; x++)
                    {
                        char ch = row[x].Ch;
                        if (ch == '\0') continue; // second half of a wide character
                        line.Append(ch);
                    }
                }
                // Terminal lines are padded with spaces; drop them when copying.
                sb.Append(line.ToString().TrimEnd());
                if (r < r2) sb.Append(Environment.NewLine);
            }
            return sb.ToString();
        }

        private void PasteFromClipboard()
        {
            if (_stream == null || IsDisconnected) return;
            string text;
            try
            {
                if (!Clipboard.ContainsText()) return;
                text = Clipboard.GetText();
            }
            catch
            {
                return;
            }
            if (string.IsNullOrEmpty(text)) return;
            _currentCommand.Clear();
            var sb = new StringBuilder(text.Length);
            text = text.Replace("\r\n", "\r").Replace('\n', '\r');
            foreach (var ch in text)
            {
                if (ch == '\r' || ch == '\t' || !char.IsControl(ch)) sb.Append(ch);
            }
            Send(sb.ToString());
            _scrollOffset = 0;
            InvalidateVisual();
        }

        // ---------- Search ----------

        // Next = towards newer output (down), previous = towards older output (up).
        // A new search term starts from the most recent match.
        public bool Search(string term, bool forward)
        {
            if (string.IsNullOrEmpty(term)) { ClearSearch(); return false; }
            int total = _screen.TotalRows;
            bool fresh = !string.Equals(term, _searchTerm, StringComparison.OrdinalIgnoreCase) || _matchRow < 0 || _matchRow >= total;
            _searchTerm = term;
            int row, col;
            bool found;
            if (fresh) found = FindMatch(term, total - 1, int.MaxValue, false, out row, out col);
            else if (forward) found = FindMatch(term, _matchRow, _matchCol + 1, true, out row, out col);
            else found = FindMatch(term, _matchRow, _matchCol - 1, false, out row, out col);

            if (!found)
            {
                _matchRow = -1;
                InvalidateVisual();
                return false;
            }
            _matchRow = row;
            _matchCol = col;
            ScrollToRow(row);
            InvalidateVisual();
            return true;
        }

        public void ClearSearch()
        {
            _searchTerm = null;
            _matchRow = -1;
            InvalidateVisual();
        }

        private bool FindMatch(string term, int fromRow, int fromCol, bool forward, out int row, out int col)
        {
            row = -1;
            col = -1;
            int total = _screen.TotalRows;
            if (total == 0) return false;
            for (int i = 0; i <= total; i++)
            {
                int r = forward ? (fromRow + i) % total : ((fromRow - i) % total + total) % total;
                var text = GetRowText(r, out var map);
                if (text.Length < term.Length) continue;
                int found = -1;
                if (forward)
                {
                    int startChar = i == 0 ? FirstCharAtOrAfter(map, fromCol) : 0;
                    if (startChar <= text.Length - term.Length)
                        found = text.IndexOf(term, startChar, StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    int maxStart = text.Length - term.Length;
                    if (i == 0) maxStart = Math.Min(maxStart, LastCharAtOrBefore(map, fromCol));
                    if (maxStart >= 0)
                        found = text.LastIndexOf(term, maxStart + term.Length - 1, StringComparison.OrdinalIgnoreCase);
                }
                if (found >= 0)
                {
                    row = r;
                    col = map[found];
                    int lastChar = found + term.Length - 1;
                    var cells = _screen.GetAbsoluteRow(r);
                    int lastCell = map[lastChar];
                    bool wide = cells != null && lastCell + 1 < cells.Length && cells[lastCell + 1].Ch == '\0';
                    _matchEndCol = lastCell + (wide ? 2 : 1);
                    return true;
                }
            }
            return false;
        }

        private static int FirstCharAtOrAfter(List<int> map, int cell)
        {
            for (int i = 0; i < map.Count; i++) if (map[i] >= cell) return i;
            return map.Count;
        }

        private static int LastCharAtOrBefore(List<int> map, int cell)
        {
            for (int i = map.Count - 1; i >= 0; i--) if (map[i] <= cell) return i;
            return -1;
        }

        private void ScrollToRow(int absRow)
        {
            int start = VisibleStartRow();
            if (absRow >= start && absRow < start + _screen.Rows) return;
            _scrollOffset = _screen.TotalRows - _screen.Rows - (absRow - _screen.Rows / 2);
            ClampScroll();
        }

        // ---------- Rendering ----------

        private SolidColorBrush BrushFor(int rgb)
        {
            if (_brushCache.TryGetValue(rgb, out var b)) return b;
            var nb = new SolidColorBrush(Color.FromRgb((byte)((rgb >> 16) & 255), (byte)((rgb >> 8) & 255), (byte)(rgb & 255)));
            nb.Freeze();
            _brushCache[rgb] = nb;
            return nb;
        }

        private static int Blend(int a, int b, double t)
        {
            int r = (int)(((a >> 16) & 255) * (1 - t) + ((b >> 16) & 255) * t);
            int g = (int)(((a >> 8) & 255) * (1 - t) + ((b >> 8) & 255) * t);
            int bl = (int)((a & 255) * (1 - t) + (b & 255) * t);
            return (r << 16) | (g << 8) | bl;
        }

        private Typeface TypefaceFor(byte flags)
        {
            bool bold = (flags & CellFlags.Bold) != 0;
            bool italic = (flags & CellFlags.Italic) != 0;
            if (bold && italic) return _tfBoldItalic;
            if (bold) return _tfBold;
            if (italic) return _tfItalic;
            return _tfNormal;
        }

        private static bool SameAttr(TerminalCell a, TerminalCell b) => a.Fg == b.Fg && a.Bg == b.Bg && a.Flags == b.Flags;

        private static bool IsWideAt(TerminalCell[] row, int x) => x + 1 < row.Length && row[x + 1].Ch == '\0' && row[x].Ch != '\0';

        protected override void OnRender(DrawingContext dc)
        {
            EnsureMetrics();
            dc.DrawRectangle(BrushFor(_defaultBg), null, new Rect(0, 0, ActualWidth, ActualHeight));
            int rows = _screen.Rows;
            int cols = _screen.Cols;
            int startAbs = VisibleStartRow();

            for (int y = 0; y < rows; y++)
            {
                var row = _screen.GetAbsoluteRow(startAbs + y);
                if (row == null) continue;
                double py = y * _cellH;
                int x = 0;
                int limit = Math.Min(cols, row.Length);
                while (x < limit)
                {
                    var cell = row[x];
                    if (cell.Ch == '\0') { x++; continue; }
                    if (IsWideAt(row, x))
                    {
                        // Wide (CJK) characters are drawn alone so they stay aligned to the grid.
                        DrawCells(dc, cell.Ch.ToString(), x, 2, py, cell);
                        x += 2;
                        continue;
                    }
                    int start = x;
                    var sb = new StringBuilder();
                    while (x < limit && row[x].Ch != '\0' && !IsWideAt(row, x) && SameAttr(row[x], cell))
                    {
                        sb.Append(row[x].Ch);
                        x++;
                    }
                    DrawCells(dc, sb.ToString(), start, x - start, py, cell);
                }
                DrawSelectionRow(dc, startAbs + y, py);
                DrawSearchMatch(dc, startAbs + y, py);
            }

            if (_scrollOffset == 0 && _screen.CursorVisible && !IsDisconnected)
            {
                var rect = new Rect(_screen.CursorX * _cellW, _screen.CursorY * _cellH, _cellW, _cellH);
                var c = BrushFor(_cursorColor).Color;
                if (IsKeyboardFocused)
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(150, c.R, c.G, c.B)), null, rect);
                else
                    dc.DrawRectangle(null, new Pen(BrushFor(_cursorColor), 1), rect);
            }
        }

        private void DrawCells(DrawingContext dc, string text, int startCol, int cellCount, double py, TerminalCell attr)
        {
            int fg = attr.Fg < 0 ? _defaultFg : attr.Fg;
            int bg = attr.Bg;
            if ((attr.Flags & CellFlags.Reverse) != 0)
            {
                int newFg = bg < 0 ? _defaultBg : bg;
                bg = fg;
                fg = newFg;
            }
            double x = startCol * _cellW;
            if (bg >= 0) dc.DrawRectangle(BrushFor(bg), null, new Rect(x, py, cellCount * _cellW, _cellH));
            bool underline = (attr.Flags & CellFlags.Underline) != 0;
            if (!underline && string.IsNullOrWhiteSpace(text)) return;
            if ((attr.Flags & CellFlags.Dim) != 0) fg = Blend(fg, _defaultBg, 0.45);
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, TypefaceFor(attr.Flags), _fontSize, BrushFor(fg), _dpi);
            if (underline) ft.SetTextDecorations(TextDecorations.Underline);
            dc.DrawText(ft, new Point(x, py));
        }

        private void DrawSelectionRow(DrawingContext dc, int absRow, double py)
        {
            if (!_selectionActive) return;
            NormalizeSelection(out int r1, out int c1, out int r2, out int c2);
            if (absRow < r1 || absRow > r2) return;
            int startCol = absRow == r1 ? c1 : 0;
            int endCol = absRow == r2 ? c2 : _screen.Cols - 1;
            if (startCol > endCol) return;
            var brush = new SolidColorBrush(Color.FromArgb(110, 38, 120, 215));
            dc.DrawRectangle(brush, null, new Rect(startCol * _cellW, py, (endCol - startCol + 1) * _cellW, _cellH));
        }

        private void DrawSearchMatch(DrawingContext dc, int absRow, double py)
        {
            if (_searchTerm == null || _matchRow != absRow || _matchCol < 0) return;
            var brush = new SolidColorBrush(Color.FromArgb(140, 255, 200, 0));
            dc.DrawRectangle(brush, new Pen(Brushes.Orange, 1), new Rect(_matchCol * _cellW, py, Math.Max(1, _matchEndCol - _matchCol) * _cellW, _cellH));
        }
    }
}
