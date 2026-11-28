// Meshmesh - a little desktop cat that types and mouses along with you.
// Windows 10/11, .NET Framework 4.x (already installed on Windows). C# 5 syntax only,
// so it builds with the csc.exe that ships with Windows (see build.bat).
//
// Privacy: key presses are only used to animate the cat. Nothing is stored, logged or sent anywhere.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Net;
using System.Text.RegularExpressions;

[assembly: System.Reflection.AssemblyTitle("Meshmesh")]
[assembly: System.Reflection.AssemblyProduct("Meshmesh")]
[assembly: System.Reflection.AssemblyCompany("Mustafa Alaswany")]
[assembly: System.Reflection.AssemblyInformationalVersion(Meshmesh.Program.Version)]

namespace Meshmesh
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }

        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr h);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);
        [DllImport("user32.dll")]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLong")] public static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong")] public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int v);
        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr pid);
        [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")] public static extern uint MapVirtualKeyEx(uint code, uint mapType, IntPtr hkl);
        [DllImport("user32.dll")] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr hMod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] public static extern uint GetWindowPid(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder sb, int max);
        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }
    }

    class Key
    {
        public float X, Y, W;      // in key units
        public string Label;        // default label
        public string Shown;        // label currently shown
        public bool Left;           // which paw presses it
        public bool Held;
        public float Glow;
        public bool Layout;         // label follows the active keyboard layout (letters, digits, punctuation)
        public int Vk;
    }

    class Coat
    {
        public string Name, NameAr; public Color Fur, Stripe, Light, Outline;
        public Coat(string n, string ar, string fur, string stripe, string light, string outline)
        {
            Name = n; NameAr = ar; Fur = ColorTranslator.FromHtml(fur); Stripe = ColorTranslator.FromHtml(stripe);
            Light = ColorTranslator.FromHtml(light); Outline = ColorTranslator.FromHtml(outline);
        }
    }

    class Board
    {
        public string Name; public Color Case, Under, Cap, Accent, Pad;
        public Board(string n, string c, string u, string k, string a, string p)
        {
            Name = n; Case = ColorTranslator.FromHtml(c); Under = ColorTranslator.FromHtml(u);
            Cap = ColorTranslator.FromHtml(k); Accent = ColorTranslator.FromHtml(a); Pad = ColorTranslator.FromHtml(p);
        }
    }

    // All of the cat's state + drawing. No Windows-only calls in here, so it can be rendered anywhere.
    class Cat
    {
        public const float BW = 370, BH = 292, OX = 40;
        const float KX = 28, KY = 208, U = 13, RH = 13, KW = 195, KH = 65;
        const float CX = KX + KW / 2f;
        const float MX0 = 279, MY0 = 247;
        const float HY = 100;

        public static readonly string[] SpeciesEn = new string[] { "Cat", "Lizard", "Crocodile" };
        public static readonly string[] SpeciesAr = new string[] { "قطة", "سحلية", "تمساح" };
        public static readonly Coat[] CatCoats = new Coat[] {
            new Coat("Meshmesh (orange)", "مشمش (برتقالي)", "#F6A545", "#DE7F26", "#FFE7C2", "#40302E"),
            new Coat("Cream", "كريمي", "#F5DFB8", "#E0BC88", "#FFF6E4", "#40302E"),
            new Coat("Gray", "رمادي", "#A9AEB8", "#858B97", "#E4E7EC", "#33343C"),
            new Coat("Black", "أسود", "#3F404C", "#2C2D37", "#5E6070", "#17171C"),
            new Coat("White", "أبيض", "#FBFAF7", "#E6E1D8", "#FFFFFF", "#40302E"),
            new Coat("Brown", "بني", "#A97C5B", "#84593C", "#E6CDB5", "#3A2820"),
            new Coat("Blue", "أزرق", "#8FA3BF", "#6F84A3", "#D5DEEA", "#2E3644"),
            new Coat("Pink", "وردي", "#F7B4C6", "#EE8FA9", "#FFE3EA", "#4A2F38"),
            new Coat("Mint", "نعناعي", "#A8DCC4", "#7FC4A6", "#E0F5EB", "#2C4038"),
            new Coat("Lavender", "بنفسجي", "#BDB1E6", "#9D8ED6", "#E7E1F8", "#332E4A")
        };
        public static readonly Coat[] LizardCoats = new Coat[] {
            new Coat("Green", "أخضر", "#9AD46F", "#6DB04A", "#E9F8D2", "#2F3B27"),
            new Coat("Leopard gecko", "أصفر منقّط", "#F7D46A", "#8A6440", "#FFF4CF", "#3E3022"),
            new Coat("Turquoise", "تركواز", "#7CD3D0", "#4CA9A6", "#DDF5F3", "#24393B"),
            new Coat("Blue", "أزرق", "#8DB4F0", "#5F8BD6", "#E1ECFC", "#27324A"),
            new Coat("Purple", "بنفسجي", "#C3A6EC", "#9A7AD5", "#EFE6FB", "#352C47"),
            new Coat("Pink", "وردي", "#F6AFC4", "#E584A2", "#FFE6EE", "#4A2F38")
        };
        public static readonly Coat[] CrocCoats = new Coat[] {
            new Coat("Green", "أخضر", "#71B35B", "#4D8B3E", "#E3EFB8", "#253322"),
            new Coat("Olive", "زيتوني", "#9AAA5A", "#72803C", "#EEF0C6", "#30341F"),
            new Coat("Swamp", "غامق", "#557F55", "#3B5E3D", "#D6E3B5", "#1C281D"),
            new Coat("Teal", "أزرق مخضر", "#5FAFA0", "#3F877A", "#D9F0E6", "#1F3530"),
            new Coat("Pink", "وردي", "#F2A7BD", "#D97F9C", "#FFE5EC", "#4A2F38")
        };
        public static readonly Coat[][] AllCoats = new Coat[][] { CatCoats, LizardCoats, CrocCoats };
        public static readonly Coat[] Coats = CatCoats;
        public Coat[] CurrentCoats { get { return AllCoats[Species % AllCoats.Length]; } }
        public int Species;

        public static readonly Board[] Boards = new Board[] {
            new Board("Cream", "#FFF3DC", "#E0C49A", "#FFFFFF", "#FF8A5C", "#FBE3BE"),
            new Board("Dark", "#2A2C3A", "#1A1B25", "#44475E", "#FFC53D", "#3A3D52"),
            new Board("Light", "#E6E8EF", "#BFC4D2", "#FFFFFF", "#FF8A3D", "#CDD2DE"),
            new Board("Pink", "#F4B6C9", "#D98BA4", "#FFE8EF", "#FF5E8A", "#F9D3DE"),
            new Board("Mint", "#9AD6BF", "#6CB498", "#E8F9F1", "#2FA37A", "#C4EBDB")
        };

        public int CoatIndex, BoardIndex;
        public bool ShowMouth = true, ShowMuzzle = true;
        public bool AngerOn = true; public float Heat; float mad; double lastKeyT = -10;
        public bool Privacy;

        public List<Key> Keys = new List<Key>();
        Dictionary<int, int> vkToKey = new Dictionary<int, int>();
        Dictionary<int, string> vkAlias = new Dictionary<int, string>();
        int homeL, homeR;

        // animation state
        public double Time;
        public double LastInput;
        public PointF Gaze, GazeTarget;          // -1..1
        public PointF MouseOff, MouseOffTarget;  // -1..1 on the pad
        public bool RightOnMouse = true;
        PointF pawL, pawR; float liftL = 1, liftR = 0;
        int lastKeyL = -1, lastKeyR = -1; double lastPressL = -10, lastPressR = -10;
        public bool BtnL, BtnR, BtnM; float glowBL, glowBR, glowBM;
        float wheelPhase, wheelGlow;
        float bob; double nextBlink = 2.5; float blink;
        public bool Petting; float pet;
        float sleep;
        Random rng = new Random();
        Font labelFont;
        StringFormat centered;

        public Cat()
        {
            BuildKeys();
            pawL = KeyPaw(Keys[homeL]); pawR = MousePaw();
            centered = new StringFormat();
            centered.Alignment = StringAlignment.Center; centered.LineAlignment = StringAlignment.Center;
            centered.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
        }

        // ---------- keyboard layout ----------
        void AddRow(int row, object[] spec)
        {
            float x = 0;
            for (int i = 0; i < spec.Length; i += 3)
            {
                Key k = new Key();
                k.Vk = (int)spec[i]; k.Label = (string)spec[i + 1]; k.W = Convert.ToSingle(spec[i + 2], CultureInfo.InvariantCulture);
                k.X = x; k.Y = row; k.Shown = k.Label;
                k.Layout = k.Label.Length == 1 && k.W == 1f;
                float c = x + k.W / 2f;
                k.Left = c < 6.9f || k.Vk == 0x20;
                vkToKey[k.Vk] = Keys.Count;
                Keys.Add(k);
                x += k.W;
            }
        }

        void Alias(int vk, int targetVk, string label) { vkToKey[vk] = vkToKey[targetVk]; vkAlias[vk] = label; }

        void BuildKeys()
        {
            AddRow(0, new object[] { 0x1B, "Esc", 1, 0x31, "1", 1, 0x32, "2", 1, 0x33, "3", 1, 0x34, "4", 1, 0x35, "5", 1, 0x36, "6", 1,
                0x37, "7", 1, 0x38, "8", 1, 0x39, "9", 1, 0x30, "0", 1, 0xBD, "-", 1, 0xBB, "=", 1, 0x08, "Back", 2 });
            AddRow(1, new object[] { 0x09, "Tab", 1.5, 0x51, "Q", 1, 0x57, "W", 1, 0x45, "E", 1, 0x52, "R", 1, 0x54, "T", 1, 0x59, "Y", 1,
                0x55, "U", 1, 0x49, "I", 1, 0x4F, "O", 1, 0x50, "P", 1, 0xDB, "[", 1, 0xDD, "]", 1, 0xDC, "\\", 1.5 });
            AddRow(2, new object[] { 0x14, "Caps", 1.75, 0x41, "A", 1, 0x53, "S", 1, 0x44, "D", 1, 0x46, "F", 1, 0x47, "G", 1, 0x48, "H", 1,
                0x4A, "J", 1, 0x4B, "K", 1, 0x4C, "L", 1, 0xBA, ";", 1, 0xDE, "'", 1, 0x0D, "Enter", 2.25 });
            AddRow(3, new object[] { 0xA0, "Shift", 2.25, 0x5A, "Z", 1, 0x58, "X", 1, 0x43, "C", 1, 0x56, "V", 1, 0x42, "B", 1, 0x4E, "N", 1,
                0x4D, "M", 1, 0xBC, ",", 1, 0xBE, ".", 1, 0xBF, "/", 1, 0xA1, "Shift", 2.75 });
            AddRow(4, new object[] { 0xA2, "Ctrl", 1.5, 0x5B, "Win", 1.25, 0xA4, "Alt", 1.25, 0x20, "Space", 6, 0xA5, "Alt", 1.25,
                0x25, "<", 1.25, 0x28, "v", 1.25, 0x27, ">", 1.25 });
            homeL = vkToKey[0x46]; homeR = vkToKey[0x4A];

            Alias(0xC0, 0x1B, "`"); Alias(0x26, 0x28, "^"); Alias(0xA3, 0xA5, "Ctrl"); Alias(0x5C, 0x5B, "Win"); Alias(0x5D, 0xA5, "Menu");
            int[] top = new int[] { 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x30, 0xBD, 0xBB };
            for (int i = 0; i < 12; i++) Alias(0x70 + i, top[i], "F" + (i + 1));
            Alias(0x2D, 0x08, "Ins"); Alias(0x2E, 0x08, "Del"); Alias(0x24, 0x08, "Home"); Alias(0x23, 0x08, "End");
            Alias(0x21, 0x08, "PgUp"); Alias(0x22, 0x08, "PgDn"); Alias(0x2C, 0x08, "PrtSc"); Alias(0x90, 0x08, "Num");
            Alias(0x91, 0x08, "ScrLk"); Alias(0x13, 0x08, "Pause");
            for (int i = 0; i < 10; i++) Alias(0x60 + i, 0x0D, i.ToString());
            Alias(0x6A, 0x0D, "*"); Alias(0x6B, 0x0D, "+"); Alias(0x6D, 0x0D, "-"); Alias(0x6E, 0x0D, "."); Alias(0x6F, 0x0D, "/");
        }

        RectangleF KeyRect(Key k)
        {
            return new RectangleF(KX + k.X * U + 1, KY + k.Y * RH + 1, k.W * U - 2, RH - 2);
        }
        PointF KeyPaw(Key k)
        {
            RectangleF r = KeyRect(k);
            return new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f - 12f);
        }
        PointF MouseCenter() { return new PointF(MX0 + MouseOff.X * 12f, MY0 + MouseOff.Y * 8f); }
        PointF MousePaw() { PointF m = MouseCenter(); return new PointF(m.X - 1, m.Y - 9); }

        // ---------- input events (called by the host) ----------
        public bool Knows(int vk) { return vkToKey.ContainsKey(vk); }

        public void KeyDown(int vk, string layoutLabel)
        {
            int idx; if (!vkToKey.TryGetValue(vk, out idx)) return;
            LastInput = Time;
            Key k = Keys[idx];
            bob = 1f;
            Heat = Math.Min(1.3f, Heat + 0.07f); lastKeyT = Time;
            if (Privacy) { k = Keys[k.Left ? homeL : homeR]; idx = k.Left ? homeL : homeR; }
            else
            {
                string a;
                if (vkAlias.TryGetValue(vk, out a)) k.Shown = a;
                else if (k.Layout && layoutLabel != null) k.Shown = layoutLabel;
                else k.Shown = k.Label;
                k.Held = true; k.Glow = 1f;
            }
            if (k.Left) { lastKeyL = idx; lastPressL = Time; }
            else { lastKeyR = idx; lastPressR = Time; RightOnMouse = false; }
        }

        public void KeyUp(int vk)
        {
            int idx; if (!vkToKey.TryGetValue(vk, out idx)) return;
            Keys[idx].Held = false;
        }

        public void MouseActivity() { LastInput = Time; RightOnMouse = true; }
        public void Wheel(int dir) { wheelPhase += dir * 0.5f; wheelGlow = 1f; MouseActivity(); }
        public bool Asleep { get { return sleep > 0.5f; } }
        public bool Busy { get { return Time - LastInput < 2.5 || Petting || pet > 0.02f || mad > 0.02f; } }

        public bool HitHead(float x, float y)
        {
            float dx = (x - OX - CX) / 86f, dy = (y - HY) / 70f;
            return dx * dx + dy * dy <= 1f;
        }

        // ---------- simulation ----------
        static float Ease(float cur, float target, float rate, float dt)
        {
            float t = 1f - (float)Math.Exp(-rate * dt);
            return cur + (target - cur) * t;
        }

        public void Update(float dt)
        {
            if (dt > 0.1f) dt = 0.1f;
            Time += dt;
            Gaze = new PointF(Ease(Gaze.X, GazeTarget.X, 14, dt), Ease(Gaze.Y, GazeTarget.Y, 14, dt));
            MouseOff = new PointF(Ease(MouseOff.X, MouseOffTarget.X, 16, dt), Ease(MouseOff.Y, MouseOffTarget.Y, 16, dt));

            bool idleLong = Time - LastInput > 60 && !Petting;
            sleep = Ease(sleep, idleLong ? 1f : 0f, idleLong ? 1.5f : 12f, dt);
            pet = Ease(pet, Petting ? 1f : 0f, 10, dt);
            bob = Ease(bob, 0f, 12, dt);
            // fast, sustained typing heats the cat up; it cools down as soon as typing stops
            Heat = Math.Max(0f, Heat - (Time - lastKeyT > 0.7 ? 1.6f : 0.25f) * dt);
            float madT = AngerOn ? Math.Max(0f, Math.Min(1f, (Heat - 0.55f) / 0.4f)) : 0f;
            mad = Ease(mad, madT, madT > mad ? 5f : 7f, dt);

            // left paw
            bool heldL = lastKeyL >= 0 && Keys[lastKeyL].Held;
            if (Privacy) heldL = Time - lastPressL < 0.09;
            PointF tL = (lastKeyL >= 0 && Time - lastPressL < 1.2) ? KeyPaw(Keys[lastKeyL]) : KeyPaw(Keys[homeL]);
            pawL = new PointF(Ease(pawL.X, tL.X, 38, dt), Ease(pawL.Y, tL.Y, 38, dt));
            liftL = Ease(liftL, heldL ? 0f : 1f, heldL ? 60 : 16, dt);

            // right paw
            bool heldR = lastKeyR >= 0 && Keys[lastKeyR].Held;
            if (Privacy) heldR = Time - lastPressR < 0.09;
            PointF tR;
            if (RightOnMouse) tR = MousePaw();
            else tR = (lastKeyR >= 0 && Time - lastPressR < 1.2) ? KeyPaw(Keys[lastKeyR]) : KeyPaw(Keys[homeR]);
            float rr = RightOnMouse ? 26 : 38;
            pawR = new PointF(Ease(pawR.X, tR.X, rr, dt), Ease(pawR.Y, tR.Y, rr, dt));
            float liftTarget = RightOnMouse ? 0f : (heldR ? 0f : 1f);
            liftR = Ease(liftR, liftTarget, liftTarget == 0f ? 60 : 16, dt);

            for (int i = 0; i < Keys.Count; i++)
            {
                Key k = Keys[i];
                if (k.Held) k.Glow = 1f; else if (k.Glow > 0) { k.Glow -= dt * 5f; if (k.Glow < 0) k.Glow = 0; }
            }
            glowBL = BtnL ? 1f : Math.Max(0, glowBL - dt * 6f);
            glowBR = BtnR ? 1f : Math.Max(0, glowBR - dt * 6f);
            glowBM = BtnM ? 1f : Math.Max(0, glowBM - dt * 6f);
            wheelGlow = Math.Max(0, wheelGlow - dt * 3f);

            if (Time > nextBlink) { blink = 1f; nextBlink = Time + 2.5 + rng.NextDouble() * 4.0; }
            if (blink > 0) blink = Math.Max(0, blink - dt * 7f);
        }

        // ---------- drawing ----------
        static Color Mix(Color a, Color b, float t)
        {
            if (t < 0) t = 0; if (t > 1) t = 1;
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        static float Lum(Color c) { return (0.299f * c.R + 0.587f * c.G + 0.114f * c.B) / 255f; }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        static void FillRound(Graphics g, Color c, RectangleF r, float rad)
        {
            using (GraphicsPath p = Round(r, rad)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }
        static Pen RoundPen(Color c, float w)
        {
            Pen p = new Pen(c, w); p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round; return p;
        }
        static void Ellipse(Graphics g, Color fill, Color line, float lw, float cx, float cy, float rx, float ry)
        {
            using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, cx - rx, cy - ry, rx * 2, ry * 2);
            if (lw > 0) using (Pen p = new Pen(line, lw)) g.DrawEllipse(p, cx - rx, cy - ry, rx * 2, ry * 2);
        }

        public void Draw(Graphics g, float scale)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            GraphicsState gs = g.Save();
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(OX, 0);

            Coat coat = CurrentCoats[CoatIndex % CurrentCoats.Length];
            Board kb = Boards[BoardIndex % Boards.Length];
            Color ol = coat.Outline;
            float t = (float)Time;
            float breathe = (float)Math.Sin(t * (1.6f - 0.7f * sleep)) * (1.2f + sleep);

            // soft ground shadow
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(34, 0, 0, 0)))
            {
                g.FillEllipse(sh, Species == 0 ? 10 : -24, 273, Species == 0 ? 312 : 346, 16);
                g.FillEllipse(sh, 34, 276, 262, 10);
            }

            // tail
            float wag = (float)Math.Sin(t * (2.2f + pet * 5f + mad * 9f)) * (7f + pet * 5f + mad * 3f) * (1f - 0.8f * sleep);
            DrawTail(g, coat, wag);

            // body
            Ellipse(g, coat.Fur, ol, 3, CX, 192 - breathe * 0.4f, 60 + breathe * 0.5f, 54);
            Ellipse(g, coat.Light, ol, 0, CX, 198, 33, 38);
            if (Species == 2)
                using (Pen p = RoundPen(Color.FromArgb(70, ol), 1.6f))
                    for (int i = 0; i < 4; i++) { float y = 176 + i * 11; float w = (float)Math.Sqrt(Math.Max(0, 1 - Math.Pow((y - 198) / 38.0, 2))) * 30; g.DrawLine(p, CX - w, y, CX + w, y); }
            if (Species == 1)
                using (SolidBrush b = new SolidBrush(coat.Stripe))
                {
                    g.FillEllipse(b, CX - 52, 168, 8, 8); g.FillEllipse(b, CX + 44, 172, 7, 7); g.FillEllipse(b, CX + 38, 158, 5, 5);
                }

            // mouse pad
            FillRound(g, Mix(kb.Pad, Color.Black, 0.25f), new RectangleF(242, 217, 76, 64), 14);
            FillRound(g, kb.Pad, new RectangleF(242, 213, 76, 64), 14);

            DrawKeyboard(g, kb);
            DrawMouse(g, kb);

            // head
            float hx = Gaze.X * 3.5f * (1 - sleep), hy = Gaze.Y * 2.2f * (1 - sleep) + bob * 1.6f + sleep * 5f + pet * 2f + breathe * 0.5f;
            GraphicsState hs = g.Save();
            g.TranslateTransform(hx + (float)Math.Sin(t * 55f) * 1.3f * mad, hy);
            if (pet > 0.01f) { g.TranslateTransform(CX, 160); g.RotateTransform((float)Math.Sin(t * 9f) * 1.6f * pet); g.TranslateTransform(-CX, -160); }
            DrawHead(g, coat, t);
            g.Restore(hs);

            // arms (on top of everything)
            PointF sL = new PointF(CX - 38, 186), sR = new PointF(CX + 38, 186);
            DrawArm(g, coat, sL, new PointF(pawL.X, pawL.Y - liftL * 7f), -1);
            DrawArm(g, coat, sR, new PointF(pawR.X, pawR.Y - liftR * 7f), 1);

            // sleeping Zs
            if (sleep > 0.05f)
            {
                using (Font zf = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel))
                    for (int i = 0; i < 3; i++)
                    {
                        float ph = (t * 0.35f + i / 3f) % 1f;
                        int a = (int)(255 * sleep * (float)Math.Sin(ph * Math.PI));
                        if (a < 4) continue;
                        float zx = CX + 64 + ph * 30 + (float)Math.Sin(ph * 6f) * 4, zy = 62 - ph * 50;
                        GraphicsState zs = g.Save();
                        g.TranslateTransform(zx, zy); g.ScaleTransform(0.6f + ph * 0.7f, 0.6f + ph * 0.7f);
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(a, 120, 150, 230))) g.DrawString("Z", zf, b, 0, 0, centered);
                        g.Restore(zs);
                    }
            }
            // petting hearts
            if (pet > 0.05f)
            {
                for (int i = 0; i < 3; i++)
                {
                    float ph = (t * 0.7f + i / 3f) % 1f;
                    int a = (int)(255 * pet * (float)Math.Sin(ph * Math.PI));
                    if (a < 4) continue;
                    float x = CX - 46 + i * 46 + (float)Math.Sin(ph * 7f + i) * 5, y = 32 - ph * 22;
                    DrawHeart(g, x, y, 5.5f + ph * 2.5f, Color.FromArgb(a, 255, 94, 138));
                }
            }
            g.Restore(gs);
        }

        static void DrawHeart(Graphics g, float x, float y, float s, Color c)
        {
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddBezier(x, y + s, x - s * 1.6f, y - s * 0.2f, x - s * 0.8f, y - s * 1.3f, x, y - s * 0.45f);
                p.AddBezier(x, y - s * 0.45f, x + s * 0.8f, y - s * 1.3f, x + s * 1.6f, y - s * 0.2f, x, y + s);
                p.CloseFigure();
                using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
            }
        }

        void DrawArm(Graphics g, Coat coat, PointF s, PointF p, int side)
        {
            PointF m = new PointF((s.X + p.X) / 2f + side * 3f, (s.Y + p.Y) / 2f - 4f);
            PointF[] pts = new PointF[] { s, m, p };
            using (Pen o = RoundPen(coat.Outline, 24)) g.DrawCurve(o, pts, 0.5f);
            using (Pen f = RoundPen(coat.Fur, 18)) g.DrawCurve(f, pts, 0.5f);
            Ellipse(g, coat.Fur, coat.Outline, 0, s.X, s.Y, 13f, 13f);
            if (Species == 1)
            {
                // gecko toe pads
                for (int i = -1; i <= 1; i++) Ellipse(g, coat.Light, coat.Outline, 1.6f, p.X + i * 6.5f, p.Y + 7.5f - Math.Abs(i) * 2f, 3.6f, 3.4f);
            }
            else if (Species == 2)
            {
                // little claws
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 250, 246, 230)))
                using (Pen o = new Pen(coat.Outline, 1.2f))
                    for (int i = -1; i <= 1; i++)
                    {
                        float x = p.X + i * 5.5f, y = p.Y + 8;
                        PointF[] c = new PointF[] { new PointF(x - 2.2f, y), new PointF(x + 2.2f, y), new PointF(x, y + 4.5f) };
                        g.FillPolygon(b, c); g.DrawPolygon(o, c);
                    }
            }
            else
                using (Pen toe = RoundPen(Color.FromArgb(150, coat.Outline), 1.6f))
                {
                    g.DrawLine(toe, p.X - 3, p.Y + 4, p.X - 3, p.Y + 8);
                    g.DrawLine(toe, p.X + 3, p.Y + 4, p.X + 3, p.Y + 8);
                }
        }

        // Fills several ellipses as one shape with a single outline around the union.
        static void Union(Graphics g, Color fill, Color ol, float lw, float[] e)
        {
            if (lw > 0)
                using (Pen p = new Pen(ol, lw * 2))
                    for (int i = 0; i < e.Length; i += 4) g.DrawEllipse(p, e[i] - e[i + 2], e[i + 1] - e[i + 3], e[i + 2] * 2, e[i + 3] * 2);
            using (GraphicsPath gp = new GraphicsPath(FillMode.Winding))
            {
                for (int i = 0; i < e.Length; i += 4) gp.AddEllipse(e[i] - e[i + 2], e[i + 1] - e[i + 3], e[i + 2] * 2, e[i + 3] * 2);
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, gp);
            }
        }

        static void TaperTail(Graphics g, PointF[] bz, float r0, float r1, Color fill, Color ol, float lw, int n)
        {
            PointF[] pts = new PointF[n]; float[] rad = new float[n];
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)(n - 1), v = 1 - u;
                pts[i] = new PointF(v * v * v * bz[0].X + 3 * v * v * u * bz[1].X + 3 * v * u * u * bz[2].X + u * u * u * bz[3].X,
                                    v * v * v * bz[0].Y + 3 * v * v * u * bz[1].Y + 3 * v * u * u * bz[2].Y + u * u * u * bz[3].Y);
                rad[i] = r0 + (r1 - r0) * u;
            }
            using (SolidBrush b = new SolidBrush(ol)) for (int i = 0; i < n; i++) g.FillEllipse(b, pts[i].X - rad[i] - lw, pts[i].Y - rad[i] - lw, (rad[i] + lw) * 2, (rad[i] + lw) * 2);
            using (SolidBrush b = new SolidBrush(fill)) for (int i = 0; i < n; i++) g.FillEllipse(b, pts[i].X - rad[i], pts[i].Y - rad[i], rad[i] * 2, rad[i] * 2);
        }

        static PointF Bez(PointF[] bz, float u)
        {
            float v = 1 - u;
            return new PointF(v * v * v * bz[0].X + 3 * v * v * u * bz[1].X + 3 * v * u * u * bz[2].X + u * u * u * bz[3].X,
                              v * v * v * bz[0].Y + 3 * v * v * u * bz[1].Y + 3 * v * u * u * bz[2].Y + u * u * u * bz[3].Y);
        }

        void DrawTail(Graphics g, Coat coat, float wag)
        {
            Color ol = coat.Outline;
            if (Species == 1)
            {
                PointF[] bz = new PointF[] { new PointF(CX - 44, 214), new PointF(CX - 118, 252), new PointF(CX - 150 + wag * 0.5f, 196), new PointF(CX - 112 + wag, 178) };
                TaperTail(g, bz, 13, 3.5f, coat.Fur, ol, 3, 46);
                using (SolidBrush b = new SolidBrush(coat.Stripe))
                    for (int i = 1; i <= 4; i++)
                    {
                        PointF q = Bez(bz, 0.16f + i * 0.15f); float r = 4.2f - i * 0.6f;
                        g.FillEllipse(b, q.X - r, q.Y - r, r * 2, r * 2);
                    }
            }
            else if (Species == 2)
            {
                PointF[] bz = new PointF[] { new PointF(CX - 40, 222), new PointF(CX - 100, 262), new PointF(CX - 136, 250), new PointF(CX - 156 + wag * 0.4f, 226 + wag * 0.3f) };
                // spikes along the top
                using (SolidBrush b = new SolidBrush(coat.Stripe))
                using (Pen o = new Pen(ol, 2.6f))
                    for (int i = 1; i <= 5; i++)
                    {
                        float u = 0.18f + i * 0.13f;
                        PointF q = Bez(bz, u), q2 = Bez(bz, u + 0.02f);
                        float dx = q2.X - q.X, dy = q2.Y - q.Y, len = (float)Math.Sqrt(dx * dx + dy * dy); dx /= len; dy /= len;
                        float nx = dy, ny = -dx; if (ny > 0) { nx = -nx; ny = -ny; }
                        float r = 18 - 13 * u, h = 9.5f - 5f * u, w = 5.5f - 2.5f * u;
                        PointF[] tri = new PointF[] { new PointF(q.X + nx * (r - 2) - dx * w, q.Y + ny * (r - 2) - dy * w), new PointF(q.X + nx * (r + h), q.Y + ny * (r + h)), new PointF(q.X + nx * (r - 2) + dx * w, q.Y + ny * (r - 2) + dy * w) };
                        g.FillPolygon(b, tri); g.DrawPolygon(o, tri);
                    }
                TaperTail(g, bz, 18, 5, coat.Fur, ol, 3, 50);
            }
            else
            {
                PointF[] tail = new PointF[] { new PointF(CX - 46, 196), new PointF(CX - 98, 208), new PointF(CX - 106 + wag * 0.4f, 164), new PointF(CX - 84 + wag, 148) };
                using (Pen p = RoundPen(ol, 18)) g.DrawBezier(p, tail[0], tail[1], tail[2], tail[3]);
                using (Pen p = RoundPen(coat.Fur, 12)) g.DrawBezier(p, tail[0], tail[1], tail[2], tail[3]);
                using (Pen p = RoundPen(coat.Stripe, 12)) g.DrawLine(p, tail[3].X, tail[3].Y, tail[3].X + 0.01f, tail[3].Y + 0.01f);
            }
        }

        void DrawHead(Graphics g, Coat coat, float t)
        {
            Color ol = coat.Outline;
            Color pink = Color.FromArgb(255, 255, 166, 178);
            Color hot = Color.FromArgb(255, 255, 70, 50);
            Color skin = Mix(coat.Fur, hot, 0.24f * mad);
                        Color eyeC = Lum(coat.Fur) < 0.35f ? Color.FromArgb(255, 250, 248, 240) : Color.FromArgb(255, 44, 34, 40);
            Color shine = Lum(coat.Fur) < 0.35f ? Color.FromArgb(255, 60, 60, 76) : Color.White;
            Color lineC = Lum(coat.Fur) < 0.35f ? eyeC : ol;
            float eyeY, eyeDX, erx, ery, blushY, blushDX, markX, markY;
            float[] shape;

            if (Species == 1)
            {
                // ---- lizard ----
                // crest along the top of the head
                using (SolidBrush b = new SolidBrush(coat.Stripe))
                using (Pen o = RoundPen(ol, 2.6f))
                    for (int i = 0; i < 5; i++)
                    {
                        float ang = (232 + i * 19) * (float)Math.PI / 180f;
                        float bx = CX + (float)Math.Cos(ang) * 70, by = 98 + (float)Math.Sin(ang) * 60;
                        float nx = (float)Math.Cos(ang), ny = (float)Math.Sin(ang), tx = -ny, ty = nx;
                        float h = i == 2 ? 20 : (i == 1 || i == 3 ? 17 : 13);
                        PointF[] sp = new PointF[] { new PointF(bx - tx * 9 - nx * 4, by - ty * 9 - ny * 4), new PointF(bx + nx * h, by + ny * h), new PointF(bx + tx * 9 - nx * 4, by + ty * 9 - ny * 4) };
                        g.FillPolygon(b, sp); g.DrawPolygon(o, sp);
                    }
                shape = new float[] { CX, 98, 76, 62, CX, 124, 60, 34 };
                Union(g, skin, ol, 3, shape);
                using (SolidBrush b = new SolidBrush(coat.Stripe))
                {
                    g.FillEllipse(b, CX - 10, 48, 8, 8); g.FillEllipse(b, CX + 4, 44, 6, 6); g.FillEllipse(b, CX + 4, 58, 5, 5);
                    g.FillEllipse(b, CX - 68, 84, 7, 7); g.FillEllipse(b, CX + 60, 78, 8, 8); g.FillEllipse(b, CX + 64, 94, 5, 5);
                }
                eyeY = 94; eyeDX = 40; erx = 15f; ery = 17f; blushY = 122; blushDX = 52; markX = CX + 50; markY = 58;
            }
            else if (Species == 2)
            {
                // ---- crocodile ----
                // long snout pointing at you, eyes on top bumps, nostrils at the tip
                float[] skull = new float[] { CX, 82, 76, 44, CX - 40, 52, 27, 26, CX + 40, 52, 27, 26 };
                Union(g, skin, ol, 3, skull);
                RectangleF snout = new RectangleF(CX - 56, 70, 112, 98);
                using (GraphicsPath sp = Round(snout, 44))
                {
                    using (Pen o = new Pen(ol, 6)) g.DrawPath(o, sp);
                    Union(g, skin, ol, 0, skull);
                    using (SolidBrush b = new SolidBrush(skin)) g.FillPath(b, sp);
                    // lighter lower jaw under the grin
                    Region old = g.Clip; g.SetClip(sp, CombineMode.Intersect);
                    using (SolidBrush b = new SolidBrush(coat.Light)) g.FillEllipse(b, CX - 70, 146, 140, 60);
                    g.Clip = old;
                }
                // scutes on the brow and snout bumps
                using (SolidBrush b = new SolidBrush(coat.Stripe))
                {
                    g.FillEllipse(b, CX - 9, 40, 7, 9); g.FillEllipse(b, CX + 2, 40, 7, 9); g.FillEllipse(b, CX - 4, 52, 8, 9);
                    g.FillEllipse(b, CX - 30, 92, 8, 6); g.FillEllipse(b, CX + 22, 96, 7, 5); g.FillEllipse(b, CX - 6, 104, 6, 5);
                    g.FillEllipse(b, CX - 72, 74, 9, 7); g.FillEllipse(b, CX + 63, 74, 9, 7);
                }
                shape = skull;
                eyeY = 54; eyeDX = 40; erx = 12.5f; ery = 14; blushY = 92; blushDX = 64; markX = CX + 58; markY = 30;
            }
            else
            {
                // ---- cat ----
                for (int s = -1; s <= 1; s += 2)
                {
                    float tw = (s == 1 && sleep < 0.5f) ? (float)Math.Max(0, Math.Sin(t * 0.9f) - 0.97f) * 90f : 0f;
                    PointF[] ear = new PointF[] { new PointF(CX + s * 78, 76), new PointF(CX + s * (68 + tw + 6 * mad), 20 + 8 * mad), new PointF(CX + s * 28, 44) };
                    using (SolidBrush b = new SolidBrush(skin)) g.FillPolygon(b, ear);
                    using (Pen p = RoundPen(ol, 3.4f)) g.DrawPolygon(p, ear);
                    PointF[] inner = new PointF[] { new PointF(CX + s * 66, 62), new PointF(CX + s * (63 + tw + 4 * mad), 34 + 8 * mad), new PointF(CX + s * 44, 47) };
                    using (SolidBrush b = new SolidBrush(pink)) g.FillPolygon(b, inner);
                    using (Pen p = RoundPen(pink, 4)) g.DrawPolygon(p, inner);
                }
                Ellipse(g, skin, ol, 3, CX, HY, 86, 68);
                using (Pen p = RoundPen(coat.Stripe, 4.5f))
                {
                    g.DrawLine(p, CX - 11, 39, CX - 11, 45); g.DrawLine(p, CX, 37, CX, 47); g.DrawLine(p, CX + 11, 39, CX + 11, 45);
                }
                if (ShowMuzzle) Ellipse(g, coat.Light, ol, 0, CX, 127, 25, 15);
                eyeY = 110; eyeDX = 37; erx = 11; ery = 13; blushY = 125.5f; blushDX = 58; markX = CX + 44; markY = 62;
            }

            // blush
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)Math.Min(255, 120 + 100 * pet + 110 * mad), 255, 128 - (int)(50 * mad), 150 - (int)(70 * mad))))
            {
                g.FillEllipse(b, CX - blushDX - 12, blushY - 6.5f, 24, 13); g.FillEllipse(b, CX + blushDX - 12, blushY - 6.5f, 24, 13);
            }

            // eyes
            float closed = Math.Max(sleep, blink > 0.35f ? 1f : 0f);
            for (int s = -1; s <= 1; s += 2)
            {
                float ex = CX + s * eyeDX, ey = eyeY;
                if (pet > 0.5f)
                {
                    using (Pen p = RoundPen(eyeC, 3.6f)) g.DrawArc(p, ex - erx, ey - 6, erx * 2, 18, 200, 140);
                }
                else if (closed > 0.5f)
                {
                    using (Pen p = RoundPen(eyeC, 3.6f)) g.DrawArc(p, ex - erx, ey - 11, erx * 2, 16, 20, 140);
                }
                else
                {
                    float px = ex + Gaze.X * erx * 0.55f, py = ey + Gaze.Y * ery * 0.35f;
                    Ellipse(g, eyeC, ol, 0, px, py, erx, ery);
                    Ellipse(g, shine, ol, 0, px - erx * 0.31f + Gaze.X * 1.5f, py - ery * 0.38f + Gaze.Y * 1.5f, erx * 0.36f, ery * 0.34f);
                    Ellipse(g, shine, ol, 0, px + erx * 0.38f, py + ery * 0.43f, erx * 0.17f, erx * 0.17f);
                    if (mad > 0.02f)
                    {
                        float inX = px - s * (erx + 2.5f), outX = px + s * (erx + 2.5f);
                        float inY = py - (ery + 1) + (ery * 1.0f) * mad, outY = py - (ery + 1) + 3f * mad;
                        using (SolidBrush b = new SolidBrush(skin))
                            g.FillPolygon(b, new PointF[] { new PointF(outX, py - ery - 3), new PointF(inX, py - ery - 3), new PointF(inX, inY), new PointF(outX, outY) });
                        using (Pen p = RoundPen(Color.FromArgb((int)(255 * Math.Min(1f, mad * 1.5f)), eyeC), 4f))
                            g.DrawLine(p, outX + s * 2.5f, outY - 2.5f, inX - s * 1.5f, inY - 0.5f);
                    }
                }
            }

            // mouth
            Color noseC = Color.FromArgb(255, 244, 126, 148);
            if (Species == 1)
            {
                using (SolidBrush b = new SolidBrush(lineC)) { g.FillEllipse(b, CX - 11, 116, 4, 3.4f); g.FillEllipse(b, CX + 7, 116, 4, 3.4f); }
                float flick = (float)((Time % 4.5) / 4.5);
                bool tongue = mad < 0.5f && sleep < 0.5f && flick > 0.82f && flick < 0.94f;
                if (tongue)
                {
                    float tl = (float)Math.Sin((flick - 0.82f) / 0.12f * Math.PI) * 15f;
                    Color tc = Color.FromArgb(255, 238, 90, 120);
                    using (Pen p = RoundPen(tc, 4f)) g.DrawLine(p, CX, 134, CX, 134 + tl);
                    using (Pen p = RoundPen(tc, 3f)) { g.DrawLine(p, CX, 134 + tl, CX - 4, 138 + tl); g.DrawLine(p, CX, 134 + tl, CX + 4, 138 + tl); }
                }
                using (Pen p = RoundPen(lineC, 2.6f))
                {
                    if (mad > 0.5f) g.DrawArc(p, CX - 20, 134, 40, 16, 205, 130);
                    else g.DrawArc(p, CX - 38, 104, 76, 30, 25, 130);
                }
            }
            else if (Species == 2)
            {
                // nostrils at the tip of the snout
                for (int k = -1; k <= 1; k += 2)
                {
                    Ellipse(g, Mix(skin, coat.Stripe, 0.5f), ol, 0, CX + k * 12, 128, 7.5f, 5.5f);
                    Ellipse(g, ol, ol, 0, CX + k * 12, 128.5f, 2.6f, 1.8f);
                }
                // grin across the jaw with little teeth
                bool frown = mad > 0.5f;
                RectangleF ar = frown ? new RectangleF(CX - 40, 150, 80, 22) : new RectangleF(CX - 50, 124, 100, 30);
                float start = frown ? 200 : 20, sweep = 140;
                using (SolidBrush tb = new SolidBrush(Color.White))
                using (Pen tp = new Pen(ol, 1.5f))
                    for (int i = 0; i < 6; i++)
                    {
                        float ang = (start + sweep * (0.1f + i * 0.16f)) * (float)Math.PI / 180f;
                        float x = ar.X + ar.Width / 2 + (float)Math.Cos(ang) * ar.Width / 2, y = ar.Y + ar.Height / 2 + (float)Math.Sin(ang) * ar.Height / 2;
                        float dir = (i % 2 == 0) ? -1 : 1;
                        PointF[] tri = new PointF[] { new PointF(x - 3.4f, y), new PointF(x + 3.4f, y), new PointF(x, y + dir * 6.5f) };
                        g.FillPolygon(tb, tri); g.DrawPolygon(tp, tri);
                    }
                using (Pen p = RoundPen(ol, 2.8f)) g.DrawArc(p, ar, start, sweep);
            }
            else
            {
                if (ShowMouth) using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddPolygon(new PointF[] { new PointF(CX - 3.5f, 121), new PointF(CX + 3.5f, 121), new PointF(CX, 124.5f) });
                    using (SolidBrush b = new SolidBrush(noseC)) g.FillPath(b, p);
                    using (Pen pn = RoundPen(noseC, 2.4f)) g.DrawPath(pn, p);
                }
                if (ShowMouth) using (Pen p = RoundPen(lineC, 2.2f))
                {
                    if (mad > 0.5f) g.DrawArc(p, CX - 7, 125.5f, 14, 9, 205, 130);
                    else { g.DrawArc(p, CX - 8, 122, 8, 8, 10, 170); g.DrawArc(p, CX, 122, 8, 8, 0, 170); }
                }
                using (Pen p = RoundPen(Color.FromArgb(150, ol), 1.5f))
                    for (int s = -1; s <= 1; s += 2)
                    {
                        g.DrawLine(p, CX + s * 74, 113, CX + s * 98, 109);
                        g.DrawLine(p, CX + s * 74, 120, CX + s * 99, 122);
                    }
            }

            // cartoon anger mark
            if (mad > 0.03f)
            {
                float sc = (0.6f + 0.4f * mad) * (1f + 0.14f * (float)Math.Sin(t * 11f));
                GraphicsState ms = g.Save();
                g.TranslateTransform(markX, markY); g.ScaleTransform(sc, sc);
                using (Pen p = RoundPen(Color.FromArgb((int)(255 * Math.Min(1f, mad * 1.4f)), 235, 50, 60), 3.4f))
                    for (int q = 0; q < 4; q++)
                    {
                        float ang = 45 + q * 90;
                        float ox = (float)Math.Cos(ang * Math.PI / 180) * 10.5f, oy = (float)Math.Sin(ang * Math.PI / 180) * 10.5f;
                        g.DrawArc(p, ox - 6.5f, oy - 6.5f, 13, 13, ang + 180 - 48, 96);
                    }
                g.Restore(ms);
            }
        }

        void DrawKeyboard(Graphics g, Board kb)
        {
            RectangleF cs = new RectangleF(KX - 7, KY - 7, KW + 14, KH + 14);
            FillRound(g, kb.Under, new RectangleF(cs.X, cs.Y + 5, cs.Width, cs.Height), 10);
            FillRound(g, kb.Case, cs, 10);
            Color capShade = Mix(kb.Cap, Color.Black, 0.18f);
            for (int i = 0; i < Keys.Count; i++)
            {
                Key k = Keys[i]; if (k.Glow > 0) continue;
                RectangleF r = KeyRect(k);
                FillRound(g, capShade, new RectangleF(r.X, r.Y + 1.2f, r.Width, r.Height), 3f);
                FillRound(g, kb.Cap, new RectangleF(r.X, r.Y, r.Width, r.Height - 1.2f), 3f);
            }
            if (labelFont == null) labelFont = new Font("Segoe UI", 9f, FontStyle.Bold, GraphicsUnit.Pixel);
            Color ink = Lum(kb.Accent) > 0.6f ? Color.FromArgb(255, 40, 36, 30) : Color.White;
            for (int i = 0; i < Keys.Count; i++)
            {
                Key k = Keys[i]; if (k.Glow <= 0) continue;
                RectangleF r = KeyRect(k);
                float pop = 1f + 0.6f * k.Glow;
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                float w = r.Width * pop, h = r.Height * pop;
                if (k.W > 1.6f) { w = r.Width + 6 * k.Glow; h = r.Height * (1f + 0.35f * k.Glow); }
                RectangleF rr = new RectangleF(cx - w / 2f, cy - h / 2f + (k.Held ? 1.5f : 0), w, h);
                Color c = Mix(kb.Cap, kb.Accent, Math.Min(1f, k.Glow * 1.6f));
                FillRound(g, Mix(c, Color.Black, 0.25f), new RectangleF(rr.X, rr.Y + 2f, rr.Width, rr.Height), 4f);
                FillRound(g, c, rr, 4f);
                if (!Privacy && k.Shown != null && k.Shown.Length > 0)
                {
                    SizeF sz = g.MeasureString(k.Shown, labelFont);
                    float fit = Math.Min(1f, (rr.Width - 1f) / Math.Max(1f, sz.Width - 3f));
                    GraphicsState st = g.Save();
                    g.TranslateTransform(cx, rr.Y + rr.Height / 2f);
                    g.ScaleTransform(fit * 1.05f, fit * 1.05f);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * Math.Min(1f, k.Glow * 2f)), ink)))
                        g.DrawString(k.Shown, labelFont, b, 0, 0.5f, centered);
                    g.Restore(st);
                }
            }
        }

        void DrawMouse(Graphics g, Board kb)
        {
            PointF m = MouseCenter();
            RectangleF body = new RectangleF(m.X - 12, m.Y - 17, 24, 34);
            Color shell = Mix(kb.Cap, Color.White, 0.6f);
            Color line = Mix(kb.Under, Color.Black, 0.25f);
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(50, 0, 0, 0))) g.FillEllipse(sh, body.X - 1, body.Y + 5, 26, 34);
            using (GraphicsPath p = Round(body, 11.5f))
            {
                using (SolidBrush b = new SolidBrush(shell)) g.FillPath(b, p);
                Region old = g.Clip;
                g.SetClip(p, CombineMode.Intersect);
                float split = m.Y + 1;
                if (glowBL > 0) using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * glowBL), kb.Accent))) g.FillRectangle(b, body.X, split, 12, 30);
                if (glowBR > 0) using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * glowBR), kb.Accent))) g.FillRectangle(b, m.X, split, 12, 30);
                using (Pen pn = new Pen(line, 1.6f))
                {
                    g.DrawLine(pn, body.X, split, body.Right, split);
                    g.DrawLine(pn, m.X, split, m.X, body.Bottom);
                }
                g.Clip = old;
                using (Pen pn = new Pen(line, 2.2f)) g.DrawPath(pn, p);
            }
            // wheel
            RectangleF wr = new RectangleF(m.X - 2.8f, m.Y + 4, 5.6f, 9);
            Color wc = Mix(line, kb.Accent, Math.Max(wheelGlow, glowBM));
            FillRound(g, wc, wr, 2.8f);
            using (Pen pn = new Pen(Color.FromArgb(150, shell), 1.1f))
            {
                Region old = g.Clip;
                using (GraphicsPath wp = Round(wr, 2.8f)) g.SetClip(wp, CombineMode.Intersect);
                float off = ((wheelPhase % 1f) + 1f) % 1f * 4f;
                for (float y = wr.Y - 4 + off * 0.75f; y < wr.Bottom + 1; y += 3) g.DrawLine(pn, wr.X, y, wr.Right, y);
                g.Clip = old;
            }
        }
    }

    class CatForm : Form
    {
        Cat cat = new Cat();
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        Stopwatch sw = Stopwatch.StartNew();
        double lastT; int frame;
        bool[] down = new bool[256];
        Native.POINT lastCursor; float moveAcc;
        float dpiScale = 1f; float sizeFactor = 1.3f; int opacity = 100;
        bool locked; bool comboDown;
        IntPtr screenDC, memDC, dib, oldObj, bits; Bitmap surface; Graphics gfx; int sw_, sh_;
        NotifyIcon tray; ContextMenuStrip menu;
        ToolStripMenuItem miUpdate; string updateTag, updateUrl; bool updating, removing;
        ToolStripMenuItem miLock, miPrivacy, miStartup, miSize, miOpacity, miCoat, miBoard;
        bool mouseDown, dragging; Point downCursor, downLoc;
        IntPtr hook = IntPtr.Zero; Native.HookProc hookProc;
        string settingsPath;
        double lastTop;
        bool onTop = true, arabic = true, pinBottom, raised, zInit; double lastDesk;

        static readonly float[] Sizes = new float[] { 0.7f, 1.0f, 1.3f, 1.7f, 2.2f };
        static readonly string[] SizeNames = new string[] { "Mini", "Small", "Medium", "Large", "Huge" };
        static readonly string[] SizeNamesAr = new string[] { "صغير جدًا", "صغير", "متوسط", "كبير", "كبير جدًا" };
        static readonly string[] BoardNamesAr = new string[] { "كريمي", "غامق", "فاتح", "وردي", "نعناعي" };
        string T(string en, string ar) { return arabic ? ar : en; }

        public CatForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            Text = "Meshmesh";
            using (Graphics g = CreateGraphics()) dpiScale = g.DpiX / 96f;
            settingsPath = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Meshmesh"), "settings.ini");
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int px = int.MinValue, py = int.MinValue;
            LoadSettings(ref px, ref py);
            ApplySize();
            if (px == int.MinValue) { px = wa.Right - Width - 24; py = wa.Bottom - Height - 8; }
            Rectangle vs = SystemInformation.VirtualScreen;
            if (px < vs.Left - Width / 2 || px > vs.Right - 40 || py < vs.Top - 20 || py > vs.Bottom - 40) { px = wa.Right - Width - 24; py = wa.Bottom - Height - 8; }
            Location = new Point(px, py);

            BuildMenu();
            tray = new NotifyIcon(); tray.Text = "Meshmesh"; tray.Icon = MakeIcon(); tray.ContextMenuStrip = menu; tray.Visible = true;
            tray.DoubleClick += delegate { SetLocked(false); };

            MouseDown += OnDown; MouseMove += OnMove; MouseUp += OnUp;
            timer.Interval = 15; timer.Tick += delegate { Tick(); }; timer.Start();
            Native.GetCursorPos(out lastCursor);

            System.Windows.Forms.Timer upd = new System.Windows.Forms.Timer();
            upd.Interval = 8000;
            upd.Tick += delegate { upd.Interval = 6 * 3600 * 1000; CheckForUpdate(false); };
            upd.Start();

            hookProc = new Native.HookProc(HookCallback);
            try { hook = Native.SetWindowsHookEx(14, hookProc, Native.GetModuleHandle(null), 0); } catch { }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x80 | 0x8 | 0x08000000; // LAYERED | TOOLWINDOW | TOPMOST | NOACTIVATE
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Render(); ApplyZ(true); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0046 && pinBottom)
            {
                Native.WINDOWPOS wp = (Native.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(Native.WINDOWPOS));
                wp.hwndInsertAfter = new IntPtr(1); wp.flags &= ~0x0004u;
                Marshal.StructureToPtr(wp, m.LParam, false);
            }
            base.WndProc(ref m);
        }

        // Desktop mode: the cat lives under normal windows. When the desktop itself is in front
        // (for example after Win+D) it is lifted so it stays visible.
        void ApplyZ(bool force)
        {
            if (!IsHandleCreated) return;
            const uint F = 0x0001 | 0x0002 | 0x0010;
            if (onTop)
            {
                pinBottom = false; raised = false;
                Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, F);
                return;
            }
            IntPtr fg = Native.GetForegroundWindow();
            uint pid; Native.GetWindowPid(fg, out pid);
            if (!force && pid == (uint)Process.GetCurrentProcess().Id) return;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
            Native.GetClassName(fg, sb, 64);
            string cls = sb.ToString();
            bool desk = cls == "WorkerW" || cls == "Progman";
            if (!force && zInit && desk == raised) return;
            zInit = true; raised = desk; pinBottom = false;
            if (desk) Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, F);
            else
            {
                Native.SetWindowPos(Handle, new IntPtr(-2), 0, 0, 0, 0, F);
                Native.SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, F);
                pinBottom = true;
            }
        }

        float Scale_ { get { return dpiScale * sizeFactor; } }

        void ApplySize()
        {
            int w = (int)Math.Ceiling(Cat.BW * Scale_), h = (int)Math.Ceiling(Cat.BH * Scale_);
            Point keep = new Point(Right, Bottom);
            bool had = IsHandleCreated && Visible;
            Size = new Size(w, h);
            if (had) Location = new Point(keep.X - w, keep.Y - h);
            FreeSurface();
        }

        void EnsureSurface()
        {
            if (surface != null && sw_ == Width && sh_ == Height) return;
            FreeSurface();
            sw_ = Width; sh_ = Height;
            screenDC = Native.GetDC(IntPtr.Zero);
            memDC = Native.CreateCompatibleDC(screenDC);
            Native.BITMAPINFOHEADER bi = new Native.BITMAPINFOHEADER();
            bi.biSize = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            bi.biWidth = sw_; bi.biHeight = -sh_; bi.biPlanes = 1; bi.biBitCount = 32; bi.biCompression = 0;
            dib = Native.CreateDIBSection(screenDC, ref bi, 0, out bits, IntPtr.Zero, 0);
            oldObj = Native.SelectObject(memDC, dib);
            surface = new Bitmap(sw_, sh_, sw_ * 4, PixelFormat.Format32bppPArgb, bits);
            gfx = Graphics.FromImage(surface);
        }

        void FreeSurface()
        {
            if (gfx != null) { gfx.Dispose(); gfx = null; }
            if (surface != null) { surface.Dispose(); surface = null; }
            if (memDC != IntPtr.Zero) { Native.SelectObject(memDC, oldObj); Native.DeleteDC(memDC); memDC = IntPtr.Zero; }
            if (dib != IntPtr.Zero) { Native.DeleteObject(dib); dib = IntPtr.Zero; }
            if (screenDC != IntPtr.Zero) { Native.ReleaseDC(IntPtr.Zero, screenDC); screenDC = IntPtr.Zero; }
        }

        void Render()
        {
            if (!IsHandleCreated) return;
            EnsureSurface();
            gfx.ResetTransform();
            gfx.Clear(Color.Transparent);
            cat.Draw(gfx, Scale_);
            gfx.Flush();
            Native.SIZE size = new Native.SIZE(); size.W = sw_; size.H = sh_;
            Native.POINT src = new Native.POINT();
            Native.BLENDFUNCTION bf = new Native.BLENDFUNCTION();
            bf.BlendOp = 0; bf.BlendFlags = 0; bf.SourceConstantAlpha = (byte)(255 * opacity / 100); bf.AlphaFormat = 1;
            Native.UpdateLayeredWindow(Handle, screenDC, IntPtr.Zero, ref size, memDC, ref src, 0, ref bf, 2);
        }

        string LayoutLabel(int vk)
        {
            try
            {
                IntPtr fg = Native.GetForegroundWindow();
                uint th = Native.GetWindowThreadProcessId(fg, IntPtr.Zero);
                IntPtr hkl = Native.GetKeyboardLayout(th);
                uint ch = Native.MapVirtualKeyEx((uint)vk, 2, hkl) & 0x7FFF;
                if (ch > 32) return ((char)ch).ToString().ToUpperInvariant();
            }
            catch { }
            return null;
        }

        static bool IsDown(int vk) { return (Native.GetAsyncKeyState(vk) & 0x8000) != 0; }

        void Poll()
        {
            for (int vk = 8; vk < 255; vk++)
            {
                if (vk == 0x10 || vk == 0x11 || vk == 0x12) continue;
                if (!cat.Knows(vk)) continue;
                bool d = IsDown(vk);
                if (d == down[vk]) continue;
                down[vk] = d;
                if (d) cat.KeyDown(vk, LayoutLabel(vk)); else cat.KeyUp(vk);
            }
            bool combo = IsDown(0x11) && IsDown(0x12) && IsDown(0x4C);
            if (combo && !comboDown) SetLocked(!locked);
            comboDown = combo;

            bool l = IsDown(1), r = IsDown(2), m = IsDown(4);
            if (SystemInformation.MouseButtonsSwapped) { bool x = l; l = r; r = x; }
            if ((l && !cat.BtnL) || (r && !cat.BtnR) || (m && !cat.BtnM)) cat.MouseActivity();
            cat.BtnL = l; cat.BtnR = r; cat.BtnM = m;

            Native.POINT p; Native.GetCursorPos(out p);
            float moved = Math.Abs(p.X - lastCursor.X) + Math.Abs(p.Y - lastCursor.Y);
            if (moved > 0) { moveAcc += moved; if (moveAcc > 10) { cat.MouseActivity(); moveAcc = 0; } }
            else moveAcc = Math.Max(0, moveAcc - 0.5f);
            lastCursor = p;

            Rectangle vs = SystemInformation.VirtualScreen;
            float nx = (p.X - vs.Left) / (float)Math.Max(1, vs.Width) * 2f - 1f;
            float ny = (p.Y - vs.Top) / (float)Math.Max(1, vs.Height) * 2f - 1f;
            cat.MouseOffTarget = new PointF(Clamp(nx), Clamp(ny));

            float s = Scale_;
            float hx = Left + (125.5f + Cat.OX) * s, hy = Top + 100f * s;
            float dx = p.X - hx, dy = p.Y - hy;
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
            if (dist < 1f) cat.GazeTarget = new PointF(0, 0);
            else
            {
                float amt = Math.Min(1f, dist / (220f * s));
                cat.GazeTarget = new PointF(dx / dist * amt, dy / dist * amt);
            }
        }
        static float Clamp(float v) { return v < -1 ? -1 : (v > 1 ? 1 : v); }

        void Tick()
        {
            double now = sw.Elapsed.TotalSeconds;
            float dt = (float)(now - lastT); lastT = now;
            Poll();
            cat.Update(dt);
            frame++;
            bool draw = cat.Busy || (cat.Asleep ? frame % 4 == 0 : frame % 2 == 0);
            if (draw) Render();
            if (onTop) { if (now - lastTop > 3) { lastTop = now; ApplyZ(false); } }
            else if (now - lastDesk > 0.25) { lastDesk = now; ApplyZ(false); }
        }

        IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && wParam.ToInt64() == 0x020A)
                {
                    Native.MSLLHOOKSTRUCT d = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    short delta = (short)((d.mouseData >> 16) & 0xFFFF);
                    cat.Wheel(delta > 0 ? -1 : 1);
                }
            }
            catch { }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        // ---------- mouse on the cat itself ----------
        void OnDown(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                mouseDown = true; dragging = false; downCursor = Cursor.Position; downLoc = Location;
                if (cat.HitHead(e.X / Scale_, e.Y / Scale_)) { cat.Petting = true; cat.LastInput = cat.Time; }
            }
        }
        void OnMove(object s, MouseEventArgs e)
        {
            if (!mouseDown) return;
            Point c = Cursor.Position;
            if (!dragging && (Math.Abs(c.X - downCursor.X) > 5 || Math.Abs(c.Y - downCursor.Y) > 5)) { dragging = true; cat.Petting = false; }
            if (dragging) Location = new Point(downLoc.X + c.X - downCursor.X, downLoc.Y + c.Y - downCursor.Y);
        }
        void OnUp(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                mouseDown = false; cat.Petting = false;
                if (dragging) { dragging = false; SaveSettings(); }
            }
            else if (e.Button == MouseButtons.Right)
            {
                Native.SetForegroundWindow(Handle);
                menu.Show(Cursor.Position);
            }
        }

        // ---------- menu / settings ----------
        ToolStripMenuItem Sub(string text, string[] names, int current, Action<int> pick)
        {
            ToolStripMenuItem parent = new ToolStripMenuItem(text);
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                ToolStripMenuItem it = new ToolStripMenuItem(names[i]);
                it.Checked = i == current;
                it.Click += delegate
                {
                    foreach (ToolStripMenuItem o in parent.DropDownItems) o.Checked = false;
                    it.Checked = true; pick(idx); SaveSettings(); Render();
                };
                parent.DropDownItems.Add(it);
            }
            return parent;
        }

        void BuildMenu()
        {
            ContextMenuStrip old = menu;
            menu = new ContextMenuStrip();
            menu.RightToLeft = arabic ? RightToLeft.Yes : RightToLeft.No;
            Coat[] cc = cat.CurrentCoats;
            string[] coats = new string[cc.Length]; for (int i = 0; i < coats.Length; i++) coats[i] = arabic ? cc[i].NameAr : cc[i].Name;
            ToolStripMenuItem miSpecies = Sub(T("Character", "الشكل"), arabic ? Cat.SpeciesAr : Cat.SpeciesEn, cat.Species,
                delegate(int i) { cat.Species = i; cat.CoatIndex = 0; tray.Icon = MakeIcon(); BeginInvoke(new MethodInvoker(BuildMenu)); });
            string[] boards = new string[Cat.Boards.Length]; for (int i = 0; i < boards.Length; i++) boards[i] = arabic ? BoardNamesAr[i] : Cat.Boards[i].Name;
            miCoat = Sub(T("Color", "اللون"), coats, cat.CoatIndex, delegate(int i) { cat.CoatIndex = i; tray.Icon = MakeIcon(); });
            miBoard = Sub(T("Keyboard color", "لون الكيبورد"), boards, cat.BoardIndex, delegate(int i) { cat.BoardIndex = i; });
            int si = Array.IndexOf(Sizes, sizeFactor);
            miSize = Sub(T("Size", "الحجم"), arabic ? SizeNamesAr : SizeNames, si, delegate(int i) { sizeFactor = Sizes[i]; ApplySize(); });
            string[] ops = new string[] { "100%", "80%", "60%", "40%" };
            int[] opv = new int[] { 100, 80, 60, 40 };
            miOpacity = Sub(T("Opacity", "الشفافية"), ops, Array.IndexOf(opv, opacity), delegate(int i) { opacity = opv[i]; });
            ToolStripMenuItem miPlace = Sub(T("Show", "مكان الظهور"),
                new string[] { T("Above all programs", "فوق كل البرامج"), T("On the desktop only", "على الديسكتوب بس") },
                onTop ? 0 : 1, delegate(int i) { onTop = i == 0; zInit = false; ApplyZ(true); });
            ToolStripMenuItem miAnger = new ToolStripMenuItem(T("Gets angry when you type fast", "تتعصب لما تكتب بسرعة"));
            miAnger.Checked = cat.AngerOn;
            miAnger.Click += delegate { cat.AngerOn = !cat.AngerOn; miAnger.Checked = cat.AngerOn; SaveSettings(); };
            miPrivacy = new ToolStripMenuItem(T("Privacy mode (hide key names)", "وضع الخصوصية (إخفاء أسماء الزراير)"));
            miPrivacy.Checked = cat.Privacy;
            miPrivacy.Click += delegate { cat.Privacy = !cat.Privacy; miPrivacy.Checked = cat.Privacy; SaveSettings(); };
            miLock = new ToolStripMenuItem(T("Lock - clicks pass through (Ctrl+Alt+L)", "قفل - الكليك يعدّي من خلالها (Ctrl+Alt+L)"));
            miLock.Checked = locked;
            miLock.Click += delegate { SetLocked(!locked); };
            miStartup = new ToolStripMenuItem(T("Start with Windows", "التشغيل مع الويندوز"));
            miStartup.Checked = GetStartup();
            miStartup.Click += delegate { SetStartup(!miStartup.Checked); miStartup.Checked = GetStartup(); };
            ToolStripMenuItem miLang = Sub("اللغة / Language", new string[] { "العربية", "English" }, arabic ? 0 : 1,
                delegate(int i) { arabic = i == 0; BeginInvoke(new MethodInvoker(BuildMenu)); });
            miUpdate = new ToolStripMenuItem(updateTag != null ? T("Update to ", "حدّث لـ ") + updateTag : T("Check for updates", "دوّر على تحديث"));
            miUpdate.Click += delegate { if (updateTag != null) StartUpdate(true); else CheckForUpdate(true); };
            ToolStripMenuItem miAbout = new ToolStripMenuItem(T("Meshmesh ", "مشمش ") + "v" + Program.Version);
            miAbout.Click += delegate { try { Process.Start("https://github.com/" + Program.Repo); } catch { } };
            ToolStripMenuItem miRemove = new ToolStripMenuItem(T("Uninstall Meshmesh…", "إلغاء التثبيت…"));
            miRemove.Click += delegate { if (Program.Uninstall(arabic)) { removing = true; Close(); } };
            ToolStripMenuItem exit = new ToolStripMenuItem(T("Exit", "خروج"));
            exit.Click += delegate { Close(); };
            menu.Items.AddRange(new ToolStripItem[] { miSpecies, miCoat, miBoard, miSize, miOpacity, miPlace, new ToolStripSeparator(),
                miAnger, miPrivacy, miLock, miStartup, new ToolStripSeparator(), miLang, miUpdate, miAbout, miRemove, exit });
            if (tray != null) tray.ContextMenuStrip = menu;
            if (old != null) old.Dispose();
        }

        void SetLocked(bool v)
        {
            locked = v; miLock.Checked = v;
            int ex = Native.GetWindowLong(Handle, -20);
            if (v) ex |= 0x20; else ex &= ~0x20;
            Native.SetWindowLong(Handle, -20, ex);
            try { tray.ShowBalloonTip(1500, "Meshmesh", v ? T("Locked. Press Ctrl+Alt+L or use the tray icon to unlock.", "اتقفلت. دوس Ctrl+Alt+L أو استخدم أيقونة القطة جنب الساعة عشان تفتحها.") : T("Unlocked.", "اتفتحت."), ToolTipIcon.None); } catch { }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        bool GetStartup()
        {
            try { using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, false)) return k != null && k.GetValue("Meshmesh") != null; }
            catch { return false; }
        }
        void SetStartup(bool on)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (on) k.SetValue("Meshmesh", "\"" + Application.ExecutablePath + "\""); else k.DeleteValue("Meshmesh", false);
                }
            }
            catch { }
        }

        void LoadSettings(ref int px, ref int py)
        {
            try
            {
                if (!File.Exists(settingsPath)) return;
                foreach (string line in File.ReadAllLines(settingsPath))
                {
                    int eq = line.IndexOf('='); if (eq < 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    int n; int.TryParse(v, out n);
                    if (k == "x") px = n; else if (k == "y") py = n;
                    else if (k == "coat") cat.CoatIndex = Math.Max(0, n);
                    else if (k == "species") cat.Species = Math.Max(0, Math.Min(Cat.AllCoats.Length - 1, n));
                    else if (k == "board") cat.BoardIndex = Math.Max(0, Math.Min(Cat.Boards.Length - 1, n));
                    else if (k == "size") sizeFactor = Sizes[Math.Max(0, Math.Min(Sizes.Length - 1, n))];
                    else if (k == "opacity") opacity = (n == 80 || n == 60 || n == 40) ? n : 100;
                    else if (k == "privacy") cat.Privacy = n == 1;
                    else if (k == "ontop") onTop = n != 0;
                    else if (k == "lang") arabic = v != "en";
                    else if (k == "anger") cat.AngerOn = n != 0;
                }
                if (cat.CoatIndex >= cat.CurrentCoats.Length) cat.CoatIndex = 0;
            }
            catch { }
        }
        void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                File.WriteAllLines(settingsPath, new string[] {
                    "x=" + Left, "y=" + Top, "species=" + cat.Species, "coat=" + cat.CoatIndex, "board=" + cat.BoardIndex,
                    "size=" + Array.IndexOf(Sizes, sizeFactor), "opacity=" + opacity, "privacy=" + (cat.Privacy ? 1 : 0),
                    "ontop=" + (onTop ? 1 : 0), "lang=" + (arabic ? "ar" : "en"), "anger=" + (cat.AngerOn ? 1 : 0) });
            }
            catch { }
        }

        // ---------- updates from GitHub Releases ----------
        static int[] ParseVer(string v)
        {
            int[] r = new int[3];
            string[] p = v.TrimStart('v', 'V').Split('.');
            for (int i = 0; i < 3 && i < p.Length; i++) int.TryParse(Regex.Match(p[i], "^[0-9]+").Value, out r[i]);
            return r;
        }
        static bool Newer(string a, string b)
        {
            int[] x = ParseVer(a), y = ParseVer(b);
            for (int i = 0; i < 3; i++) if (x[i] != y[i]) return x[i] > y[i];
            return false;
        }
        static WebClient Client()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
            WebClient wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "Meshmesh/" + Program.Version;
            return wc;
        }

        void CheckForUpdate(bool manual)
        {
            if (updating) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string tag = null, url = null; bool failed = false;
                try
                {
                    using (WebClient wc = Client())
                    {
                        string json = wc.DownloadString("https://api.github.com/repos/" + Program.Repo + "/releases/latest");
                        tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
                        url = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+/Meshmesh\\.exe)\"").Groups[1].Value;
                    }
                }
                catch { failed = true; }
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (!failed && tag.Length > 0 && url.Length > 0 && Newer(tag, Program.Version))
                        {
                            updateTag = tag; updateUrl = url;
                            StartUpdate(manual);
                        }
                        else if (manual)
                            Balloon(failed ? T("Couldn't check for updates. Check your internet.", "معرفتش أدوّر على تحديث. اتأكد من النت.")
                                           : T("You have the latest version (v" + Program.Version + ").", "عندك آخر نسخة (v" + Program.Version + ")."));
                    }));
                }
                catch { }
            });
        }

        // Downloads the new exe next to the running one, swaps the files and restarts.
        // (A running exe can be renamed on Windows, just not overwritten.)
        void StartUpdate(bool announce)
        {
            if (updating || updateUrl == null) return;
            updating = true;
            if (announce) Balloon(T("Downloading update " + updateTag + "…", "بنزّل التحديث " + updateTag + "…"));
            string exe = Application.ExecutablePath, dir = Path.GetDirectoryName(exe);
            string fresh = Path.Combine(dir, "Meshmesh.new.exe"), old = Path.Combine(dir, "Meshmesh.old.exe");
            string url = updateUrl;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                try
                {
                    using (WebClient wc = Client()) wc.DownloadFile(url, fresh);
                    if (new FileInfo(fresh).Length < 20000) throw new Exception("bad download");
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(exe, old);
                    File.Move(fresh, exe);
                }
                catch (Exception ex) { err = ex.Message; try { if (!File.Exists(exe) && File.Exists(old)) File.Move(old, exe); } catch { } }
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (err != null)
                        {
                            updating = false;
                            Balloon(T("Update failed: ", "التحديث فشل: ") + err);
                            return;
                        }
                        SaveSettings();
                        try { Process.Start(exe, "--updated"); } catch { }
                        Close();
                    }));
                }
                catch { }
            });
        }

        void Balloon(string text)
        {
            try { tray.ShowBalloonTip(3000, T("Meshmesh", "مشمش"), text, ToolTipIcon.None); } catch { }
        }

        Icon MakeIcon()
        {
            using (Bitmap b = new Bitmap(64, 64, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.Clear(Color.Transparent);
                    Cat c = new Cat(); c.Species = cat.Species; c.CoatIndex = cat.CoatIndex; c.LastInput = 0; c.Update(0.01f);
                    g.SetClip(new RectangleF(0, 0, 64, 60));
                    g.TranslateTransform(-24f, c.Species == 2 ? 1f : -1f);
                    c.Draw(g, 0.34f);
                }
                IntPtr h = b.GetHicon();
                Icon ic = (Icon)Icon.FromHandle(h).Clone();
                Native.DestroyIcon(h);
                return ic;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (!removing) SaveSettings();
            timer.Stop();
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            tray.Visible = false; tray.Dispose();
            FreeSurface();
            base.OnFormClosed(e);
        }
    }

    static class Program
    {
        public const string Version = "1.0.0";
        public const string Repo = "MustafaAswany/meshmesh";

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Meshmesh";

        // Removes everything Meshmesh put on this PC, then deletes the exe after this process exits.
        public static bool Uninstall(bool arabic)
        {
            string q = arabic ? "متأكد إنك عايز تمسح مشمش من الجهاز؟" : "Remove Meshmesh from this PC?";
            if (MessageBox.Show(q, arabic ? "مشمش" : "Meshmesh", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2, arabic ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : 0) != DialogResult.Yes)
                return false;
            int me = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcessesByName("Meshmesh")) { try { if (p.Id != me) p.Kill(); } catch { } }
            try { using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue("Meshmesh", false); } catch { }
            try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
            foreach (Environment.SpecialFolder f in new Environment.SpecialFolder[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory })
                try { string l = Path.Combine(Environment.GetFolderPath(f), "Meshmesh.lnk"); if (File.Exists(l)) File.Delete(l); } catch { }
            try { string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Meshmesh"); if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
            try
            {
                string exe = Application.ExecutablePath, dir = Path.GetDirectoryName(exe);
                string own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Meshmesh");
                string cmd = "/c ping -n 3 127.0.0.1 >nul & del /f /q \"" + exe + "\"";
                if (string.Equals(dir.TrimEnd('\\'), own.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) cmd += " & rmdir /s /q \"" + dir + "\"";
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmd);
                psi.WindowStyle = ProcessWindowStyle.Hidden; psi.CreateNoWindow = true; psi.UseShellExecute = false;
                Process.Start(psi);
            }
            catch { }
            return true;
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--uninstall")
            {
                bool ar = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
                try { foreach (string line in File.ReadAllLines(Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Meshmesh"), "settings.ini"))) if (line.Trim() == "lang=ar") ar = true; else if (line.Trim() == "lang=en") ar = false; } catch { ar = true; }
                Uninstall(ar);
                return 0;
            }
            try { string old = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "Meshmesh.old.exe"); if (File.Exists(old)) File.Delete(old); } catch { }
            // Developer preview: Meshmesh.exe --snapshot out.png [scenario] [coat] [board] [scale]
            if (args.Length >= 2 && args[0] == "--snapshot") return Snapshot(args);

            bool fresh;
            using (Mutex m = new Mutex(true, "Meshmesh.DesktopCat.SingleInstance", out fresh))
            {
                if (!fresh && args.Length > 0 && args[0] == "--updated")
                {
                    // the old version is still closing; wait for it
                    try { fresh = m.WaitOne(10000); } catch (AbandonedMutexException) { fresh = true; }
                }
                if (!fresh) return 0;
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new CatForm());
            }
            return 0;
        }

        static int Snapshot(string[] a)
        {
            string scen = a.Length > 2 ? a[2] : "idle";
            Cat c = new Cat();
            if (a.Length > 3) c.CoatIndex = int.Parse(a[3]);
            if (a.Length > 4) c.BoardIndex = int.Parse(a[4]);
            float scale = a.Length > 5 ? float.Parse(a[5], CultureInfo.InvariantCulture) : 2f;
            if (a.Length > 7) c.Species = int.Parse(a[7]);
            c.Update(0.016f);
            if (scen == "type")
            {
                c.GazeTarget = new PointF(-0.6f, 0.7f);
                c.KeyDown(0x41, null); c.KeyDown(0x4B, null);
                for (int i = 0; i < 20; i++) c.Update(0.016f);
            }
            else if (scen == "mouse")
            {
                c.GazeTarget = new PointF(0.9f, -0.3f); c.MouseOffTarget = new PointF(0.8f, -0.7f); c.BtnL = true; c.MouseActivity();
                c.KeyDown(0xA0, null); c.KeyDown(0x70, null);
                for (int i = 0; i < 40; i++) c.Update(0.016f);
            }
            else if (scen == "sleep")
            {
                for (int i = 0; i < 700; i++) c.Update(0.1f);
            }
            else if (scen == "pet")
            {
                c.Petting = true;
                for (int i = 0; i < 50; i++) c.Update(0.016f);
            }
            else if (scen == "angry")
            {
                c.GazeTarget = new PointF(0.2f, 0.8f);
                for (int i = 0; i < 90; i++) { if (i % 2 == 0) { c.KeyUp(0x41); c.KeyUp(0x4B); c.KeyDown(i % 4 == 0 ? 0x41 : 0x4B, null); } c.Update(0.016f); }
            }
            else if (scen == "calm")
            {
                for (int i = 0; i < 90; i++) { if (i % 2 == 0) c.KeyDown(0x41, null); c.Update(0.016f); }
                c.KeyUp(0x41);
                for (int i = 0; i < 110; i++) c.Update(0.016f);
            }
            else if (scen == "privacy")
            {
                c.Privacy = true; c.KeyDown(0x51, null); c.KeyDown(0x0D, null);
                for (int i = 0; i < 3; i++) c.Update(0.016f);
            }
            else { for (int i = 0; i < 30; i++) c.Update(0.016f); }
            using (Bitmap b = new Bitmap((int)(Cat.BW * scale), (int)(Cat.BH * scale), PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.Clear(a.Length > 6 ? ColorTranslator.FromHtml(a[6]) : Color.FromArgb(255, 236, 238, 244));
                    c.Draw(g, scale);
                }
                b.Save(a[1], ImageFormat.Png);
            }
            return 0;
        }
    }
}
