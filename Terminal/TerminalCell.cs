namespace KiroSSH.Terminal
{
    public struct TerminalCell
    {
        public char Ch;
        public int Fg;
        public int Bg;
        public byte Flags;
    }

    public static class CellFlags
    {
        public const byte Bold = 1;
        public const byte Underline = 2;
        public const byte Reverse = 4;
        public const byte Dim = 8;
        public const byte Italic = 16;
    }
}
