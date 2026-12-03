using System;
using System.Collections.Generic;

namespace KiroSSH.Terminal
{
    public class TerminalScreen
    {
        public int Cols { get; private set; }
        public int Rows { get; private set; }
        public int CursorX;
        public int CursorY;
        public int CurFg = -1;
        public int CurBg = -1;
        public byte CurFlags = 0;
        public bool CursorVisible = true;
        public int ScrollTop;
        public int ScrollBottom;

        private TerminalCell[] _cells;
        private int _savedX, _savedY, _savedFg = -1, _savedBg = -1;
        private byte _savedFlags;
        private readonly List<TerminalCell[]> _history = new List<TerminalCell[]>();
        private int _maxHistory = 5000;

        // Number of scrolled-off lines to keep.
        public int MaxHistory
        {
            get { return _maxHistory; }
            set
            {
                _maxHistory = Math.Max(0, value);
                if (_history.Count > _maxHistory) _history.RemoveRange(0, _history.Count - _maxHistory);
            }
        }

        public void ClearHistory() { _history.Clear(); }

        private TerminalCell[] _altCells;
        private int _altCursorX, _altCursorY;
        private bool _isAltScreen;

        public bool IsAltScreen => _isAltScreen;

        public TerminalScreen(int cols, int rows)
        {
            Resize(cols, rows);
        }

        public IReadOnlyList<TerminalCell[]> History => _history;
        public int TotalRows => _history.Count + Rows;

        public TerminalCell BlankCell()
        {
            var c = new TerminalCell();
            c.Ch = (char)32;
            c.Fg = -1;
            c.Bg = CurBg;
            c.Flags = 0;
            return c;
        }

        public void Resize(int cols, int rows)
        {
            if (cols < 1) cols = 1;
            if (rows < 1) rows = 1;
            var newCells = new TerminalCell[cols * rows];
            for (int i = 0; i < newCells.Length; i++) { newCells[i].Ch = (char)32; newCells[i].Fg = -1; newCells[i].Bg = -1; }
            if (_cells != null)
            {
                int copyRows = Math.Min(rows, Rows);
                int copyCols = Math.Min(cols, Cols);
                for (int y = 0; y < copyRows; y++)
                    for (int x = 0; x < copyCols; x++)
                        newCells[y * cols + x] = _cells[y * Cols + x];
            }
            _cells = newCells;
            Cols = cols;
            Rows = rows;
            ScrollTop = 0;
            ScrollBottom = rows - 1;
            if (CursorX >= cols) CursorX = cols - 1;
            if (CursorY >= rows) CursorY = rows - 1;
        }

        private int Idx(int x, int y) => y * Cols + x;

        public TerminalCell GetCell(int x, int y) => _cells[Idx(x, y)];

        public TerminalCell[] GetScreenRow(int y)
        {
            var row = new TerminalCell[Cols];
            Array.Copy(_cells, y * Cols, row, 0, Cols);
            return row;
        }

        public TerminalCell[] GetAbsoluteRow(int abs)
        {
            if (abs < _history.Count) return _history[abs];
            int sy = abs - _history.Count;
            if (sy < 0 || sy >= Rows) return new TerminalCell[Cols];
            return GetScreenRow(sy);
        }

        private void AddHistory(TerminalCell[] line)
        {
            if (_maxHistory <= 0) return;
            _history.Add(line);
            // Trim in batches; removing from the front of a List one line at a time is slow.
            if (_history.Count > _maxHistory + 256) _history.RemoveRange(0, _history.Count - _maxHistory);
        }

        public void PutChar(char ch)
        {
            int width = CharWidth.Get(ch);
            if (CursorX + width > Cols)
            {
                CursorX = 0;
                LineFeed();
            }
            var c = new TerminalCell();
            c.Ch = ch;
            c.Fg = CurFg;
            c.Bg = CurBg;
            c.Flags = CurFlags;
            _cells[Idx(CursorX, CursorY)] = c;
            CursorX++;
            if (width == 2 && CursorX < Cols)
            {
                var filler = new TerminalCell();
                filler.Ch = (char)0;
                filler.Fg = CurFg;
                filler.Bg = CurBg;
                filler.Flags = CurFlags;
                _cells[Idx(CursorX, CursorY)] = filler;
                CursorX++;
            }
        }
        public void LineFeed()
        {
            if (CursorY == ScrollBottom) ScrollUp(1);
            else if (CursorY < Rows - 1) CursorY++;
        }

        public void ReverseIndex()
        {
            if (CursorY == ScrollTop) ScrollDown(1);
            else if (CursorY > 0) CursorY--;
        }

        public void CarriageReturn() { CursorX = 0; }

        public void Backspace() { if (CursorX > 0) CursorX--; }

        public void Tab()
        {
            int next = ((CursorX / 8) + 1) * 8;
            if (next >= Cols) next = Cols - 1;
            CursorX = next;
        }

        public void ScrollUp(int n)
        {
            for (int k = 0; k < n; k++)
            {
                // Full-screen programs (alternate screen) must not fill the scrollback.
                if (!_isAltScreen && ScrollTop == 0 && ScrollBottom == Rows - 1)
                {
                    var line = new TerminalCell[Cols];
                    Array.Copy(_cells, 0, line, 0, Cols);
                    AddHistory(line);
                }
                for (int y = ScrollTop; y < ScrollBottom; y++)
                    Array.Copy(_cells, (y + 1) * Cols, _cells, y * Cols, Cols);
                ClearRow(ScrollBottom);
            }
        }

        public void ScrollDown(int n)
        {
            for (int k = 0; k < n; k++)
            {
                for (int y = ScrollBottom; y > ScrollTop; y--)
                    Array.Copy(_cells, (y - 1) * Cols, _cells, y * Cols, Cols);
                ClearRow(ScrollTop);
            }
        }

        public void ClearRow(int y)
        {
            var blank = BlankCell();
            for (int x = 0; x < Cols; x++) _cells[Idx(x, y)] = blank;
        }

        public void SetCursor(int x, int y)
        {
            CursorX = Math.Max(0, Math.Min(Cols - 1, x));
            CursorY = Math.Max(0, Math.Min(Rows - 1, y));
        }

        public void SaveCursor() { _savedX = CursorX; _savedY = CursorY; _savedFg = CurFg; _savedBg = CurBg; _savedFlags = CurFlags; }
        public void RestoreCursor() { CursorX = _savedX; CursorY = _savedY; CurFg = _savedFg; CurBg = _savedBg; CurFlags = _savedFlags; }

        public void EraseInLine(int mode)
        {
            var blank = BlankCell();
            if (mode == 0) { for (int x = CursorX; x < Cols; x++) _cells[Idx(x, CursorY)] = blank; }
            else if (mode == 1) { for (int x = 0; x <= CursorX && x < Cols; x++) _cells[Idx(x, CursorY)] = blank; }
            else { for (int x = 0; x < Cols; x++) _cells[Idx(x, CursorY)] = blank; }
        }

        public void EraseInDisplay(int mode)
        {
            var blank = BlankCell();
            if (mode == 0)
            {
                EraseInLine(0);
                for (int y = CursorY + 1; y < Rows; y++) ClearRow(y);
            }
            else if (mode == 1)
            {
                for (int y = 0; y < CursorY; y++) ClearRow(y);
                EraseInLine(1);
            }
            else
            {
                for (int y = 0; y < Rows; y++) ClearRow(y);
                if (mode == 3) _history.Clear();
            }
        }

        public void InsertLines(int n)
        {
            if (CursorY < ScrollTop || CursorY > ScrollBottom) return;
            for (int k = 0; k < n; k++)
            {
                for (int y = ScrollBottom; y > CursorY; y--)
                    Array.Copy(_cells, (y - 1) * Cols, _cells, y * Cols, Cols);
                ClearRow(CursorY);
            }
        }

        public void DeleteLines(int n)
        {
            if (CursorY < ScrollTop || CursorY > ScrollBottom) return;
            for (int k = 0; k < n; k++)
            {
                for (int y = CursorY; y < ScrollBottom; y++)
                    Array.Copy(_cells, (y + 1) * Cols, _cells, y * Cols, Cols);
                ClearRow(ScrollBottom);
            }
        }

        public void InsertChars(int n)
        {
            var blank = BlankCell();
            for (int x = Cols - 1; x >= CursorX + n; x--) _cells[Idx(x, CursorY)] = _cells[Idx(x - n, CursorY)];
            for (int x = CursorX; x < CursorX + n && x < Cols; x++) _cells[Idx(x, CursorY)] = blank;
        }

        public void DeleteChars(int n)
        {
            var blank = BlankCell();
            for (int x = CursorX; x < Cols; x++)
            {
                int src = x + n;
                _cells[Idx(x, CursorY)] = (src < Cols) ? _cells[Idx(src, CursorY)] : blank;
            }
        }

        public void EraseChars(int n)
        {
            var blank = BlankCell();
            for (int x = CursorX; x < CursorX + n && x < Cols; x++) _cells[Idx(x, CursorY)] = blank;
        }

        public void SetScrollRegion(int top, int bottom)
        {
            if (top < 0) top = 0;
            if (bottom > Rows - 1) bottom = Rows - 1;
            if (top >= bottom) { top = 0; bottom = Rows - 1; }
            ScrollTop = top;
            ScrollBottom = bottom;
            CursorX = 0;
            CursorY = top;
        }

        public void ResetAttributes()
        {
            CurFg = -1;
            CurBg = -1;
            CurFlags = 0;
        }

        public void EnterAltScreen()
        {
            if (_isAltScreen) return;
            _isAltScreen = true;
            _altCells = new TerminalCell[Cols * Rows];
            Array.Copy(_cells, _altCells, _cells.Length);
            _altCursorX = CursorX;
            _altCursorY = CursorY;
            var blank = BlankCell();
            for (int i = 0; i < _cells.Length; i++) _cells[i] = blank;
            CursorX = 0;
            CursorY = 0;
            ScrollTop = 0;
            ScrollBottom = Rows - 1;
        }

        public void LeaveAltScreen()
        {
            if (!_isAltScreen) return;
            _isAltScreen = false;
            if (_altCells != null && _altCells.Length == _cells.Length)
            {
                Array.Copy(_altCells, _cells, _cells.Length);
            }
            CursorX = _altCursorX;
            CursorY = _altCursorY;
            _altCells = null;
            ScrollTop = 0;
            ScrollBottom = Rows - 1;
        }
    }
}
