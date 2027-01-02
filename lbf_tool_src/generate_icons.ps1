$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if (-not (Test-Path "icons")) {
    New-Item -ItemType Directory -Path "icons" | Out-Null
}

Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

public static class BioShockIconBuilder
{
    // Art-Deco BioShock Brass / Gold / Bronze Palette (inspired by Rapture Lighthouse emblem)
    static readonly Color OutDark     = Color.FromArgb(255, 26, 16, 8);     // #1A1008
    static readonly Color BrzDeep     = Color.FromArgb(255, 68, 36, 12);    // #44240C
    static readonly Color BrzDark     = Color.FromArgb(255, 108, 60, 20);   // #6C3C14
    static readonly Color BrassMid    = Color.FromArgb(255, 162, 96, 32);   // #A26020
    static readonly Color BrassBright = Color.FromArgb(255, 212, 138, 48);  // #D48A30
    static readonly Color GoldLight   = Color.FromArgb(255, 244, 188, 82);  // #F4BC52
    static readonly Color GoldGlow    = Color.FromArgb(255, 255, 228, 142); // #FFE48E
    static readonly Color BeaconCore  = Color.FromArgb(255, 255, 248, 208); // #FFF8D0

    // Pixel-Art Document Palette (matching csf_file.ico style)
    static readonly Color DocOut      = Color.FromArgb(255, 26, 32, 44);    // #1A202C
    static readonly Color DocWhite    = Color.FromArgb(255, 255, 255, 255); // #FFFFFF
    static readonly Color DocPaper    = Color.FromArgb(255, 244, 247, 252); // #F4F7FC
    static readonly Color DocEdge1    = Color.FromArgb(255, 212, 222, 236); // #D4DEEC
    static readonly Color DocEdge2    = Color.FromArgb(255, 164, 178, 198); // #A4B2C6
    static readonly Color DocLine1    = Color.FromArgb(255, 146, 162, 184); // #92A2B8
    static readonly Color DocLine2    = Color.FromArgb(255, 176, 190, 208); // #B0BED0
    static readonly Color BanTop      = Color.FromArgb(255, 102, 214, 255); // #66D6FF
    static readonly Color BanFill     = Color.FromArgb(255, 32, 148, 232);  // #2094E8
    static readonly Color BanDark     = Color.FromArgb(255, 18, 92, 168);   // #125CA8

    static void Put(Bitmap bmp, int x, int y, Color c)
    {
        if (x >= 0 && x < bmp.Width && y >= 0 && y < bmp.Height)
            bmp.SetPixel(x, y, c);
    }

    static void HLine(Bitmap bmp, int x1, int x2, int y, Color c)
    {
        if (y < 0 || y >= bmp.Height) return;
        if (x1 > x2) { int t = x1; x1 = x2; x2 = t; }
        for (int x = Math.Max(0, x1); x <= Math.Min(bmp.Width - 1, x2); x++)
            bmp.SetPixel(x, y, c);
    }

    static void FillRect(Bitmap bmp, int x, int y, int w, int h, Color c)
    {
        for (int py = y; py < y + h; py++)
            HLine(bmp, x, x + w - 1, py, c);
    }

    static void ApplyOutline(Bitmap bmp, bool[,] mask, Color outlineColor, bool eightConnected)
    {
        int w = bmp.Width, h = bmp.Height;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (mask[x, y]) continue;
                bool touch = false;
                for (int dy = -1; dy <= 1 && !touch; dy++)
                {
                    for (int dx = -1; dx <= 1 && !touch; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        if (!eightConnected && dx != 0 && dy != 0) continue;
                        int nx = x + dx, ny = y + dy;
                        if (nx >= 0 && nx < w && ny >= 0 && ny < h && mask[nx, ny])
                            touch = true;
                    }
                }
                if (touch) bmp.SetPixel(x, y, outlineColor);
            }
        }
    }

    static void ShadeSpan(Bitmap bmp, bool[,] mask, int x1, int x2, int y, bool fluted, bool waveStripe)
    {
        if (y < 0 || y >= bmp.Height) return;
        int len = x2 - x1 + 1;
        for (int x = x1; x <= x2; x++)
        {
            if (x < 0 || x >= bmp.Width) continue;
            mask[x, y] = true;
            double t = (len <= 1) ? 0.5 : (double)(x - x1) / (len - 1);

            Color c;
            if (waveStripe)
            {
                c = (t < 0.25) ? BrzDark : (t < 0.65 ? BrzDeep : OutDark);
            }
            else
            {
                if (t < 0.15)      c = GoldGlow;
                else if (t < 0.36) c = GoldLight;
                else if (t < 0.60) c = BrassBright;
                else if (t < 0.82) c = BrassMid;
                else               c = BrzDark;

                if (fluted && len >= 10)
                {
                    int dx2 = Math.Abs((x * 2) - (x1 + x2));
                    if (dx2 <= 1)
                        c = GoldLight;
                    else if (dx2 == 6 || dx2 == 7)
                        c = BrzDeep;
                    else if (dx2 == 10 || dx2 == 11)
                        c = BrassBright;
                }
            }
            bmp.SetPixel(x, y, c);
        }
    }

    public static Bitmap CreatePillar64()
    {
        Bitmap bmp = new Bitmap(64, 64, PixelFormat.Format32bppArgb);
        bool[,] mask = new bool[64, 64];
        int cxL = 31, cxR = 32;

        // 1. Twin Vertical Art-Deco Wings (y = 2..15)
        int[][] wingRows = new int[][] {
            new int[] {  2, 3, 3 },
            new int[] {  3, 3, 4 },
            new int[] {  4, 3, 4 },
            new int[] {  5, 3, 5 },
            new int[] {  6, 3, 5 },
            new int[] {  7, 3, 6 },
            new int[] {  8, 3, 6 },
            new int[] {  9, 3, 6 },
            new int[] { 10, 3, 6 },
            new int[] { 11, 3, 6 },
            new int[] { 12, 2, 5 },
            new int[] { 13, 1, 5 },
            new int[] { 14, 0, 4 },
            new int[] { 15, 0, 2 }
        };
        foreach (var r in wingRows)
        {
            ShadeSpan(bmp, mask, cxL - r[2], cxL - r[1], r[0], false, false);
            ShadeSpan(bmp, mask, cxR + r[1], cxR + r[2], r[0], false, false);
        }

        // Statue figure head & shoulders between wings (y = 10..13)
        ShadeSpan(bmp, mask, 31, 32, 10, false, false);
        ShadeSpan(bmp, mask, 31, 32, 11, false, false);
        ShadeSpan(bmp, mask, 30, 33, 12, false, false);
        ShadeSpan(bmp, mask, 30, 33, 13, false, false);
        Put(bmp, 31, 10, GoldGlow);

        // Statue pedestal neck (y = 16..18)
        ShadeSpan(bmp, mask, 30, 33, 16, false, false);
        ShadeSpan(bmp, mask, 30, 33, 17, false, false);
        ShadeSpan(bmp, mask, 29, 34, 18, false, false);
        HLine(bmp, 29, 34, 18, BrzDark);

        // 2. Upper Lantern / Beacon Tier (y = 19..24)
        for (int y = 19; y <= 24; y++)
            ShadeSpan(bmp, mask, cxL - 4, cxR + 4, y, false, false);
        HLine(bmp, cxL - 4, cxR + 4, 19, GoldGlow);
        for (int y = 21; y <= 23; y++)
        {
            Put(bmp, 29, y, GoldGlow);
            Put(bmp, 31, y, BeaconCore);
            Put(bmp, 32, y, GoldGlow);
            Put(bmp, 34, y, GoldLight);
        }
        HLine(bmp, cxL - 4, cxR + 4, 24, BrzDeep);

        // Twin shoulder spires (y = 22..25)
        for (int y = 22; y <= 25; y++)
        {
            mask[24, y] = true; Put(bmp, 24, y, y == 22 ? GoldGlow : GoldLight);
            mask[39, y] = true; Put(bmp, 39, y, y == 22 ? GoldLight : BrassMid);
        }

        // 3. Tall Stepped Art-Deco Tower Column (y = 25..46)
        for (int y = 25; y <= 31; y++)
            ShadeSpan(bmp, mask, cxL - 6, cxR + 6, y, true, false);
        HLine(bmp, cxL - 6, cxR + 6, 25, GoldGlow);
        for (int y = 27; y <= 29; y++)
        {
            Put(bmp, 29, y, GoldGlow);
            Put(bmp, 34, y, GoldLight);
        }
        HLine(bmp, cxL - 6, cxR + 6, 31, BrzDeep);

        for (int y = 32; y <= 39; y++)
            ShadeSpan(bmp, mask, cxL - 7, cxR + 7, y, true, false);
        HLine(bmp, cxL - 7, cxR + 7, 32, GoldLight);
        for (int y = 34; y <= 37; y++)
        {
            Put(bmp, 31, y, BeaconCore);
            Put(bmp, 32, y, GoldGlow);
        }
        HLine(bmp, cxL - 7, cxR + 7, 39, BrzDeep);

        for (int y = 40; y <= 46; y++)
            ShadeSpan(bmp, mask, cxL - 8, cxR + 8, y, true, false);
        HLine(bmp, cxL - 8, cxR + 8, 40, GoldLight);
        for (int y = 42; y <= 45; y++)
        {
            Put(bmp, 30, y, BrzDeep);
            Put(bmp, 31, y, GoldGlow);
            Put(bmp, 32, y, GoldLight);
            Put(bmp, 33, y, BrzDeep);
        }
        HLine(bmp, cxL - 8, cxR + 8, 46, BrzDeep);

        // 4. Stepped Art-Deco Plinth & Reflection Foot (y = 47..60)
        ShadeSpan(bmp, mask, cxL - 10, cxR + 10, 47, true, false);
        Put(bmp, cxL - 10, 47, GoldGlow); Put(bmp, cxL - 9, 47, GoldGlow);
        ShadeSpan(bmp, mask, cxL - 10, cxR + 10, 48, true, false);

        ShadeSpan(bmp, mask, cxL - 12, cxR + 12, 49, true, false);
        Put(bmp, cxL - 12, 49, GoldGlow); Put(bmp, cxL - 11, 49, GoldGlow);
        ShadeSpan(bmp, mask, cxL - 12, cxR + 12, 50, true, false);

        ShadeSpan(bmp, mask, cxL - 14, cxR + 14, 51, false, false);
        Put(bmp, cxL - 14, 51, GoldGlow); Put(bmp, cxL - 13, 51, GoldGlow);
        ShadeSpan(bmp, mask, cxL - 14, cxR + 14, 52, false, true);
        ShadeSpan(bmp, mask, cxL - 14, cxR + 14, 53, false, false);
        ShadeSpan(bmp, mask, cxL - 13, cxR + 13, 54, false, true);

        ShadeSpan(bmp, mask, cxL - 12, cxR + 12, 55, false, false);
        ShadeSpan(bmp, mask, cxL - 11, cxR + 11, 56, false, true);
        ShadeSpan(bmp, mask, cxL -  9, cxR +  9, 57, false, false);
        ShadeSpan(bmp, mask, cxL -  7, cxR +  7, 58, false, true);
        ShadeSpan(bmp, mask, cxL -  5, cxR +  5, 59, false, false);
        ShadeSpan(bmp, mask, cxL -  3, cxR +  3, 60, false, false);

        ApplyOutline(bmp, mask, OutDark, true);
        return bmp;
    }

    public static Bitmap CreatePillar32()
    {
        Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        bool[,] mask = new bool[32, 32];
        int cxL = 15, cxR = 16;

        int[][] wings = new int[][] {
            new int[] { 1, 2, 2 },
            new int[] { 2, 2, 3 },
            new int[] { 3, 2, 3 },
            new int[] { 4, 2, 3 },
            new int[] { 5, 2, 3 },
            new int[] { 6, 1, 2 },
            new int[] { 7, 0, 1 }
        };
        foreach (var r in wings)
        {
            ShadeSpan(bmp, mask, cxL - r[2], cxL - r[1], r[0], false, false);
            ShadeSpan(bmp, mask, cxR + r[1], cxR + r[2], r[0], false, false);
        }
        ShadeSpan(bmp, mask, 15, 16, 5, false, false);
        ShadeSpan(bmp, mask, 15, 16, 6, false, false);
        Put(bmp, 15, 5, GoldGlow);

        ShadeSpan(bmp, mask, 14, 17, 8, false, false);

        for (int y = 9; y <= 11; y++)
            ShadeSpan(bmp, mask, 13, 18, y, false, false);
        Put(bmp, 15, 10, BeaconCore);
        Put(bmp, 16, 10, GoldGlow);
        HLine(bmp, 13, 18, 11, BrzDeep);

        mask[11, 11] = true; Put(bmp, 11, 11, GoldGlow);
        mask[20, 11] = true; Put(bmp, 20, 11, BrassBright);

        for (int y = 12; y <= 16; y++)
            ShadeSpan(bmp, mask, 12, 19, y, false, false);
        HLine(bmp, 12, 19, 12, GoldGlow);
        Put(bmp, 15, 14, GoldGlow); Put(bmp, 15, 15, GoldLight);
        HLine(bmp, 12, 19, 16, BrzDeep);

        for (int y = 17; y <= 22; y++)
            ShadeSpan(bmp, mask, 11, 20, y, false, false);
        HLine(bmp, 11, 20, 17, GoldLight);
        Put(bmp, 15, 19, BeaconCore); Put(bmp, 15, 20, GoldGlow);
        Put(bmp, 13, 19, BrzDeep);    Put(bmp, 18, 19, BrzDeep);
        HLine(bmp, 11, 20, 22, BrzDeep);

        int[] bh = new int[] { 5, 6, 7, 7, 6, 5, 3 };
        for (int i = 0; i < bh.Length; i++)
        {
            int y = 23 + i;
            bool stripe = (y == 25 || y == 27);
            ShadeSpan(bmp, mask, cxL - bh[i], cxR + bh[i], y, false, stripe);
        }

        ApplyOutline(bmp, mask, OutDark, true);
        return bmp;
    }

    public static Bitmap CreatePillar16()
    {
        Bitmap bmp = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
        bool[,] mask = new bool[16, 16];

        mask[5, 1] = true; Put(bmp, 5, 1, GoldGlow);
        mask[10, 1] = true; Put(bmp, 10, 1, BrassBright);
        ShadeSpan(bmp, mask, 5, 6, 2, false, false);
        ShadeSpan(bmp, mask, 9, 10, 2, false, false);
        ShadeSpan(bmp, mask, 5, 10, 3, false, false);
        Put(bmp, 7, 2, GoldGlow); Put(bmp, 8, 2, GoldLight);
        ShadeSpan(bmp, mask, 6, 9, 4, false, false);

        ShadeSpan(bmp, mask, 6, 9, 5, false, false);
        Put(bmp, 7, 5, BeaconCore);
        ShadeSpan(bmp, mask, 5, 10, 6, false, false);
        ShadeSpan(bmp, mask, 5, 10, 7, false, false);
        HLine(bmp, 5, 10, 7, BrzDark);
        ShadeSpan(bmp, mask, 5, 10, 8, false, false);
        ShadeSpan(bmp, mask, 5, 10, 9, false, false);
        Put(bmp, 7, 8, BeaconCore); Put(bmp, 7, 9, GoldGlow);
        ShadeSpan(bmp, mask, 5, 10, 10, false, false);
        HLine(bmp, 5, 10, 10, BrzDeep);

        ShadeSpan(bmp, mask, 4, 11, 11, false, false);
        ShadeSpan(bmp, mask, 3, 12, 12, false, false);
        ShadeSpan(bmp, mask, 4, 11, 13, false, true);
        ShadeSpan(bmp, mask, 5, 10, 14, false, false);

        ApplyOutline(bmp, mask, OutDark, false);
        return bmp;
    }

    static void DrawBannerGlyph(Bitmap bmp, int ox, int oy, string[] pattern)
    {
        int h = pattern.Length;
        int w = pattern[0].Length;
        for (int r = 0; r < h; r++)
            for (int c = 0; c < w; c++)
                if (pattern[r][c] == '#')
                    Put(bmp, ox + c + 1, oy + r + 1, BanDark);
        for (int r = 0; r < h; r++)
            for (int c = 0; c < w; c++)
                if (pattern[r][c] == '#')
                    Put(bmp, ox + c, oy + r, DocWhite);
    }

    public static Bitmap CreateLbfDoc64()
    {
        Bitmap bmp = new Bitmap(64, 64, PixelFormat.Format32bppArgb);

        HLine(bmp, 7, 38, 2, DocOut);
        HLine(bmp, 7, 48, 59, DocOut);
        for (int y = 3; y <= 58; y++) Put(bmp, 6, y, DocOut);
        for (int y = 13; y <= 58; y++) Put(bmp, 49, y, DocOut);

        for (int y = 3; y <= 58; y++)
        {
            int maxX = (y < 13) ? (37 + (y - 2)) : 48;
            for (int x = 7; x <= maxX; x++)
            {
                Color c = DocPaper;
                if (x == 7 || y == 3) c = DocWhite;
                if (y >= 14 && x == 47) c = DocEdge1;
                if (y >= 14 && x == 48) c = DocEdge2;
                if (y == 57 && x >= 8) c = DocEdge1;
                if (y == 58 && x >= 8) c = DocEdge2;
                Put(bmp, x, y, c);
            }
        }

        for (int y = 3; y <= 12; y++) Put(bmp, 38, y, DocOut);
        HLine(bmp, 38, 49, 13, DocOut);
        for (int i = 0; i <= 11; i++)
        {
            Put(bmp, 38 + i, 2 + i, DocOut);
            if (i >= 1 && i <= 10) Put(bmp, 38 + i, 3 + i, DocWhite);
        }
        for (int y = 4; y <= 12; y++)
            for (int x = 39; x < 37 + (y - 1); x++)
                Put(bmp, x, y, (y == 12 || x == 39) ? DocEdge2 : DocEdge1);

        HLine(bmp, 9, 45, 13, DocOut);
        HLine(bmp, 9, 45, 30, DocOut);
        for (int y = 13; y <= 30; y++) { Put(bmp, 9, y, DocOut); Put(bmp, 45, y, DocOut); }
        HLine(bmp, 10, 44, 14, BanTop);
        FillRect(bmp, 10, 15, 35, 14, BanFill);
        HLine(bmp, 10, 44, 29, BanDark);

        string[] glyphL = new string[] {
            "##....",
            "##....",
            "##....",
            "##....",
            "##....",
            "##....",
            "##....",
            "##....",
            "######",
            "######"
        };
        string[] glyphB = new string[] {
            "######.",
            "#######",
            "##...##",
            "##...##",
            "######.",
            "######.",
            "##...##",
            "##...##",
            "#######",
            "######."
        };
        string[] glyphF = new string[] {
            "######",
            "######",
            "##....",
            "##....",
            "#####.",
            "#####.",
            "##....",
            "##....",
            "##....",
            "##...."
        };
        DrawBannerGlyph(bmp, 16, 17, glyphL);
        DrawBannerGlyph(bmp, 24, 17, glyphB);
        DrawBannerGlyph(bmp, 33, 17, glyphF);

        int[] lineRows   = new int[] { 34, 38, 42, 46, 50 };
        int[] lineWidths = new int[] { 23, 21, 19, 17, 15 };
        for (int i = 0; i < lineRows.Length; i++)
        {
            FillRect(bmp, 11, lineRows[i], lineWidths[i], 2, DocLine1);
            HLine(bmp, 11, 11 + lineWidths[i] - 1, lineRows[i] + 2, DocLine2);
        }

        using (Bitmap badge = CreatePillar32())
        {
            int bx = 31, by = 31;
            for (int py = 0; py < 32; py++)
                for (int px = 0; px < 32; px++)
                {
                    Color bc = badge.GetPixel(px, py);
                    if (bc.A > 0) Put(bmp, bx + px, by + py, bc);
                }
        }
        return bmp;
    }

    public static Bitmap CreateLbfDoc32()
    {
        Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        HLine(bmp, 4, 19, 1, DocOut);
        HLine(bmp, 4, 23, 29, DocOut);
        for (int y = 2; y <= 28; y++) Put(bmp, 3, y, DocOut);
        for (int y = 6; y <= 28; y++) Put(bmp, 24, y, DocOut);
        for (int y = 2; y <= 28; y++)
        {
            int maxX = (y < 6) ? (18 + (y - 1)) : 23;
            for (int x = 4; x <= maxX; x++)
                Put(bmp, x, y, (x == 4 || y == 2) ? DocWhite : (x == 23 || y == 28 ? DocEdge1 : DocPaper));
        }
        for (int y = 2; y <= 5; y++) Put(bmp, 19, y, DocOut);
        HLine(bmp, 19, 24, 6, DocOut);
        for (int i = 0; i <= 5; i++) Put(bmp, 19 + i, 1 + i, DocOut);

        FillRect(bmp, 5, 7, 18, 9, DocOut);
        HLine(bmp, 6, 21, 8, BanTop);
        FillRect(bmp, 6, 9, 16, 5, BanFill);
        HLine(bmp, 6, 21, 14, BanDark);

        // Clean 3x5 pixel "L B F" centered at x=8..19, y=9..13
        // L: x=8..10
        for (int y = 9; y <= 13; y++) Put(bmp, 8, y, DocWhite);
        HLine(bmp, 8, 10, 13, DocWhite);
        // B: x=12..14 (classic 3x5 pixel B: ##. / #.# / ##. / #.# / ##.)
        for (int y = 9; y <= 13; y++) Put(bmp, 12, y, DocWhite);
        Put(bmp, 13, 9, DocWhite); Put(bmp, 13, 11, DocWhite); Put(bmp, 13, 13, DocWhite);
        Put(bmp, 14, 10, DocWhite); Put(bmp, 14, 12, DocWhite);
        // F: x=16..18
        for (int y = 9; y <= 13; y++) Put(bmp, 16, y, DocWhite);
        HLine(bmp, 16, 18, 9, DocWhite);
        HLine(bmp, 16, 17, 11, DocWhite);

        HLine(bmp, 6, 15, 17, DocLine1);
        HLine(bmp, 6, 14, 20, DocLine1);
        HLine(bmp, 6, 13, 23, DocLine1);
        HLine(bmp, 6, 12, 26, DocLine1);

        using (Bitmap b16 = CreatePillar16())
        {
            for (int py = 0; py < 16; py++)
                for (int px = 0; px < 16; px++)
                {
                    Color c = b16.GetPixel(px, py);
                    if (c.A > 0) Put(bmp, 15 + px, 15 + py, c);
                }
        }
        return bmp;
    }

    public static Bitmap CreateLbfDoc16()
    {
        Bitmap bmp = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
        HLine(bmp, 2, 9, 0, DocOut);
        HLine(bmp, 2, 11, 14, DocOut);
        for (int y = 1; y <= 13; y++) Put(bmp, 1, y, DocOut);
        for (int y = 3; y <= 13; y++) Put(bmp, 12, y, DocOut);
        for (int y = 1; y <= 13; y++)
        {
            int mx = (y < 3) ? (9 + y) : 11;
            for (int x = 2; x <= mx; x++) Put(bmp, x, y, DocWhite);
        }
        Put(bmp, 9, 1, DocOut); Put(bmp, 9, 2, DocOut);
        Put(bmp, 10, 1, DocOut); Put(bmp, 11, 2, DocOut); Put(bmp, 10, 3, DocOut); Put(bmp, 11, 3, DocOut);

        FillRect(bmp, 2, 4, 10, 4, BanFill);
        HLine(bmp, 2, 11, 4, BanTop);
        Put(bmp, 3, 5, DocWhite); Put(bmp, 3, 6, DocWhite); Put(bmp, 4, 6, DocWhite);
        Put(bmp, 6, 5, DocWhite); Put(bmp, 6, 6, DocWhite); Put(bmp, 7, 5, DocWhite); Put(bmp, 7, 6, DocWhite);
        Put(bmp, 9, 5, DocWhite); Put(bmp, 9, 6, DocWhite); Put(bmp, 10, 5, DocWhite);

        HLine(bmp, 3, 7, 9, DocLine1);
        HLine(bmp, 3, 6, 11, DocLine1);

        int[,] mini = new int[,] {
            { 0,1,0,0,0,1,0 },
            { 0,1,2,1,2,1,0 },
            { 0,0,1,3,1,0,0 },
            { 0,0,1,2,1,0,0 },
            { 0,1,2,3,2,1,0 },
            { 0,1,2,2,2,1,0 },
            { 1,2,3,2,2,1,1 },
            { 1,1,2,2,1,1,1 },
            { 0,1,1,1,1,1,0 }
        };
        for (int py = 0; py < 9; py++)
            for (int px = 0; px < 7; px++)
            {
                int v = mini[py, px];
                if (v == 0) continue;
                Color c = (v == 1) ? OutDark : (v == 2 ? BrassBright : GoldGlow);
                Put(bmp, 8 + px, 7 + py, c);
            }
        return bmp;
    }

    public static Bitmap ScaleNearest(Bitmap src, int targetSize)
    {
        Bitmap dst = new Bitmap(targetSize, targetSize, PixelFormat.Format32bppArgb);
        for (int y = 0; y < targetSize; y++)
        {
            int sy = (y * src.Height) / targetSize;
            for (int x = 0; x < targetSize; x++)
            {
                int sx = (x * src.Width) / targetSize;
                dst.SetPixel(x, y, src.GetPixel(sx, sy));
            }
        }
        return dst;
    }

    // Encode a single Bitmap as 32bpp BGRA DIB (BITMAPINFOHEADER + XOR BGRA + 1bpp AND mask) for Windows ICO
    static byte[] EncodeDib32(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        int andStride = ((w + 31) / 32) * 4;
        int xorBytes = w * h * 4;
        int andBytes = andStride * h;

        using (MemoryStream ms = new MemoryStream(40 + xorBytes + andBytes))
        using (BinaryWriter bw = new BinaryWriter(ms))
        {
            // BITMAPINFOHEADER (40 bytes)
            bw.Write((uint)40);
            bw.Write((int)w);
            bw.Write((int)(h * 2)); // doubled height for XOR + AND masks
            bw.Write((ushort)1);    // planes
            bw.Write((ushort)32);   // bitCount
            bw.Write((uint)0);      // BI_RGB
            bw.Write((uint)(xorBytes + andBytes));
            bw.Write((int)0);
            bw.Write((int)0);
            bw.Write((uint)0);
            bw.Write((uint)0);

            // Bottom-up BGRA XOR pixels
            for (int y = h - 1; y >= 0; y--)
            {
                for (int x = 0; x < w; x++)
                {
                    Color c = bmp.GetPixel(x, y);
                    bw.Write(c.B);
                    bw.Write(c.G);
                    bw.Write(c.R);
                    bw.Write(c.A);
                }
            }

            // Bottom-up 1bpp AND mask (bit=1 when alpha==0)
            byte[] rowMask = new byte[andStride];
            for (int y = h - 1; y >= 0; y--)
            {
                Array.Clear(rowMask, 0, rowMask.Length);
                for (int x = 0; x < w; x++)
                {
                    if (bmp.GetPixel(x, y).A == 0)
                        rowMask[x >> 3] |= (byte)(0x80 >> (x & 7));
                }
                bw.Write(rowMask);
            }

            bw.Flush();
            return ms.ToArray();
        }
    }

    static byte[] EncodePng(Bitmap bmp)
    {
        using (MemoryStream ms = new MemoryStream())
        {
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }

    // Write 7-entry Windows .ico (16, 24, 32, 48, 64, 128 as 32bpp DIB; 256 as PNG) matching csf_file.ico structure!
    public static void SaveMultiSizeIco(string path, Bitmap b16, Bitmap b32, Bitmap b64)
    {
        Bitmap[] frames = new Bitmap[] {
            b16,
            ScaleNearest(b32, 24),
            b32,
            ScaleNearest(b32, 48), // 1.5x nearest or 64->48: wait, 32->64 is 2x; let's use 24 from 32 and 48 from 64!
            b64,
            ScaleNearest(b64, 128),
            ScaleNearest(b64, 256)
        };
        frames[3].Dispose();
        frames[3] = ScaleNearest(b64, 48);

        List<byte[]> payloads = new List<byte[]>(frames.Length);
        for (int i = 0; i < frames.Length; i++)
        {
            if (frames[i].Width == 256)
                payloads.Add(EncodePng(frames[i]));
            else
                payloads.Add(EncodeDib32(frames[i]));
        }

        using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            bw.Write((ushort)0); // reserved
            bw.Write((ushort)1); // type = ICO
            bw.Write((ushort)frames.Length);

            int offset = 6 + frames.Length * 16;
            for (int i = 0; i < frames.Length; i++)
            {
                int w = frames[i].Width;
                int h = frames[i].Height;
                bw.Write((byte)(w >= 256 ? 0 : w));
                bw.Write((byte)(h >= 256 ? 0 : h));
                bw.Write((byte)0);  // palette
                bw.Write((byte)0);  // reserved
                bw.Write((ushort)1);  // planes
                bw.Write((ushort)32); // bpp
                bw.Write((uint)payloads[i].Length);
                bw.Write((uint)offset);
                offset += payloads[i].Length;
            }

            for (int i = 0; i < payloads.Count; i++)
                bw.Write(payloads[i]);
        }

        frames[1].Dispose();
        frames[3].Dispose();
        frames[5].Dispose();
        frames[6].Dispose();
    }
}
"@

$p16 = [BioShockIconBuilder]::CreatePillar16()
$p32 = [BioShockIconBuilder]::CreatePillar32()
$p64 = [BioShockIconBuilder]::CreatePillar64()
[BioShockIconBuilder]::SaveMultiSizeIco((Join-Path $PSScriptRoot "icons\app.ico"), $p16, $p32, $p64)

$d16 = [BioShockIconBuilder]::CreateLbfDoc16()
$d32 = [BioShockIconBuilder]::CreateLbfDoc32()
$d64 = [BioShockIconBuilder]::CreateLbfDoc64()
[BioShockIconBuilder]::SaveMultiSizeIco((Join-Path $PSScriptRoot "icons\lbf_file.ico"), $d16, $d32, $d64)

$p16.Dispose(); $p32.Dispose(); $p64.Dispose()
$d16.Dispose(); $d32.Dispose(); $d64.Dispose()

Write-Host "Generated icons\app.ico and icons\lbf_file.ico successfully."
