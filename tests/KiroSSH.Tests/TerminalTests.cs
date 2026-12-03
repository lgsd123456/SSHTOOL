using System.Text;
using KiroSSH.Terminal;
using Xunit;

namespace KiroSSH.Tests
{
    public class TerminalTests
    {
        private static (TerminalScreen screen, AnsiParser parser) Create(int cols = 20, int rows = 5)
        {
            var screen = new TerminalScreen(cols, rows);
            return (screen, new AnsiParser(screen));
        }

        // Visible text of a screen row, without wide-character filler cells and trailing spaces.
        private static string Row(TerminalScreen screen, int screenRow)
        {
            var sb = new StringBuilder();
            foreach (var cell in screen.GetScreenRow(screenRow))
            {
                if (cell.Ch != '\0') sb.Append(cell.Ch);
            }
            return sb.ToString().TrimEnd();
        }

        [Fact]
        public void PlainText_IsWrittenAtCursor()
        {
            var (s, p) = Create();
            p.Feed("hello");
            Assert.Equal("hello", Row(s, 0));
            Assert.Equal(5, s.CursorX);
        }

        [Fact]
        public void CarriageReturnLineFeed_MovesToNextLine()
        {
            var (s, p) = Create();
            p.Feed("a\r\nb");
            Assert.Equal("a", Row(s, 0));
            Assert.Equal("b", Row(s, 1));
        }

        [Fact]
        public void CursorPosition_IsOneBased()
        {
            var (s, p) = Create();
            p.Feed("\x1b[3;5H");
            Assert.Equal(2, s.CursorY);
            Assert.Equal(4, s.CursorX);
        }

        [Fact]
        public void EraseToEndOfLine_RemovesTail()
        {
            var (s, p) = Create();
            p.Feed("abcdef\x1b[3D\x1b[K");
            Assert.Equal("abc", Row(s, 0));
        }

        [Fact]
        public void Sgr_SetsStandard256AndTrueColor()
        {
            var (s, p) = Create();
            p.Feed("\x1b[31mA\x1b[38;5;196mB\x1b[38;2;10;20;30mC\x1b[0mD");
            var row = s.GetScreenRow(0);
            Assert.Equal(AnsiPalette.Standard[1], row[0].Fg);
            Assert.Equal(AnsiPalette.Color256(196), row[1].Fg);
            Assert.Equal(0x0A141E, row[2].Fg);
            Assert.Equal(-1, row[3].Fg);
        }

        [Fact]
        public void AltScreen_RestoresMainScreenAndCursor()
        {
            var (s, p) = Create();
            p.Feed("main");
            p.Feed("\x1b[?1049h");
            Assert.True(s.IsAltScreen);
            Assert.Equal("", Row(s, 0));
            p.Feed("vim screen");
            p.Feed("\x1b[?1049l");
            Assert.False(s.IsAltScreen);
            Assert.Equal("main", Row(s, 0));
            Assert.Equal(4, s.CursorX);
        }

        [Fact]
        public void AltScreen_DoesNotFillScrollback()
        {
            var (s, p) = Create(10, 3);
            p.Feed("\x1b[?1049h");
            for (int i = 0; i < 20; i++) p.Feed("line\r\n");
            Assert.Empty(s.History);
        }

        [Fact]
        public void WideCharacter_UsesTwoCells()
        {
            var (s, p) = Create();
            p.Feed("中a");
            var row = s.GetScreenRow(0);
            Assert.Equal('中', row[0].Ch);
            Assert.Equal('\0', row[1].Ch);
            Assert.Equal('a', row[2].Ch);
            Assert.Equal(3, s.CursorX);
        }

        [Fact]
        public void Scrollback_IsLimitedAndSetterTrimsExactly()
        {
            var (s, p) = Create(10, 3);
            s.MaxHistory = 5;
            for (int i = 0; i < 400; i++) p.Feed("x\r\n");
            // Trimming happens in batches of up to 256 extra lines for speed.
            Assert.True(s.History.Count <= 5 + 256);
            s.MaxHistory = 5;
            Assert.Equal(5, s.History.Count);
        }

        [Fact]
        public void ClearHistory_EmptiesScrollback()
        {
            var (s, p) = Create(10, 3);
            for (int i = 0; i < 10; i++) p.Feed("x\r\n");
            Assert.NotEmpty(s.History);
            s.ClearHistory();
            Assert.Empty(s.History);
        }

        [Theory]
        [InlineData('a', 1)]
        [InlineData('中', 2)]
        [InlineData('한', 2)]
        [InlineData('Ａ', 2)]
        public void CharWidth_DetectsWideCharacters(char c, int expected)
        {
            Assert.Equal(expected, CharWidth.Get(c));
        }
    }
}
