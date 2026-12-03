namespace KiroSSH.Terminal
{
    public static class CharWidth
    {
        public static int Get(char c)
        {
            int cp = (int)c;
            if (cp < 0x1100) return 1;
            if (IsWide(cp)) return 2;
            return 1;
        }

        private static bool IsWide(int cp)
        {
            if (cp >= 0x1100 && cp <= 0x115F) return true;
            if (cp >= 0x2E80 && cp <= 0x303E) return true;
            if (cp >= 0x3041 && cp <= 0x33BF) return true;
            if (cp >= 0x3400 && cp <= 0x4DBF) return true;
            if (cp >= 0x4E00 && cp <= 0xA4CF) return true;
            if (cp >= 0xA960 && cp <= 0xA97C) return true;
            if (cp >= 0xAC00 && cp <= 0xD7A3) return true;
            if (cp >= 0xF900 && cp <= 0xFAFF) return true;
            if (cp >= 0xFE30 && cp <= 0xFE6F) return true;
            if (cp >= 0xFF01 && cp <= 0xFF60) return true;
            if (cp >= 0xFFE0 && cp <= 0xFFE6) return true;
            return false;
        }
    }
}
