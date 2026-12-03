namespace KiroSSH.Terminal
{
    public static class AnsiPalette
    {
        public static readonly int[] Standard = new int[]
        {
 0x000000, 0xCD0000, 0x00CD00, 0xCDCD00, 0x0000EE, 0xCD00CD, 0x00CDCD, 0xE5E5E5,
 0x7F7F7F, 0xFF0000, 0x00FF00, 0xFFFF00, 0x5C5CFF, 0xFF00FF, 0x00FFFF, 0xFFFFFF
        };

        public static int Color256(int idx)
        {
            if (idx < 0) idx = 0;
            if (idx < 16) return Standard[idx];
            if (idx <= 231)
            {
                int i = idx - 16;
                int r = i / 36;
                int g = (i % 36) / 6;
                int b = i % 6;
                int[] steps = new int[] { 0, 95, 135, 175, 215, 255 };
                return (steps[r] << 16) | (steps[g] << 8) | steps[b];
            }
            if (idx > 255) idx = 255;
            int gray = 8 + (idx - 232) * 10;
            return (gray << 16) | (gray << 8) | gray;
        }
    }
}
