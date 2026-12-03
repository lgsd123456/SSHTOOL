using System;
using System.Collections.Generic;
using System.Text;

namespace KiroSSH.Terminal
{
    public class AnsiParser
    {
        private enum State { Ground, Esc, Csi, Osc, EscIntermediate }

        private readonly TerminalScreen _s;
        private State _state = State.Ground;
        private readonly StringBuilder _csi = new StringBuilder();
        private readonly StringBuilder _osc = new StringBuilder();

        public AnsiParser(TerminalScreen screen) { _s = screen; }

        public void Feed(string data)
        {
            for (int i = 0; i < data.Length; i++)
            {
                char ch = data[i];
                int code = ch;
                switch (_state)
                {
                    case State.Ground: Ground(ch, code); break;
                    case State.Esc: Esc(ch, code); break;
                    case State.Csi: Csi(ch, code); break;
                    case State.Osc: Osc(ch, code); break;
                    case State.EscIntermediate: _state = State.Ground; break;
                }
            }
        }

        private void Ground(char ch, int code)
        {
            if (code == 27) { _state = State.Esc; return; }
            if (code == 13) { _s.CarriageReturn(); return; }
            if (code == 10 || code == 11 || code == 12) { _s.LineFeed(); return; }
            if (code == 8) { _s.Backspace(); return; }
            if (code == 9) { _s.Tab(); return; }
            if (code == 7) { return; }
            if (code < 32) { return; }
            _s.PutChar(ch);
        }

        private void Esc(char ch, int code)
        {
            if (code == 91) { _csi.Clear(); _state = State.Csi; return; }
            if (code == 93) { _osc.Clear(); _state = State.Osc; return; }
            if (code == 77) { _s.ReverseIndex(); _state = State.Ground; return; }
            if (code == 68) { _s.LineFeed(); _state = State.Ground; return; }
            if (code == 69) { _s.CarriageReturn(); _s.LineFeed(); _state = State.Ground; return; }
            if (code == 55) { _s.SaveCursor(); _state = State.Ground; return; }
            if (code == 56) { _s.RestoreCursor(); _state = State.Ground; return; }
            if (code == 40 || code == 41 || code == 35) { _state = State.EscIntermediate; return; }
            _state = State.Ground;
        }

        private void Osc(char ch, int code)
        {
            if (code == 7) { _state = State.Ground; return; }
            if (code == 27) { _state = State.Ground; return; }
            if (_osc.Length < 1024) _osc.Append(ch);
        }

        private void Csi(char ch, int code)
        {
            if (code >= 64 && code <= 126)
            {
                Dispatch(_csi.ToString(), ch, code);
                _state = State.Ground;
                return;
            }
            if (_csi.Length < 256) _csi.Append(ch);
        }

        private List<int> ParseParams(string buf)
        {
            var list = new List<int>();
            if (buf.Length > 0 && (buf[0] == (char)63 || buf[0] == (char)62 || buf[0] == (char)33)) buf = buf.Substring(1);
            int cur = 0; bool has = false;
            for (int i = 0; i < buf.Length; i++)
            {
                char c = buf[i];
                if (c >= (char)48 && c <= (char)57) { cur = cur * 10 + (c - 48); has = true; }
                else if (c == (char)59) { list.Add(has ? cur : 0); cur = 0; has = false; }
                else { }
            }
            list.Add(has ? cur : 0);
            return list;
        }

        private static int Get(List<int> p, int idx, int def)
        {
            if (idx < p.Count && p[idx] != 0) return p[idx];
            if (idx < p.Count && p[idx] == 0) return (def == 0) ? 0 : def;
            return def;
        }

        private bool IsPrivate(string buf) => buf.Length > 0 && buf[0] == (char)63;

        private void Dispatch(string buf, char final, int code)
        {
            var p = ParseParams(buf);
            switch (code)
            {
                case 65: _s.SetCursor(_s.CursorX, _s.CursorY - Math.Max(1, Get(p, 0, 1))); break;
                case 66: _s.SetCursor(_s.CursorX, _s.CursorY + Math.Max(1, Get(p, 0, 1))); break;
                case 67: _s.SetCursor(_s.CursorX + Math.Max(1, Get(p, 0, 1)), _s.CursorY); break;
                case 68: _s.SetCursor(_s.CursorX - Math.Max(1, Get(p, 0, 1)), _s.CursorY); break;
                case 69: _s.SetCursor(0, _s.CursorY + Math.Max(1, Get(p, 0, 1))); break;
                case 70: _s.SetCursor(0, _s.CursorY - Math.Max(1, Get(p, 0, 1))); break;
                case 71: _s.SetCursor(Math.Max(1, Get(p, 0, 1)) - 1, _s.CursorY); break;
                case 100: _s.SetCursor(_s.CursorX, Math.Max(1, Get(p, 0, 1)) - 1); break;
                case 72: case 102: _s.SetCursor(Math.Max(1, Get(p, 1, 1)) - 1, Math.Max(1, Get(p, 0, 1)) - 1); break;
                case 74: _s.EraseInDisplay(Get(p, 0, 0)); break;
                case 75: _s.EraseInLine(Get(p, 0, 0)); break;
                case 76: _s.InsertLines(Math.Max(1, Get(p, 0, 1))); break;
                case 77: _s.DeleteLines(Math.Max(1, Get(p, 0, 1))); break;
                case 64: _s.InsertChars(Math.Max(1, Get(p, 0, 1))); break;
                case 80: _s.DeleteChars(Math.Max(1, Get(p, 0, 1))); break;
                case 88: _s.EraseChars(Math.Max(1, Get(p, 0, 1))); break;
                case 83: _s.ScrollUp(Math.Max(1, Get(p, 0, 1))); break;
                case 84: _s.ScrollDown(Math.Max(1, Get(p, 0, 1))); break;
                case 114: SetRegion(p); break;
                case 109: Sgr(p); break;
                case 104: SetMode(buf, p, true); break;
                case 108: SetMode(buf, p, false); break;
                case 115: _s.SaveCursor(); break;
                case 117: _s.RestoreCursor(); break;
                default: break;
            }
        }

        private void SetRegion(List<int> p)
        {
            if (p.Count >= 2 && (p[0] != 0 || p[1] != 0)) _s.SetScrollRegion(Math.Max(1, p[0]) - 1, Math.Max(1, p[1]) - 1);
            else _s.SetScrollRegion(0, _s.Rows - 1);
        }

        private void SetMode(string buf, List<int> p, bool set)
        {
            if (!IsPrivate(buf)) return;
            for (int i = 0; i < p.Count; i++)
            {
                int m = p[i];
                if (m == 25) _s.CursorVisible = set;
                else if (m == 1049 || m == 47 || m == 1047)
                {
                    if (set) _s.EnterAltScreen();
                    else _s.LeaveAltScreen();
                }
            }
        }

        private void Sgr(List<int> p)
        {
            if (p.Count == 0) { _s.ResetAttributes(); return; }
            for (int i = 0; i < p.Count; i++)
            {
                int n = p[i];
                if (n == 0) _s.ResetAttributes();
                else if (n == 1) _s.CurFlags |= CellFlags.Bold;
                else if (n == 2) _s.CurFlags |= CellFlags.Dim;
                else if (n == 3) _s.CurFlags |= CellFlags.Italic;
                else if (n == 4) _s.CurFlags |= CellFlags.Underline;
                else if (n == 7) _s.CurFlags |= CellFlags.Reverse;
                else if (n == 22) _s.CurFlags = (byte)(_s.CurFlags & ~(CellFlags.Bold | CellFlags.Dim));
                else if (n == 23) _s.CurFlags = (byte)(_s.CurFlags & ~CellFlags.Italic);
                else if (n == 24) _s.CurFlags = (byte)(_s.CurFlags & ~CellFlags.Underline);
                else if (n == 27) _s.CurFlags = (byte)(_s.CurFlags & ~CellFlags.Reverse);
                else if (n >= 30 && n <= 37) _s.CurFg = AnsiPalette.Standard[n - 30];
                else if (n == 39) _s.CurFg = -1;
                else if (n >= 40 && n <= 47) _s.CurBg = AnsiPalette.Standard[n - 40];
                else if (n == 49) _s.CurBg = -1;
                else if (n >= 90 && n <= 97) _s.CurFg = AnsiPalette.Standard[n - 90 + 8];
                else if (n >= 100 && n <= 107) _s.CurBg = AnsiPalette.Standard[n - 100 + 8];
                else if (n == 38) { i = ExtColor(p, i, true); }
                else if (n == 48) { i = ExtColor(p, i, false); }
            }
        }

        private int ExtColor(List<int> p, int i, bool fg)
        {
            if (i + 1 >= p.Count) return i;
            int mode = p[i + 1];
            if (mode == 5 && i + 2 < p.Count)
            {
                int rgb = AnsiPalette.Color256(p[i + 2]);
                if (fg) _s.CurFg = rgb; else _s.CurBg = rgb;
                return i + 2;
            }
            if (mode == 2 && i + 4 < p.Count)
            {
                int rgb = ((p[i + 2] & 255) << 16) | ((p[i + 3] & 255) << 8) | (p[i + 4] & 255);
                if (fg) _s.CurFg = rgb; else _s.CurBg = rgb;
                return i + 4;
            }
            return i;
        }
    }
}
