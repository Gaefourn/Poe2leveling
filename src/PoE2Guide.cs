// PoE2 Campaign Guide - application autonome (aucune interaction avec le jeu).
// Ne lit aucun fichier du jeu, n'envoie rien au jeu, aucune connexion réseau.
// Compilation : voir build.ps1 (csc .NET Framework 4, C# 5).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace PoE2Guide
{
    public class Step
    {
        public string zone { get; set; }
        public string title { get; set; }
        public string text { get; set; }
        public string type { get; set; }   // nav | town | boss | bonus | optional
        public string bonus { get; set; }  // libellé court du bonus permanent
        public double level { get; set; }  // niveau conseillé en entrant (0 = non précisé)
        public string code { get; set; }   // code(s) de zone Client.txt, séparés par | (ex. "G1_5")
        public string xp { get; set; }     // clear | path | rush : faut-il tuer des monstres ici ?
        public string route { get; set; }  // où aller pour atteindre l'étape suivante
        public List<string> side { get; set; } // détours / bonus optionnels (zone ou dans la zone)
        public string xpNote { get; set; } // conseil XP propre à la zone (bloc EXP)
    }

    // Texte multi-lignes dessiné à la main : mots-clés colorés, puces, retour à la ligne avec retrait.
    public class RichView : Control
    {
        public List<KeyValuePair<Regex, Color>> Rules = new List<KeyValuePair<Regex, Color>>();
        public string Bullet = "";
        public Color BulletColor = Color.Gray;
        public Padding Pad = new Padding(8);
        public float LineSpacing = 1.1f;
        public int ParaGap = 0;

        const TextFormatFlags TF = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        struct Run { public string s; public Color c; public int x, y; }
        List<Run> cache; int cacheW = -1, cacheH; string cacheText;

        public RichView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        public void Invalidate2() { cacheW = -1; Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate2(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Invalidate2(); }

        int W(Graphics g, string s)
        {
            if (s.Length == 0) return 0;
            string t = s.TrimEnd(' ');
            int sp = s.Length - t.Length;
            int w = t.Length > 0 ? TextRenderer.MeasureText(g, t, Font, Size.Empty, TF).Width : 0;
            if (sp > 0) w += sp * (TextRenderer.MeasureText(g, "a a", Font, Size.Empty, TF).Width - TextRenderer.MeasureText(g, "aa", Font, Size.Empty, TF).Width);
            return w;
        }

        List<Run> DoLayout(Graphics g, int width, out int height)
        {
            string text = Text ?? "";
            if (cache != null && cacheW == width && cacheText == text) { height = cacheH; return cache; }
            List<Run> runs = new List<Run>();
            int lh = (int)Math.Round(Font.Height * LineSpacing);
            int x0 = Pad.Left, maxX = Math.Max(x0 + 40, width - Pad.Right), y = Pad.Top;
            // "—" est dessiné via une police de secours qui garde la couleur du run précédent → tiret simple
            foreach (string line in text.Replace("\r", "").Replace('—', '-').Split('\n'))
            {
                if (line.Trim().Length == 0) { y += lh / 2; continue; }
                Color[] col = new Color[line.Length];
                for (int i = 0; i < col.Length; i++) col[i] = ForeColor;
                foreach (KeyValuePair<Regex, Color> r in Rules)
                    foreach (Match m in r.Key.Matches(line))
                        for (int i = m.Index; i < m.Index + m.Length; i++) col[i] = r.Value;
                int x = x0, indent = x0, start = 0;
                // Une ligne qui commence par "★ " est un optionnel : puce étoile dorée à la place de la puce normale
                string bul = Bullet; Color bulCol = BulletColor;
                if (line.StartsWith("★ ")) { bul = "★ "; bulCol = Color.FromArgb(214, 178, 96); start = 2; }
                if (bul.Length > 0)
                {
                    Run b = new Run(); b.s = bul; b.c = bulCol; b.x = x; b.y = y; runs.Add(b);
                    x += W(g, bul); indent = x;
                }
                foreach (Match w in Regex.Matches(line.Substring(start), @"\S+\s*"))
                {
                    int ww = W(g, w.Value.TrimEnd(' '));
                    if (x + ww > maxX && x > indent) { x = indent; y += lh; }
                    int i = w.Index + start, end = w.Index + start + w.Length;
                    while (i < end)
                    {
                        int j = i;
                        while (j < end && col[j] == col[i]) j++;
                        Run r = new Run(); r.s = line.Substring(i, j - i); r.c = col[i]; r.x = x; r.y = y; runs.Add(r);
                        x += W(g, r.s); i = j;
                    }
                }
                y += lh + ParaGap;
            }
            height = y - ParaGap + Pad.Bottom;
            cache = runs; cacheW = width; cacheText = text; cacheH = height;
            return runs;
        }

        public int MeasureHeight(int width)
        {
            using (Graphics g = CreateGraphics()) { int h; DoLayout(g, width, out h); return h; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int h;
            foreach (Run r in DoLayout(e.Graphics, Width, out h))
                TextRenderer.DrawText(e.Graphics, r.s, Font, new Point(r.x, r.y), r.c, BackColor, TF);
        }
    }

    public class Act
    {
        public string name { get; set; }
        public List<Step> steps { get; set; }
    }

    // Vignettes des images de layout (layouts\<zone>-N.jpg) ; clic = agrandir
    public class LayoutStrip : Control
    {
        public List<Image> Images = new List<Image>();
        public int Pad = 6, MaxThumbH = 150;
        public event Action<int> ThumbClicked;
        List<Rectangle> rects = new List<Rectangle>();
        List<Bitmap> thumbs = new List<Bitmap>();

        public LayoutStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public void SetImages(List<Image> imgs)
        {
            foreach (Image i in Images) i.Dispose();
            Images = imgs ?? new List<Image>();
            ClearThumbs();
            Invalidate();
        }

        void ClearThumbs() { foreach (Bitmap b in thumbs) b.Dispose(); thumbs.Clear(); rects.Clear(); }

        // Vignettes côte à côte sur toute la largeur, hauteur plafonnée
        public int MeasureHeight(int width)
        {
            if (Images.Count == 0) return 0;
            int n = Images.Count, tw = Math.Max(20, (width - Pad * (n + 1)) / n), h = 0;
            foreach (Image i in Images) h = Math.Max(h, Math.Min(MaxThumbH, tw * i.Height / Math.Max(1, i.Width)));
            return h + Pad * 2;
        }

        void BuildThumbs()
        {
            ClearThumbs();
            int n = Images.Count; if (n == 0 || Width <= 0) return;
            int slot = Math.Max(20, (Width - Pad * (n + 1)) / n), maxH = Math.Max(10, Height - Pad * 2);
            for (int k = 0; k < n; k++)
            {
                Image im = Images[k];
                // L'image est étirée pour remplir son emplacement, sans la déformer de plus de 40 %
                double sx = (double)slot / im.Width, sy = (double)maxH / im.Height, smin = Math.Min(sx, sy);
                int w = Math.Max(1, (int)(im.Width * Math.Min(sx, smin * 1.4)));
                int h = Math.Max(1, (int)(im.Height * Math.Min(sy, smin * 1.4)));
                Bitmap b = new Bitmap(w, h);
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(im, 0, 0, w, h);
                }
                thumbs.Add(b);
                int x = Pad + k * (slot + Pad) + (slot - w) / 2;
                rects.Add(new Rectangle(x, Pad + (maxH - h) / 2, w, h));
            }
        }

        protected override void OnResize(EventArgs e) { ClearThumbs(); base.OnResize(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            if (Images.Count == 0) return;
            if (thumbs.Count != Images.Count) BuildThumbs();
            for (int k = 0; k < thumbs.Count; k++)
            {
                e.Graphics.DrawImage(thumbs[k], rects[k]);
                if (thumbs.Count > 1 && k > 0) // séparateur entre plusieurs cartes
                    using (Pen p = new Pen(Color.FromArgb(60, 70, 90))) e.Graphics.DrawLine(p, rects[k].X - 1 - (rects[k].X - rects[k - 1].Right) / 2, 0, rects[k].X - 1 - (rects[k].X - rects[k - 1].Right) / 2, Height);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || ThumbClicked == null) return;
            for (int k = 0; k < rects.Count; k++)
                if (rects[k].Contains(e.Location)) { ThumbClicked(k); return; }
        }
    }

    // ---------- Menus au thème Path of Exile : fond sombre, filets dorés, texte parchemin ----------
    public class PoeMenuRenderer : ToolStripProfessionalRenderer
    {
        public static readonly Color BgTop = Color.FromArgb(26, 21, 16), BgBot = Color.FromArgb(12, 10, 8);
        public static readonly Color Gold = Color.FromArgb(175, 140, 80), GoldDim = Color.FromArgb(95, 75, 45);
        public static readonly Color GoldLight = Color.FromArgb(240, 215, 150), Text = Color.FromArgb(205, 192, 165), TextDim = Color.FromArgb(115, 105, 90);
        public static readonly Color HiTop = Color.FromArgb(78, 38, 22), HiBot = Color.FromArgb(44, 20, 12);

        public PoeMenuRenderer() : base(new PoeColors()) { RoundedEdges = false; }

        class PoeColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return BgBot; } }
            public override Color ImageMarginGradientBegin { get { return BgBot; } }
            public override Color ImageMarginGradientMiddle { get { return BgBot; } }
            public override Color ImageMarginGradientEnd { get { return BgBot; } }
            public override Color MenuBorder { get { return Gold; } }
            public override Color MenuItemBorder { get { return Gold; } }
            public override Color MenuItemSelected { get { return HiTop; } }
            public override Color SeparatorDark { get { return GoldDim; } }
            public override Color SeparatorLight { get { return BgBot; } }
        }

        public static bool IsHeader(ToolStripItem it) { string t = it.Tag as string; return t == "header" || t == "title"; }
        public static bool IsTitle(ToolStripItem it) { return "title" == it.Tag as string; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            Rectangle r = new Rectangle(Point.Empty, e.ToolStrip.Size);
            using (System.Drawing.Drawing2D.LinearGradientBrush b = new System.Drawing.Drawing2D.LinearGradientBrush(r, BgTop, BgBot, 90f))
                e.Graphics.FillRectangle(b, r);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            Rectangle r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (Pen p = new Pen(Gold)) e.Graphics.DrawRectangle(p, r);
            r.Inflate(-2, -2);
            using (Pen p = new Pen(GoldDim)) e.Graphics.DrawRectangle(p, r);
            // petits losanges dorés dans les coins
            foreach (Point c in new Point[] { new Point(2, 2), new Point(r.Right, 2), new Point(2, r.Bottom), new Point(r.Right, r.Bottom) })
                Diamond(e.Graphics, c, 3, Gold);
        }

        static void Diamond(Graphics g, Point c, int s, Color col)
        {
            System.Drawing.Drawing2D.SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(col))
                g.FillPolygon(b, new Point[] { new Point(c.X, c.Y - s), new Point(c.X + s, c.Y), new Point(c.X, c.Y + s), new Point(c.X - s, c.Y) });
            g.SmoothingMode = old;
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle r = new Rectangle(3, 0, e.Item.Width - 6, e.Item.Height);
            if (IsHeader(e.Item))
            {
                // Titre de section : ── ◆ TEXTE ◆ ──
                Size ts = TextRenderer.MeasureText(e.Item.Text, e.Item.Font);
                int mid = r.Top + r.Height / 2 + 1, cx = r.Left + r.Width / 2;
                int x1 = cx - ts.Width / 2 - 10, x2 = cx + ts.Width / 2 + 10;
                using (System.Drawing.Drawing2D.LinearGradientBrush b = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(r.Left + 6, mid, Math.Max(1, x1 - r.Left - 6), 1), Color.FromArgb(0, Gold), Gold, 0f))
                    e.Graphics.FillRectangle(b, r.Left + 6, mid, Math.Max(1, x1 - r.Left - 6), 1);
                using (System.Drawing.Drawing2D.LinearGradientBrush b = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(x2, mid, Math.Max(1, r.Right - 6 - x2), 1), Gold, Color.FromArgb(0, Gold), 0f))
                    e.Graphics.FillRectangle(b, x2, mid, Math.Max(1, r.Right - 6 - x2), 1);
                Diamond(e.Graphics, new Point(x1 + 4, mid), 3, Gold);
                Diamond(e.Graphics, new Point(x2 - 4, mid), 3, Gold);
                return;
            }
            if (!e.Item.Selected || !e.Item.Enabled) return;
            using (System.Drawing.Drawing2D.LinearGradientBrush b = new System.Drawing.Drawing2D.LinearGradientBrush(r, HiTop, HiBot, 90f))
                e.Graphics.FillRectangle(b, r);
            using (Pen p = new Pen(Gold)) e.Graphics.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (IsHeader(e.Item))
            {
                Rectangle r = new Rectangle(0, 0, e.Item.Width, e.Item.Height);
                TextRenderer.DrawText(e.Graphics, e.Item.Text, e.Item.Font, r, IsTitle(e.Item) ? GoldLight : Gold, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }
            e.TextColor = !e.Item.Enabled ? TextDim : e.Item.Selected ? GoldLight : Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = e.ImageRectangle;
            Diamond(e.Graphics, new Point(r.Left + r.Width / 2, r.Top + r.Height / 2), Math.Max(3, r.Height / 4), GoldLight);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item != null && e.Item.Selected ? GoldLight : Gold;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2, w = e.Item.Width;
            Rectangle r = new Rectangle(12, y, Math.Max(1, w - 24), 1);
            using (System.Drawing.Drawing2D.LinearGradientBrush b = new System.Drawing.Drawing2D.LinearGradientBrush(r, Color.FromArgb(0, GoldDim), GoldDim, 0f))
            {
                System.Drawing.Drawing2D.ColorBlend cb = new System.Drawing.Drawing2D.ColorBlend();
                cb.Colors = new Color[] { Color.FromArgb(0, GoldDim), GoldDim, Color.FromArgb(0, GoldDim) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                b.InterpolationColors = cb;
                e.Graphics.FillRectangle(b, r);
            }
        }

        // Applique police + marges à un menu et à tous ses sous-menus
        public static void Style(ToolStrip ts, Font itemFont, Font headerFont)
        {
            ts.Renderer = new PoeMenuRenderer();
            ts.Font = itemFont;
            ts.Padding = new Padding(4, 6, 4, 6);
            foreach (ToolStripItem it in ts.Items)
            {
                if (IsTitle(it)) { it.Font = new Font(headerFont.FontFamily, headerFont.Size + 3f, FontStyle.Bold); it.Padding = new Padding(0, 4, 0, 4); }
                else if (IsHeader(it)) { it.Font = headerFont; it.Padding = new Padding(0, 6, 0, 2); }
                else it.Font = itemFont;
                ToolStripMenuItem mi = it as ToolStripMenuItem;
                if (mi != null && mi.HasDropDownItems) Style(mi.DropDown, itemFont, headerFont);
            }
        }

        public static ToolStripMenuItem Header(string text)
        {
            ToolStripMenuItem h = new ToolStripMenuItem(text.ToUpperInvariant());
            h.Tag = "header"; h.Enabled = false;
            return h;
        }
        public static ToolStripMenuItem Title(string text)
        {
            ToolStripMenuItem h = Header(text);
            h.Tag = "title";
            return h;
        }
    }

    // Lignes "libellé + regex" du bloc VENDOR ; clic sur une ligne = copie la regex (à coller soi-même dans la recherche du vendor)
    public class VendorRows : Control
    {
        public List<KeyValuePair<string, string>> Rows = new List<KeyValuePair<string, string>>();
        public Font LabelFont, RegexFont;
        public Color LabelColor = Color.Gold, RegexColor = Color.White, CopiedColor = Color.LightGreen;
        public int PadX = 10, PadY = 3, Gap = 4, BtnW = 28;
        public bool ShowRegex = true; // false : juste le nom de la regex (le clic copie toujours)
        public event Action<string> RowClicked;
        int copied = -1; readonly Timer t = new Timer();
        List<Rectangle> rects = new List<Rectangle>();
        Font iconFont;
        public string CopiedText = "✔ Copié : Ctrl+V dans la recherche du vendor";
        static string RowIcon(string key) { return key.StartsWith("Armes") || key.StartsWith("Weapons") ? "⚔" : key.StartsWith("Armure") || key.StartsWith("Armour") ? "🛡" : key.StartsWith("Bases") ? "★" : key.StartsWith("Build") ? "🎯" : "⧉"; }

        public VendorRows()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            t.Interval = 1500; t.Tick += delegate { t.Stop(); copied = -1; Invalidate(); };
        }

        public void SetRows(List<KeyValuePair<string, string>> rows) { Rows = rows; copied = -1; Invalidate(); }
        public void MarkCopied(int i) { copied = i; t.Stop(); t.Start(); Invalidate(); }

        int RowH(int width, KeyValuePair<string, string> r)
        {
            return LabelH(width, r.Key) + (ShowRegex ? TextH(width, r.Value, RegexFont) : 0) + Gap;
        }
        int TextH(int width, string s, Font f)
        {
            return TextRenderer.MeasureText(s, f, new Size(Math.Max(50, width - PadX * 2 - BtnW), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
        }
        int LabelH(int width, string s) { return TextH(width, s, LabelFont); }

        public int MeasureHeight(int width)
        {
            if (Rows.Count == 0) return 0;
            int h = PadY * 2;
            foreach (KeyValuePair<string, string> r in Rows) h += RowH(width, r);
            return h;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            rects.Clear();
            int y = PadY, w = Width - PadX * 2 - BtnW, tx = PadX + BtnW;
            for (int i = 0; i < Rows.Count; i++)
            {
                KeyValuePair<string, string> r = Rows[i];
                int h = RowH(Width, r);
                rects.Add(new Rectangle(0, y, Width, h));
                // Icône du bouton correspondant de la barre du haut (⚔ / 🛡), à gauche, centrée sur la ligne
                int bs = BtnW - 6, by = y + Math.Max(0, (h - Gap - bs) / 2);
                Rectangle br = new Rectangle(PadX - 4, by, bs, bs);
                if (iconFont == null || iconFont.Size != LabelFont.Size) iconFont = new Font("Segoe UI Emoji", LabelFont.Size);
                TextRenderer.DrawText(e.Graphics, i == copied ? "✔" : RowIcon(r.Key), iconFont, br, i == copied ? CopiedColor : LabelColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                string lab = i == copied ? CopiedText : r.Key;
                int lh = LabelH(Width, r.Key);
                TextRenderer.DrawText(e.Graphics, lab, LabelFont, new Rectangle(tx, y, w, lh), i == copied ? CopiedColor : LabelColor, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                if (ShowRegex) TextRenderer.DrawText(e.Graphics, r.Value, RegexFont, new Rectangle(tx, y + lh, w, h - lh), RegexColor, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                y += h;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < rects.Count; i++)
                if (rects[i].Contains(e.Location))
                {
                    if (RowClicked != null) RowClicked(Rows[i].Value);
                    copied = i; t.Stop(); t.Start(); Invalidate();
                    return;
                }
        }
    }

    // Grande image de layout : fenêtre sans bordure, au premier plan, qui ne vole jamais le focus au jeu.
    // Clic gauche = image suivante (s'il y en a plusieurs) puis fermeture ; clic droit = fermer.
    public class LayoutPopup : Form
    {
        List<Image> imgs; int idx;
        public LayoutPopup()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; BackColor = Color.Black; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x08000000; return cp; }
        }

        Rectangle owner;
        public void ShowImages(List<Image> list, int start, Rectangle ownerRect)
        {
            imgs = list; idx = start; owner = ownerRect;
            Place();
        }

        void Place()
        {
            Screen scr = Screen.FromRectangle(owner);
            Rectangle wa = scr.WorkingArea;
            // Place l'image à côté de l'overlay, du côté où il y a le plus de place
            int spaceL = owner.Left - wa.Left, spaceR = wa.Right - owner.Right;
            bool left = spaceL >= spaceR;
            int maxW = Math.Max(300, (left ? spaceL : spaceR) - 10), maxH = (int)(wa.Height * 0.8);
            Image im = imgs[idx];
            double sc = Math.Min(1.0, Math.Min((double)maxW / im.Width, (double)maxH / im.Height));
            int w = (int)(im.Width * sc), h = (int)(im.Height * sc);
            int x = left ? owner.Left - w - 6 : owner.Right + 6;
            x = Math.Max(wa.Left, Math.Min(wa.Right - w, x));
            int y = Math.Max(wa.Top, Math.Min(wa.Bottom - h, owner.Top));
            Bounds = new Rectangle(x, y, w, h);
            if (!Visible) Show();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.Black);
            if (imgs == null || idx >= imgs.Count) return;
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(imgs[idx], ClientRectangle);
            if (imgs.Count > 1)
                using (Font f = new Font("Segoe UI", 10f, FontStyle.Bold))
                    TextRenderer.DrawText(e.Graphics, (idx + 1) + "/" + imgs.Count + "  (click = next)", f, new Point(8, Height - 26), Color.FromArgb(240, 215, 150), Color.Black);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && imgs != null && idx + 1 < imgs.Count) { idx++; Place(); }
            else Hide();
        }
    }

    public class WeaponBase
    {
        public int lvl { get; set; }
        public string name { get; set; }
        public bool craft { get; set; }    // palier où l'on craft "à fond"
        public string note { get; set; }
    }

    public class GuideData
    {
        public string title { get; set; }
        public List<Act> acts { get; set; }
        public Dictionary<string, List<WeaponBase>> weapons { get; set; }
        public string weaponGuide { get; set; }
        public string expGuide { get; set; }
        public List<XpZone> xpZones { get; set; }   // bonnes zones pour rattraper de l'XP (aide-mémoire XP)
        public Dictionary<string, int> areaLevels { get; set; } // level des monstres par code de zone (relevé dans Client.txt)
    }

    public class XpZone
    {
        public string code { get; set; }   // code de zone Client.txt
        public string zone { get; set; }
        public int level { get; set; }     // level des monstres (relevé dans Client.txt)
        public string note { get; set; }
        public double bonus { get; set; }  // densité de monstres / packs garantis (1 = zone normale ; défaut 1,3)
    }

    public class Settings
    {
        public string hotkeyNext { get; set; }
        public string hotkeyPrev { get; set; }
        public string hotkeyTimer { get; set; }
        public float fontSize { get; set; }
        public string weapon { get; set; }
        public string buildFile { get; set; } // .build suivi pour le bloc GEMS ("" = aucun)
        public string defense { get; set; }   // type de bases d'armure pour la regex vendor ("" = générique)
        public bool logEnabled { get; set; }
        public string clientTxtPath { get; set; }
        public string characterName { get; set; }
        public bool overlayLocked { get; set; }
        public bool overlayAutoHide { get; set; }
        public double overlayOpacity { get; set; }
        public bool showActTime { get; set; }
        public bool showNext { get; set; }
        public bool showBonus { get; set; }
        public bool showLayout { get; set; }
        public int ox { get; set; }
        public int oy { get; set; }
        public int ow { get; set; }
        public int oh { get; set; }
        public int version { get; set; }
        public bool buildAutoSeries { get; set; } // passe tout seul au fichier .build de l'acte en cours (même série)
        public string lang { get; set; }   // "fr" (défaut) ou "en" : textes de l'app + guide.json / guide.en.json

        public Settings()
        {
            overlayLocked = false;
            overlayAutoHide = true;
            overlayOpacity = 0.95;
            showActTime = false;
            showNext = false;
            showBonus = false;
            showLayout = true;
            buildAutoSeries = true;
            ox = -1; oy = -1; ow = 0; oh = 0;
            weapon = "";
            logEnabled = true;
            clientTxtPath = "";
            characterName = "";
            // Pas de raccourci global par défaut : tout se fait à la souris (claviers sans Home/Insert/PgUp…)
            hotkeyNext = "";
            hotkeyPrev = "";
            hotkeyTimer = "";
            fontSize = 11f;
            version = 0;
        }
    }

    public class RunState
    {
        public int act { get; set; }
        public int step { get; set; }
        public long elapsedMs { get; set; }
        public List<long> actSplits { get; set; }   // temps cumulé à la fin de chaque acte (run en cours)
        public List<long> bestActTimes { get; set; } // meilleure durée de chaque acte
        public int lastTownLevel { get; set; }       // niveau réel en quittant la dernière ville (rappels d'arme)
        // Étape la plus avancée quand le guide est revenu en arrière tout seul (zone revisitée) ; -1 = aucune
        public int farAct { get; set; }
        public int farStep { get; set; }
        // Bloc GEMS : gems vues jusqu'à ce level ; nb de zones traversées depuis l'apparition des nouvelles
        public int gemAck { get; set; }
        public int gemDeltaZones { get; set; }
        // Bloc ÉQUIPEMENT : objets vus jusqu'à ce level ; nb de zones traversées depuis l'apparition des nouveaux
        public int equipAck { get; set; }
        public int equipDeltaZones { get; set; }
        public int hotAck { get; set; } // grosses upgrades vues dans l'onglet BUILD jusqu'à ce level
        // Historique zone par zone : run en cours + zone où l'on se trouve (temps du chrono à l'entrée)
        public string runId { get; set; }
        public string curZone { get; set; }
        public long zoneEnterMs { get; set; }
        // Level des monstres de chaque zone, appris dans Client.txt (« Generating level 40 area "G3_7" »)
        public Dictionary<string, int> areaLevels { get; set; }

        public RunState()
        {
            areaLevels = new Dictionary<string, int>();
            actSplits = new List<long>();
            bestActTimes = new List<long>();
            farAct = -1; farStep = -1;
        }
    }

    // historique.json : un enregistrement par run, une ligne par zone (temps cumulé de tous les passages)
    public class ZoneRec
    {
        public string code { get; set; }
        public string name { get; set; }
        public int act { get; set; }
        public long arrive { get; set; } // chrono à la 1re entrée
        public long spent { get; set; }  // temps passé dans la zone (zone quittée)
    }
    public class RunRec
    {
        public string id { get; set; }
        public string character { get; set; }
        public string weapon { get; set; }
        public List<ZoneRec> zones { get; set; }
        public RunRec() { zones = new List<ZoneRec>(); }
    }
    public class History
    {
        public List<RunRec> runs { get; set; }
        public History() { runs = new List<RunRec>(); }
    }

    // Fichier .build du Build Planner du jeu (Documents\My Games\Path of Exile 2\BuildPlanner), lecture seule
    public class BuildSkill
    {
        public string id { get; set; }
        public List<int> level_interval { get; set; }
        public List<BuildSkill> support_skills { get; set; }
        public string additional_text { get; set; } // note du guide sur la gem (maxroll)
    }
    public class BuildItem
    {
        public string inventory_id { get; set; }   // Weapon1, Helm1, BodyArmour, Ring2, Flask1, Charm1, Trinket1…
        public List<int> level_interval { get; set; }
        public string additional_text { get; set; } // base (1re ligne) + stats ; maxroll : balises <b>{…}, "Stat Priority", "Notes"
        public string unique_name { get; set; }
    }
    public class BuildPassive
    {
        public string id { get; set; }
        public List<int> level_interval { get; set; }
        public string additional_text { get; set; } // maxroll : "Allocation Step #N" / "Next node: X"
    }
    public class BuildFile
    {
        public string name { get; set; }
        public string author { get; set; }
        public string link { get; set; }
        public string description { get; set; }
        public string ascendancy { get; set; }
        public List<BuildSkill> skills { get; set; }
        public List<BuildItem> inventory_slots { get; set; }
        public List<BuildPassive> passives { get; set; }
    }

    // Objet du build, une fois le texte décodé
    public class GearItem
    {
        public string slot;        // Weapon, Offhand, Helm, BodyArmour, Gloves, Boots, Belt, Amulet, Ring, Flask, Charm
        public bool swap;          // Weapon2 / Offhand2 : 2e set d'armes (ex. Talisman pour Pounce sur un build arc)
        public int min, max;       // tranche de levels
        public string baseName;    // base affichée (ou nom de l'unique)
        public bool highlight;     // base mise en couleur par l'auteur du guide = grosse upgrade
        public bool unique;
        public List<string> stats = new List<string>();
        public List<string> notes = new List<string>();
    }

    // Décodage du texte des fichiers .build (formats mobalytics et maxroll)
    public static class BuildText
    {
        // maxroll : <b>{<m>{Texte}}, <rgb(1, 2, 3)>{Texte}… → Texte
        public static string Strip(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = Regex.Replace(s, @"\{\d+\}", "…");
            Regex inner = new Regex(@"<[^<>{}]+>\{([^{}]*)\}");
            for (int i = 0; i < 12 && inner.IsMatch(s); i++) s = inner.Replace(s, "$1");
            s = Regex.Replace(s, @"<[^<>{}]+>\{", "");
            return s.Replace("}", "").Replace("{", "");
        }

        public static string Slot(string inventoryId)
        {
            string s = Regex.Replace(inventoryId ?? "", @"\d+$", "");
            return s == "Trinket" ? "Charm" : s;
        }

        public static GearItem Parse(BuildItem it)
        {
            GearItem g = new GearItem();
            g.slot = Slot(it.inventory_id);
            g.swap = (g.slot == "Weapon" || g.slot == "Offhand") && (it.inventory_id ?? "").EndsWith("2");
            g.min = it.level_interval != null && it.level_interval.Count > 0 ? Math.Max(1, it.level_interval[0]) : 1;
            g.max = it.level_interval != null && it.level_interval.Count > 1 ? it.level_interval[1] : 100;
            string[] lines = (it.additional_text ?? "").Replace("\r", "").Split('\n');
            if (lines.Length > 0 && lines[0].Trim().Length > 0)
            {
                g.highlight = lines[0].Contains("<rgb(");
                g.baseName = Regex.Replace(Strip(lines[0]).Trim(), @"\s*\((Str|Dex|Int)(/(Str|Dex|Int))? Base\)$", "");
            }
            if (!string.IsNullOrEmpty(it.unique_name)) { g.baseName = it.unique_name; g.unique = true; }
            string section = "";
            for (int i = 1; i < lines.Length; i++)
            {
                string l = Strip(lines[i]).Trim();
                if (l.Length == 0 || l.StartsWith("---")) continue;
                if (l == "Stat Priority") { section = "stats"; continue; }
                if (l == "Notes") { section = "notes"; continue; }
                Match m = Regex.Match(l, @"^\d+\.\s*(.+)$");
                if (section == "notes") g.notes.Add(m.Success ? m.Groups[1].Value : l);
                else if (m.Success) g.stats.Add(m.Groups[1].Value.Trim());
                else if (section == "") g.stats.Add(l);
            }
            return g;
        }

        // Stat courte pour l'affichage : "+20 to maximum Life" → "+20 Life"
        public static string Short(string s)
        {
            s = (s ?? "").Replace(" (local)", "").Replace("base_", "").Replace("_damage_resistance_%", " Resistance").Replace("_", " ").Trim();
            s = Regex.Replace(s, @"^Allies in your Presence (deal|have) ", "Allies ");
            s = Regex.Replace(s, @"^Adds (#|[\d.]+) to (#|[\d.]+) (\w+) [Dd]amage to Attacks", "+$3 to Attacks");
            s = Regex.Replace(s, @"^Adds (#|[\d.]+) to (#|[\d.]+) (\w+) [Dd]amage", "+$3 Damage");
            s = Regex.Replace(s, @"(#|[\d.]+) to (#|[\d.]+) added Attack (\w+) Damage", "+$3 to Attacks");
            if (s.StartsWith("#")) s = Regex.Replace(s, @"^#%?\s*(to\s+)?", "");
            else s = Regex.Replace(s, @"^([+\d.]+%?) to ", "$1 ");
            s = s.Replace("maximum ", "").Replace(" Resistances", " Res").Replace(" Resistance", " Res").Replace("increased ", "")
                 .Replace("Level of all ", "lvl ").Replace(" Rating", "").Replace(" Damage", " Dmg").Replace("#% ", "").Replace("# ", "");
            return s.Trim();
        }

        static readonly string[] AscNames = { "Smith of Kitava", "Warbringer", "Titan", "Deadeye", "Pathfinder", "Infernalist", "Blood Mage", "Lich",
            "Stormweaver", "Chronomancer", "Disciple of Varashta", "Tactician", "Witchhunter", "Gemling Legionnaire", "Invoker", "Acolyte of Chayula",
            "Amazon", "Ritualist", "Spirit Walker", "Oracle", "Shaman", "Assassin", "Infiltrator", "Knight", "Gladiator" };
        // Ascendancy : d'après le nom du build, sinon d'après l'identifiant du fichier (Druid2…)
        public static string Ascendancy(BuildFile b)
        {
            if (b == null) return null;
            string n = (b.name ?? "") + " " + (b.description ?? "");
            foreach (string a in AscNames) if (Regex.IsMatch(n, @"\b" + Regex.Escape(a) + @"\b", RegexOptions.IgnoreCase)) return a;
            if (Regex.IsMatch(n, @"\bChayula\b", RegexOptions.IgnoreCase)) return "Acolyte of Chayula"; // "Chayula Chaos Dagger…"
            switch (b.ascendancy ?? "")
            {
                case "Druid1": return "Oracle";
                case "Druid2": return "Shaman";
                case "Witch3": return "Lich";
                case "Ranger1": return "Deadeye";
                case "Huntress2": return "Spirit Walker";
            }
            return null;
        }

        // Plage d'actes du nom de fichier : "Act 2 - …" → 2-2, "Act 1-3 - …" → 1-3, "Act 4+ - …" → 4-99 ; null sinon
        public static int[] ActRange(string name)
        {
            Match m = Regex.Match(name ?? "", @"^\s*Act\s*(\d+)\s*(?:-\s*(\d+)\b|(\+))?", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            int a = int.Parse(m.Groups[1].Value);
            int b = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : m.Groups[3].Success ? 99 : a;
            return new int[] { a, Math.Max(a, b) };
        }
        // Nom sans le préfixe d'acte / d'étape, pour reconnaître les fichiers d'une même série
        public static string SeriesKey(string name)
        {
            string s = Regex.Replace(name ?? "", @"^\s*Act\s*\d+\s*(-\s*\d+\b|\+)?\s*-\s*(Inter\s*-\s*)?", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]+", "");
            return s.Length > 14 ? s.Substring(0, 14) : s;
        }
    }

    // Profil du build à un level donné, déduit des gems actives (tags Path of Building) et des passifs
    public class BuildProfile
    {
        public bool attack, spell, minion, melee, projectile, crit;
        public bool es, evasion, armour;
        public HashSet<string> elems = new HashSet<string>(); // physical, fire, cold, lightning, chaos
        public override string ToString()
        {
            List<string> t = new List<string>();
            if (attack) t.Add("attack"); if (spell) t.Add("spell"); if (minion) t.Add("minion");
            if (melee) t.Add("melee"); if (projectile) t.Add("projectile"); if (crit) t.Add("crit");
            if (es) t.Add("ES"); if (evasion) t.Add("evasion"); if (armour) t.Add("armour");
            return string.Join(", ", t.ToArray()) + " | " + string.Join("/", new List<string>(elems).ToArray());
        }

        // skills : tags des gems actives à ce level ; passives : préfixes d'id des passifs pris à ce level
        public static BuildProfile From(List<string[]> skills, List<string> passives)
        {
            BuildProfile p = new BuildProfile();
            int a = 0, s = 0, m = 0;
            foreach (string[] t in skills)
            {
                HashSet<string> h = new HashSet<string>(t);
                bool dmg = false;
                if (h.Contains("minion") || h.Contains("companion")) { m++; dmg = true; }
                else if (h.Contains("attack")) { a++; dmg = true; if (h.Contains("melee")) p.melee = true; }
                else if (h.Contains("spell") && !h.Contains("buff") && !h.Contains("persistent")) { s++; dmg = true; }
                if (!dmg) continue;
                if (h.Contains("projectile")) p.projectile = true;
                foreach (string e in new string[] { "physical", "fire", "cold", "lightning", "chaos" }) if (h.Contains(e)) p.elems.Add(e);
            }
            Dictionary<string, int> pc = new Dictionary<string, int>();
            foreach (string id in passives) { int n; pc.TryGetValue(id, out n); pc[id] = n + 1; }
            Func<string, int> count = delegate(string key) { int n = 0; foreach (KeyValuePair<string, int> kv in pc) if (kv.Key.Contains(key)) n += kv.Value; return n; };
            if (count("companion") + count("minion") >= 10) m += 2;
            p.minion = m > 0 && m >= a && m >= s;
            p.attack = a > 0 && a >= s && !p.minion;
            p.spell = s > 0 && s > a && !p.minion;
            if (p.attack) p.elems.Add("physical");
            p.crit = count("critical") >= 3;
            p.es = count("energy_shield") >= 2;
            p.evasion = count("evasion") >= 2;
            p.armour = count("armour") >= 2;
            return p;
        }
    }

    // Regex vendor générée à partir des stats du build
    public static class BuildRx
    {
        static string ElemOf(string x)
        {
            return x.Contains("physical") ? "physical" : x.Contains("fire") ? "fire" : x.Contains("cold") ? "cold" : x.Contains("lightning") ? "lightning" : x.Contains("chaos") ? "chaos" : null;
        }

        // La stat sert-elle au build ? (les objets d'exemple des guides contiennent des mods sans rapport)
        public static bool Keep(string stat, BuildProfile p)
        {
            if (p == null) return true;
            string s = (stat ?? "").ToLowerInvariant().Replace("(local)", "").Replace("base_", "").Replace("_", " ");
            if (Regex.IsMatch(s, @"rarity|charm|flask|light radius|stun threshold|freeze duration|recovery|charges|duration|socketed")) return false;
            if (s.Contains("minion") || s.Contains("allies in your presence") || s.Contains("companion")) return p.minion;
            if (s.Contains("resist") || s.Contains("maximum life") || s.Contains("life regeneration") || s.Contains("movement speed") || s.Contains("spirit")) return true;
            if (Regex.IsMatch(s, @"energy shield|armour|evasion|deflection|block")) return true;
            if (Regex.IsMatch(s, @"strength|dexterity|intelligence|attributes")) return true;
            Match lv = Regex.Match(s, @"level of all ([\w ]+?) skills");
            if (lv.Success)
            {
                string w = lv.Groups[1].Value, e = ElemOf(w);
                if (w.Contains("spell")) return p.spell && (e == null || p.elems.Contains(e));
                if (w.Contains("melee")) return p.attack && p.melee;
                if (w.Contains("projectile")) return p.projectile && (p.attack || p.spell);
                if (w.Contains("attack")) return p.attack;
                return e == null || p.elems.Contains(e);
            }
            if (s.Contains("spell") || s.Contains("cast speed") || s.Contains("mana")) return p.spell;
            // Dégâts flat : bons à prendre pour un build d'attaque, quel que soit le type
            if (s.StartsWith("adds") || s.Contains("to attacks") || s.Contains("attack speed") || s.Contains("accuracy") || s.Contains("leech") || s.Contains("bow skills")) return p.attack;
            if (s.Contains("projectile speed")) return p.projectile;
            if (s.Contains("critical")) return p.crit;
            if (Regex.IsMatch(s, @"increased (physical|fire|cold|lightning|chaos|elemental) damage|as extra"))
            {
                string e = ElemOf(s);
                if (s.Contains("elemental")) return p.elems.Contains("fire") || p.elems.Contains("cold") || p.elems.Contains("lightning");
                return e != null && p.elems.Contains(e) && (p.attack || p.spell || p.minion);
            }
            return false;
        }

        // Stats essentielles du profil, mises en tête de la regex (même si le fichier n'en parle pas)
        public static List<string> Core(BuildProfile p, bool weapon)
        {
            List<string> f = new List<string>();
            if (p == null) return f;
            if (weapon)
            {
                if (p.attack)
                {
                    if (p.melee) f.Add("melee sk");
                    if (p.projectile) f.Add("ectile sk");
                    f.Add("LOC:ph"); f.Add("LOC:fi"); f.Add("LOC:co"); f.Add("LOC:li"); if (p.elems.Contains("chaos")) f.Add("LOC:ch");
                    f.Add("d phys"); f.Add("ck sp");
                }
                if (p.spell)
                {
                    f.Add("spell sk"); f.Add("spell da");
                    foreach (string e in new string[] { "fire", "cold", "lightning", "chaos" }) if (p.elems.Contains(e)) f.Add("INC:" + e.Substring(0, 2));
                    f.Add("cast sp");
                }
                if (p.minion) { f.Add("minion sk"); f.Add("allies"); }
                return f;
            }
            f.Add("um life"); f.Add("RES:re"); f.Add("RES:ld"); f.Add("RES:ng"); f.Add("mov");
            // Mods de défense seulement ("+# to Evasion", "increased Energy Shield"…) : pas la ligne de propriété de la base,
            // sinon toutes les bases Evasion / ES s'allument
            if (p.es) f.Add("[md] energy");
            if (p.evasion) f.Add("[od] evasion");
            if (p.armour) f.Add("[od] armour");
            if (p.attack) { f.Add("ATT:ph"); f.Add("ATT:fi"); f.Add("ATT:co"); f.Add("ATT:li"); if (p.elems.Contains("chaos")) f.Add("ATT:ch"); if (p.crit) f.Add("[do] crit"); f.Add("ck sp"); if (p.melee) f.Add("melee sk"); if (p.projectile) f.Add("ectile sk"); }
            if (p.spell) { f.Add("spell sk"); f.Add("cast sp"); }
            if (p.minion) { f.Add("minion sk"); f.Add("allies"); }
            return f;
        }

        // Morceau de regex pour une stat. Les résistances / dégâts ajoutés sont regroupés (préfixes RES: ATT: LOC: INC:)
        public static string Frag(string stat)
        {
            string s = (stat ?? "").ToLowerInvariant().Replace("(local)", "").Replace("base_", "").Replace("_", " ").Trim();
            if (s.Length == 0) return null;
            Func<string, string> elem = delegate(string x)
            {
                return x.Contains("physical") ? "ph" : x.Contains("fire") ? "fi" : x.Contains("cold") ? "co" : x.Contains("lightning") ? "li" : x.Contains("chaos") ? "ch" : x.Contains("elemental") ? "el" : null;
            };
            if (s.Contains("resist"))
            {
                if (s.Contains("all elemental")) return "RES:al";
                if (s.Contains("chaos")) return "RES:os";
                if (s.Contains("fire")) return "RES:re";
                if (s.Contains("cold")) return "RES:ld";
                if (s.Contains("lightning")) return "RES:ng";
                return "RES:re";
            }
            if (s.Contains("allies in your presence")) return "allies";
            if (s.StartsWith("minions")) return "minions";
            if (s.StartsWith("adds") && s.Contains("to attacks")) { string e = elem(s); return e != null ? "ATT:" + e : null; }
            if (s.StartsWith("adds")) { string e = elem(s); return e != null ? "LOC:" + e : null; }
            Match lv = Regex.Match(s, @"level of all (?:\w+ )?(\w+) skills");
            if (lv.Success) { string w = lv.Groups[1].Value; return (w.Length > 6 ? w.Substring(w.Length - 6) : w) + " sk"; }
            if (s.Contains("as extra")) return "s extra";
            if (s.Contains("spell damage")) return "spell da";
            if (s.Contains("increased physical damage")) return "d phys";
            if (Regex.IsMatch(s, @"increased (fire|cold|lightning|chaos|elemental) damage")) return "INC:" + elem(s);
            if (s.Contains("maximum life")) return "um life";
            if (s.Contains("maximum mana")) return "um mana";
            if (s.Contains("energy shield recharge")) return "ld rech";
            if (s.Contains("energy shield")) return "[md] energy";
            if (s.Contains("movement speed")) return "mov";
            if (s.Contains("attack speed")) return "ck sp";
            if (s.Contains("cast speed")) return "cast sp";
            if (s.Contains("spirit")) return "spirit";
            if (s.Contains("evasion")) return "[od] evasion";
            if (s.Contains("armour")) return "[od] armour";
            if (s.Contains("strength")) return "to str";
            if (s.Contains("dexterity")) return "to dex";
            if (s.Contains("intelligence")) return "to int";
            if (s.Contains("rarity")) return "rarity";
            if (s.Contains("critical")) return "[do] crit";
            if (s.Contains("mana regeneration")) return "mana reg";
            if (s.Contains("life regeneration")) return "life reg";
            if (s.Contains("stun threshold")) return "stun thr";
            if (s.Contains("block")) return "block";
            if (s.Contains("projectile speed")) return "ile sp";
            if (s.Contains("accuracy")) return "accur";
            if (s.Contains("allies in your presence")) return "allies";
            if (s.StartsWith("minions")) return "minions";
            if (s.Contains("light radius")) return null;
            // Autre : les 2 premiers mots significatifs
            List<string> words = new List<string>();
            foreach (string w in Regex.Split(Regex.Replace(s, @"[^a-z ]", " "), @"\s+"))
                if (w.Length > 2 && w != "to" && w != "increased" && w != "reduced" && w != "adds" && w != "the" && w != "of" && w != "with") words.Add(w);
            if (words.Count == 0) return null;
            string f = words.Count > 1 ? words[0] + " " + words[1] : words[0];
            return f.Length > 12 ? f.Substring(0, 12) : f;
        }

        // Assemble les morceaux (déjà triés par importance) en une alternative "a|b|…" de longueur max maxLen
        public static string Join(List<string> frags, int maxLen)
        {
            List<string> order = new List<string>(); // clés dans l'ordre d'apparition (groupes compris)
            Dictionary<string, List<string>> groups = new Dictionary<string, List<string>>();
            List<string> result = null;
            string best = "";
            foreach (string f in frags)
            {
                if (f == null) continue;
                string key = f, val = null;
                int c = f.IndexOf(':');
                if (c == 3) { key = f.Substring(0, 3); val = f.Substring(4); }
                if (!groups.ContainsKey(key)) { groups[key] = new List<string>(); order.Add(key); }
                if (val != null && !groups[key].Contains(val)) groups[key].Add(val);
                result = new List<string>();
                foreach (string k in order) result.Add(Render(k, groups[k]));
                string s = string.Join("|", result.ToArray());
                if (s.Length > maxLen) break;
                best = s;
            }
            return best;
        }
        static string Render(string key, List<string> vals)
        {
            string alt = vals.Count == 1 ? vals[0] : "(" + string.Join("|", vals.ToArray()) + ")";
            switch (key)
            {
                case "RES": return alt + " res";
                case "ATT": return alt + @"\w+ d\w+ to at";
                case "LOC": return @"\d " + alt + @"\w+ da";
                case "INC": return "d " + alt + @"\w* da";
            }
            return key;
        }

        // Classe d'objet ("Item Class: Staves" → "stav") d'après le dernier mot de la base
        public static string WeaponClass(string baseName)
        {
            string bn = (baseName ?? "").ToLowerInvariant().Trim();
            if (bn == "ethereal blade") return "dag"; // dague, malgré le "Blade"
            string[] w = bn.Split(' ');
            switch (w[w.Length - 1])
            {
                case "bow": return "bow";
                case "crossbow": return "cr";
                case "quiver": return "qui";
                case "staff": return "stav";
                case "quarterstaff": return "qua";
                case "wand": return "wa";
                case "sceptre": return "sc";
                case "focus": return "foc";
                case "talisman": return "tali";
                case "spear": return "spe";
                case "shield": case "targe": return "shi";
                case "buckler": return "buc";
                case "mace": case "hammer": case "maul": case "club": return "(one|two) hand mac";
                case "sword": case "blade": case "sabre": case "broadsword": case "scimitar": case "shortsword": case "falchion": case "cutlass": case "messer":
                case "greatsword": case "claymore": case "longsword": case "greatblade": return "(one|two) hand sw";
                case "axe": case "hatchet": case "cleaver": return "(one|two) hand ax";
                case "claw": return "cla";
                case "dagger": case "knife": case "shank": case "breaker": case "dirk": case "cinquedea": return "dag";
                case "trap": return "trap";
                case "flail": return "fla";
            }
            return null;
        }
        public static string ArmourClass(string slot)
        {
            switch (slot)
            {
                case "Helm": return "he";
                case "BodyArmour": return "bod";
                case "Gloves": return "gl";
                case "Boots": return "boo";
                case "Belt": return "be";
                case "Amulet": return "am";
                case "Ring": return "ri";
            }
            return null;
        }
        // Base à chercher chez le vendor : sans les préfixes Runeforged / Runemastered
        public static string BaseForSearch(string b)
        {
            return Regex.Replace(b ?? "", @"^(Runeforged|Runemastered)\s+", "", RegexOptions.IgnoreCase).Trim().ToLowerInvariant();
        }
    }

    public class MainForm : Form
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        const int WM_HOTKEY = 0x0312;
        const uint MOD_ALT = 1, MOD_CTRL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;

        static readonly Color Bg = Color.FromArgb(18, 18, 22);
        static readonly Color Panel2 = Color.FromArgb(28, 28, 34);
        static readonly Color Fg = Color.FromArgb(230, 228, 222);
        static readonly Color Dim = Color.FromArgb(130, 128, 122);
        static readonly Color Gold = Color.FromArgb(214, 178, 96);
        static readonly Color Green = Color.FromArgb(110, 190, 120);
        static readonly Color Red = Color.FromArgb(220, 100, 90);
        static readonly Color Blue = Color.FromArgb(110, 160, 220);

        readonly string baseDir;
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        GuideData guide;
        Settings settings;
        RunState state;

        readonly Stopwatch sw = new Stopwatch();
        long elapsedBase;
        readonly Timer uiTimer = new Timer();

        // ---------- Lecture de Client.txt (lecture seule, nouvelles lignes uniquement) ----------
        readonly Timer logTimer = new Timer();
        string logPath;          // fichier effectivement suivi (null = inactif)
        long logOffset;
        string logRemainder = "";
        int playerLevel;         // niveau réel (0 = inconnu)
        int areaLevel;           // niveau de la zone actuelle
        string areaCode = "", areaName = "";
        bool logInit;            // true pendant la lecture initiale (pas d'avance auto)

        static readonly System.Text.RegularExpressions.Regex reArea =
            new System.Text.RegularExpressions.Regex("Generating level (\\d+) area \"([^\"]+)\"");
        static readonly System.Text.RegularExpressions.Regex reScene =
            new System.Text.RegularExpressions.Regex("\\[SCENE\\] Set Source \\[([^\\]]+)\\]");
        static readonly System.Text.RegularExpressions.Regex reLevel =
            new System.Text.RegularExpressions.Regex(": (.+?) \\(([^)]+)\\) is now level (\\d+)");

        static readonly string[] DefaultLogPaths = {
            @"C:\Program Files (x86)\Steam\steamapps\common\Path of Exile 2\logs\Client.txt",
            @"C:\Program Files (x86)\Grinding Gear Games\Path of Exile 2\logs\Client.txt",
            @"C:\Program Files\Grinding Gear Games\Path of Exile 2\logs\Client.txt",
            @"C:\Program Files\Steam\steamapps\common\Path of Exile 2\logs\Client.txt"
        };

        string FindLogPath()
        {
            if (!string.IsNullOrEmpty(settings.clientTxtPath)) return File.Exists(settings.clientTxtPath) ? settings.clientTxtPath : null;
            foreach (string p in DefaultLogPaths) if (File.Exists(p)) return p;
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed) continue;
                    string[] tries = {
                        Path.Combine(d.RootDirectory.FullName, @"SteamLibrary\steamapps\common\Path of Exile 2\logs\Client.txt"),
                        Path.Combine(d.RootDirectory.FullName, @"Steam\steamapps\common\Path of Exile 2\logs\Client.txt"),
                        Path.Combine(d.RootDirectory.FullName, @"Games\Path of Exile 2\logs\Client.txt")
                    };
                    foreach (string p in tries) if (File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        static FileStream OpenShared(string path)
        {
            // Le jeu garde le fichier ouvert : partage lecture/écriture obligatoire.
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        void StartLog()
        {
            logTimer.Stop();
            logPath = null; logRemainder = "";
            if (!settings.logEnabled) { RefreshView(); return; }
            string p = FindLogPath();
            if (p == null) { RefreshView(); return; }
            try
            {
                using (FileStream fs = OpenShared(p))
                {
                    // Lecture initiale de la fin du fichier (le fichier peut faire des centaines de Mo)
                    long len = fs.Length;
                    long start = Math.Max(0, len - 8 * 1024 * 1024);
                    fs.Seek(start, SeekOrigin.Begin);
                    byte[] buf = new byte[len - start];
                    int read = 0;
                    while (read < buf.Length) { int n = fs.Read(buf, read, buf.Length - read); if (n <= 0) break; read += n; }
                    string text = Encoding.UTF8.GetString(buf, 0, read);
                    logInit = true;
                    foreach (string line in text.Split('\n')) HandleLogLine(line.TrimEnd('\r'));
                    logInit = false;
                    logOffset = start + read;
                }
                logPath = p;
                logTimer.Start();
            }
            catch { logPath = null; }
            RefreshView();
        }

        void PollLog()
        {
            if (logPath == null) return;
            try
            {
                using (FileStream fs = OpenShared(logPath))
                {
                    long len = fs.Length;
                    if (len < logOffset) { logOffset = 0; logRemainder = ""; } // fichier vidé/recréé
                    if (len == logOffset) return;
                    fs.Seek(logOffset, SeekOrigin.Begin);
                    byte[] buf = new byte[Math.Min(len - logOffset, 4 * 1024 * 1024)];
                    int read = fs.Read(buf, 0, buf.Length);
                    if (read <= 0) return;
                    logOffset += read;
                    string text = logRemainder + Encoding.UTF8.GetString(buf, 0, read);
                    int lastNl = text.LastIndexOf('\n');
                    if (lastNl < 0) { logRemainder = text; return; }
                    logRemainder = text.Substring(lastNl + 1);
                    foreach (string line in text.Substring(0, lastNl).Split('\n')) HandleLogLine(line.TrimEnd('\r'));
                }
            }
            catch { /* fichier momentanément indisponible : on réessaie au prochain tick */ }
        }

        void HandleLogLine(string line)
        {
            if (line.Length == 0) return;
            System.Text.RegularExpressions.Match m;
            if (line.IndexOf("Generating level", StringComparison.Ordinal) >= 0 && (m = reArea.Match(line)).Success)
            {
                string prevCode = areaCode;
                areaLevel = int.Parse(m.Groups[1].Value);
                areaCode = m.Groups[2].Value;
                if (state.areaLevels == null) state.areaLevels = new Dictionary<string, int>();
                if (!IsTownCode(areaCode)) state.areaLevels[areaCode] = areaLevel;
                areaName = "";
                // Nouveau perso : The Riverbank alors que le guide est au tout début → level 1,
                // et le prochain perso qui monte de niveau devient le perso suivi.
                if (areaCode == "G1_1" && state.act == 0 && state.step <= 1)
                {
                    playerLevel = 1;
                    settings.characterName = "";
                }
                if (!logInit)
                {
                    if (collapsed) SetCollapsed(false); // se déplie tout seul en changeant de zone
                    OnZoneEntered(prevCode, areaCode);
                }
                return;
            }
            if (line.IndexOf("[SCENE] Set Source", StringComparison.Ordinal) >= 0 && (m = reScene.Match(line)).Success)
            {
                string n = m.Groups[1].Value;
                if (n != "(null)" && n != "(unknown)")
                {
                    areaName = n;
                    if (!logInit)
                    {
                        ZoneRec z = CurZoneRec();
                        if (z != null && z.code == areaCode && z.name != n) { z.name = n; SaveHistory(); }
                        RefreshView();
                    }
                }
                return;
            }
            if (line.IndexOf("is now level", StringComparison.Ordinal) >= 0 && (m = reLevel.Match(line)).Success)
            {
                string name = m.Groups[1].Value.Trim();
                int lvl = int.Parse(m.Groups[3].Value);
                if (string.IsNullOrEmpty(settings.characterName))
                {
                    if (logInit) { playerLevel = lvl; return; } // dernier perso vu, sans le verrouiller
                    settings.characterName = name;
                }
                if (name != settings.characterName) return;     // ignore les membres du groupe
                playerLevel = lvl;
                if (!logInit) { RefreshView(); SaveAll(); }
            }
        }

        static bool IsTownCode(string code) { return code != null && code.EndsWith("_town", StringComparison.OrdinalIgnoreCase); }

        static bool CodeMatches(Step s, string code)
        {
            if (string.IsNullOrEmpty(s.code) || string.IsNullOrEmpty(code)) return false;
            foreach (string c in s.code.Split('|')) if (string.Equals(c.Trim(), code, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void OnZoneEntered(string prevCode, string code)
        {
            // Rappels d'arme : on mémorise le niveau en QUITTANT une ville
            if (IsTownCode(prevCode) && !IsTownCode(code) && playerLevel > 0) state.lastTownLevel = playerLevel;

            // Début de run : le chrono démarre en entrant dans The Riverbank
            if (code == "G1_1" && state.act == 0 && state.step == 0 && !sw.IsRunning && Elapsed() == 0) sw.Start();
            // Reprise auto : changer de zone de campagne (Acts 1-4) relance le chrono, sauf pause manuelle
            else if (!sw.IsRunning && !manualPause && Regex.IsMatch(code ?? "", @"^G[1-4]_")) sw.Start();

            TrackZone(code);
            GemsOnZone();
            EquipOnZone();
            // Nouvelle zone : retour sur l'onglet CAMPAGNE (ce qui a été vu dans l'onglet BUILD est marqué comme vu)
            if (tabBuild) { state.gemAck = GemLevel(); state.equipAck = BuildLvl(); state.gemDeltaZones = 0; state.equipDeltaZones = 0; tabBuild = false; }

            Step cur = guide.acts[state.act].steps[state.step];
            if (!CodeMatches(cur, code)) FollowZone(code);
            RefreshView();
            SaveAll();
        }

        // Suit la zone où l'on vient d'entrer :
        //  1) si le guide était revenu en arrière et qu'on retourne dans la zone de l'étape la plus avancée → on y revient ;
        //  2) sinon, avance vers la prochaine étape de cette zone (depuis l'étape la plus avancée). Une ville ne fait
        //     avancer que si c'est l'étape suivante (hors optionnelles) : un aller-retour pour vendre ne saute rien ;
        //  3) sinon, si on revient dans une zone d'une des 5 étapes précédentes (même Act, hors étapes de ville,
        //     ex. Freythorn ou Farmlands → retour aux Hunting Grounds) → le guide revient sur cette étape en se souvenant
        //     d'où il était. Pas depuis une étape de ville : on traverse souvent une ancienne zone pour aller plus loin.
        bool HasFar() { return state.farAct >= 0 && state.farAct < guide.acts.Count && state.farStep >= 0 && state.farStep < guide.acts[state.farAct].steps.Count; }
        void ClearFar() { state.farAct = -1; state.farStep = -1; }

        void FollowZone(string code)
        {
            bool town = IsTownCode(code);
            bool far = HasFar() && (state.farAct > state.act || (state.farAct == state.act && state.farStep > state.step));
            if (!far) ClearFar();
            int baseA = far ? state.farAct : state.act, baseS = far ? state.farStep : state.step;

            // 1) retour à l'étape la plus avancée
            if (far && CodeMatches(guide.acts[baseA].steps[baseS], code))
            {
                state.act = baseA; state.step = baseS; ClearFar();
                return;
            }

            // 2) en avant depuis l'étape la plus avancée
            int a = baseA, s = baseS, jumps = 0;
            while (jumps < 6)
            {
                s++; jumps++;
                if (s >= guide.acts[a].steps.Count) { a++; s = 0; if (a >= guide.acts.Count) break; }
                Step st = guide.acts[a].steps[s];
                if (CodeMatches(st, code))
                {
                    state.act = baseA; state.step = baseS;
                    for (int i = 0; i < jumps; i++) Go(1); // Go() enregistre les temps d'Act au passage
                    return;
                }
                if (town && st.type != "optional") break;
            }

            // 3) en arrière : zone revisitée juste avant (pas pour une ville)
            if (town || IsTown(guide.acts[state.act].steps[state.step])) return;
            for (int back = 1, bs = state.step - 1; back <= 5 && bs >= 0; back++, bs--)
            {
                Step st = guide.acts[state.act].steps[bs];
                if (IsTown(st)) continue; // on peut repasser par la ville (ex. Farmlands → retour aux Hunting Grounds)
                if (CodeMatches(st, code))
                {
                    if (!far) { state.farAct = state.act; state.farStep = state.step; }
                    state.step = bs;
                    return;
                }
            }
        }

        // Multiplicateur d'XP (formule de GuyThatDies, valable jusqu'au level 65) :
        // ((level + 5) / (level + 5 + écart effectif^2,5))^1,3 ; écart effectif = levels hors du seuil (3 + 1 par tranche de 16 levels)
        static double XpMultiplier(int player, int area)
        {
            if (player <= 0 || area <= 0) return 1;
            int thr = 3 + player / 16;
            int diff = Math.Max(Math.Abs(player - area) - thr, 0);
            if (diff == 0) return 1;
            return Math.Pow((player + 5.0) / (player + 5.0 + Math.Pow(diff, 2.5)), 1.3);
        }

        void ChooseLogFile()
        {
            OpenFileDialog d = new OpenFileDialog();
            d.Title = L("Choisir Client.txt (dossier logs de Path of Exile 2)", "Choose Client.txt (Path of Exile 2 logs folder)");
            d.Filter = L("Client.txt|Client.txt|Fichiers texte|*.txt", "Client.txt|Client.txt|Text files|*.txt");
            string cur = logPath ?? FindLogPath();
            if (cur != null) d.InitialDirectory = Path.GetDirectoryName(cur);
            if (d.ShowDialog(this) == DialogResult.OK)
            {
                settings.clientTxtPath = d.FileName;
                settings.logEnabled = true;
                SaveAll();
                StartLog();
            }
        }

        float k = 1f; // facteur DPI
        int S(float px) { return (int)Math.Round(px * k); }

        Label lblZoneTime, hdrGems, btnGems, btnCopy, btnCopyA, btnCopyB, btnCopyR, btnMap, hdrEquip;
        void CopyVendorRow(string prefix)
        {
            for (int i = 0; i < lblVendor.Rows.Count; i++)
                if (lblVendor.Rows[i].Key.StartsWith(prefix))
                {
                    try { Clipboard.SetText(lblVendor.Rows[i].Value); lblVendor.MarkCopied(i); } catch { }
                    return;
                }
        }
        RichView lblGems, lblEquip, lblBuildInfo;
        Label lblNotif;
        bool tabBuild; // onglet affiché : false = CAMPAGNE, true = BUILD
        Label lblAct, lblTimer, lblZone, lblTitle, lblNext, lblBonus, lblActTime, lblLevel, lblWeapon, lblXp, lblXpWhy;
        Label hdrXp, hdrRoute, hdrObj, hdrLayout;
        RichView lblText, lblRoute;
        LayoutStrip lblLayout; LayoutPopup layoutPopup;
        Label hdrVendor; VendorRows lblVendor;
        static readonly Color LayoutBg = Color.FromArgb(34, 27, 46);
        static readonly Color VendorBg = Color.FromArgb(18, 38, 40);
        static readonly Color RouteBg = Color.FromArgb(22, 36, 58), XpBg = Color.FromArgb(24, 36, 28), ObjBg = Color.FromArgb(26, 24, 22);
        static readonly Color Zone = Color.FromArgb(130, 190, 255), Orange = Color.FromArgb(240, 140, 80);
        static readonly Color Hot = Color.FromArgb(255, 165, 40), EquipCol = Color.FromArgb(200, 185, 140);
        Label lblLock, btnPrev, btnNext, btnTimer, btnMenu, btnFold;
        bool collapsed; int expandedH;

        // Replie l'overlay sur sa seule barre du haut (ou le déplie)
        void SetCollapsed(bool c)
        {
            if (c == collapsed) return;
            if (c)
            {
                expandedH = Height;
                collapsed = true;
                layoutPopup.Hide();
                foreach (Control x in dockOrder) if (x != pnlTop) x.Visible = false;
                MinimumSize = new Size(S(240), 0);
                Height = pnlTop.Height + Padding.Vertical;
                btnFold.Text = "▼";
            }
            else
            {
                collapsed = false;
                foreach (Control x in dockOrder) x.Visible = true;
                lblActTime.Visible = settings.showActTime;
                lblNext.Visible = settings.showNext;
                MinimumSize = new Size(S(240), S(140));
                if (expandedH > 0) Height = expandedH;
                btnFold.Text = "▲";
                RefreshView();
            }
        }
        NotifyIcon tray;

        // ---------- Mise à jour (uniquement sur clic, depuis les GitHub Releases ; aucun échange avec le jeu) ----------
        public const string AppVersion = "1.0.5";
        const string UpdateRepo = "Gaefourn/Poe2leveling";
        static readonly string[] UpdateFiles = { "PoE2Guide.exe", "guide.json", "guide.en.json", "gems.tsv" };
        bool updating;

        void CheckUpdate()
        {
            if (updating) return;
            updating = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string msg = null; string tag = null; Dictionary<string, string> urls = null;
                try
                {
                    System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; // TLS 1.2
                    using (System.Net.WebClient wc = new System.Net.WebClient())
                    {
                        wc.Headers.Add("User-Agent", "PoE2Guide-updater");
                        wc.Encoding = Encoding.UTF8;
                        string json = wc.DownloadString("https://api.github.com/repos/" + UpdateRepo + "/releases/latest");
                        Dictionary<string, object> rel = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                        tag = Convert.ToString(rel["tag_name"]);
                        urls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (object o in (object[])rel["assets"])
                        {
                            Dictionary<string, object> a = (Dictionary<string, object>)o;
                            urls[Convert.ToString(a["name"])] = Convert.ToString(a["browser_download_url"]);
                        }
                    }
                }
                catch (Exception ex) { msg = L("Impossible de vérifier les mises à jour :\n", "Could not check for updates:\n") + ex.Message; }
                BeginInvoke((MethodInvoker)delegate { updating = false; OnUpdateInfo(msg, tag, urls); });
            });
        }

        static Version ParseVer(string s)
        {
            try { return new Version(s.TrimStart('v', 'V')); } catch { return new Version(0, 0); }
        }

        void OnUpdateInfo(string err, string tag, Dictionary<string, string> urls)
        {
            if (err != null) { MessageBox.Show(this, err, "PoE2 Guide"); return; }
            if (ParseVer(tag) <= ParseVer(AppVersion))
            { MessageBox.Show(this, L("Tu as déjà la dernière version (", "You already have the latest version (") + AppVersion + ").", "PoE2 Guide"); return; }
            if (!urls.ContainsKey("PoE2Guide.exe"))
            { MessageBox.Show(this, L("La version ", "Version ") + tag + L(" existe mais n'a pas de PoE2Guide.exe.", " exists but has no PoE2Guide.exe."), "PoE2 Guide"); return; }
            if (MessageBox.Show(this, L("Nouvelle version ", "New version ") + tag + L(" (tu as ", " (you have ") + AppVersion + L(").\nTélécharger et redémarrer l'app ?\n\nTes réglages, ton run et ton historique sont conservés.", ").\nDownload and restart the app?\n\nYour settings, run and history are kept."),
                "PoE2 Guide", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            updating = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string e2 = null;
                try
                {
                    using (System.Net.WebClient wc = new System.Net.WebClient())
                    {
                        wc.Headers.Add("User-Agent", "PoE2Guide-updater");
                        foreach (string f in UpdateFiles)
                            if (urls.ContainsKey(f)) wc.DownloadFile(urls[f], Path.Combine(baseDir, f + ".new"));
                    }
                }
                catch (Exception ex) { e2 = L("Téléchargement échoué :\n", "Download failed:\n") + ex.Message; }
                BeginInvoke((MethodInvoker)delegate { updating = false; ApplyUpdate(e2); });
            });
        }

        void ApplyUpdate(string err)
        {
            if (err != null)
            {
                foreach (string f in UpdateFiles) { try { File.Delete(Path.Combine(baseDir, f + ".new")); } catch { } }
                MessageBox.Show(this, err, "PoE2 Guide"); return;
            }
            try
            {
                string exe = Application.ExecutablePath;
                foreach (string f in UpdateFiles)
                {
                    string nw = Path.Combine(baseDir, f + ".new");
                    if (!File.Exists(nw)) continue;
                    string cur = Path.Combine(baseDir, f);
                    if (string.Equals(f, "PoE2Guide.exe", StringComparison.OrdinalIgnoreCase)) cur = exe;
                    string old = cur + ".old";
                    if (File.Exists(old)) File.Delete(old);
                    if (File.Exists(cur)) File.Move(cur, old); // Windows autorise à renommer l'exe en cours d'exécution
                    File.Move(nw, cur);
                }
                SaveAll();
                IntPtr game = FindWindow(null, GameTitle);
                if (game != IntPtr.Zero) SetForegroundWindow(game);
                Process.Start(new ProcessStartInfo(exe, "--wait " + Process.GetCurrentProcess().Id));
                Close();
            }
            catch (Exception ex) { MessageBox.Show(this, L("Installation de la mise à jour échouée :\n", "Installing the update failed:\n") + ex.Message, "PoE2 Guide"); }
        }

        void CleanupOldFiles()
        {
            foreach (string f in Directory.GetFiles(baseDir, "*.old")) { try { File.Delete(f); } catch { } }
        }

        public MainForm()
        {
            baseDir = AppDomain.CurrentDomain.BaseDirectory;
            CleanupOldFiles();
            settings = LoadJson<Settings>("settings.json") ?? new Settings();
            if (settings.version < 2)
            {
                // v2 : overlay uniquement, déverrouillé par défaut, sans raccourcis Ctrl+PgUp/PgDn/End/Home/Insert
                settings.overlayLocked = false;
                foreach (string old in new string[] { "Ctrl+PageDown", "Ctrl+PageUp", "Ctrl+End" })
                {
                    if (settings.hotkeyNext == old) settings.hotkeyNext = "";
                    if (settings.hotkeyPrev == old) settings.hotkeyPrev = "";
                    if (settings.hotkeyTimer == old) settings.hotkeyTimer = "";
                }
                settings.version = 2;
            }
            bool migrateV3 = settings.version < 3;
            if (migrateV3)
            {
                // v3 : route + détours affichés → overlay plus opaque et plus haut
                if (settings.overlayOpacity <= 0.85) settings.overlayOpacity = 0.95;
                settings.version = 3;
            }
            state = LoadJson<RunState>("state.json") ?? new RunState();
            elapsedBase = state.elapsedMs;
            history = LoadJson<History>("historique.json") ?? new History();
            ComputeBest();

            using (Graphics gr = CreateGraphics()) k = gr.DpiX / 96f;
            if (migrateV3 && settings.oh > 0 && settings.oh < S(580)) settings.oh = S(580);
            if (settings.version < 4)
            {
                // v4 : carte de layout en bas → overlay un peu plus haut (sans dépasser l'écran)
                int maxH = Screen.PrimaryScreen.WorkingArea.Height - S(40);
                if (settings.oh > 0 && settings.oh < S(760)) settings.oh = Math.Min(S(760), maxH);
                settings.version = 4;
            }
            Text = "PoE2 Guide";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            BackColor = Bg;
            ForeColor = Fg;
            Font = new Font("Segoe UI", settings.fontSize);
            BuildUi();
            BuildTray();
            ApplyMode();
            LoadGuide(false);

            focusTimer.Interval = 300;
            focusTimer.Tick += delegate { CheckGameFocus(); };
            focusTimer.Start();

            ghostTimer.Interval = 60;
            ghostTimer.Tick += delegate { CheckGhost(); };
            ghostTimer.Start();

            uiTimer.Interval = 200;
            uiTimer.Tick += delegate { UpdateTimer(); };
            uiTimer.Start();

            logTimer.Interval = 500;
            logTimer.Tick += delegate { PollLog(); };
            StartLog();

            FormClosing += delegate { SaveAll(); tray.Visible = false; tray.Dispose(); };
        }

        void BuildTray()
        {
            tray = new NotifyIcon();
            try { tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { tray.Icon = SystemIcons.Application; }
            tray.Text = "PoE2 Guide (overlay)";
            ContextMenuStrip tm = new ContextMenuStrip();
            tm.Items.Add(PoeMenuRenderer.Title("PoE2 Guide"));
            tm.Items.Add(L("Afficher / masquer l'overlay (jeu fermé)", "Show / hide the overlay (game closed)"), null, delegate { forceShow = !forceShow; CheckGameFocus(); });
            tm.Items.Add(L("Replacer l'overlay à l'écran", "Move the overlay back on screen"), null, delegate { forceShow = true; ResetPosition(); CheckGameFocus(); });
            tm.Items.Add(L("Quitter PoE2 Guide", "Quit PoE2 Guide"), null, delegate { Close(); });
            StyleMenu(tm);
            tray.ContextMenuStrip = tm;
            tray.DoubleClick += delegate { forceShow = !forceShow; CheckGameFocus(); };
            tray.Visible = true;
        }

        void ResetPosition()
        {
            settings.ox = -1; settings.oy = -1; settings.ow = 0; settings.oh = 0;
            settings.overlayLocked = false;
            ApplyGeometry();
            Show();
            RefreshView();
            SaveAll();
        }

        static bool IsOnScreen(int x, int y)
        {
            foreach (Screen s in Screen.AllScreens)
                if (s.WorkingArea.Contains(x + 20, y + 20)) return true;
            return false;
        }

        // ---------- UI ----------
        Label MkLabel(float sizeDelta, FontStyle style, Color color, DockStyle dock)
        {
            Label l = new Label();
            l.Dock = dock;
            l.ForeColor = color;
            l.BackColor = Color.Transparent;
            l.Font = new Font("Segoe UI", Math.Max(7f, settings.fontSize + sizeDelta), style);
            l.AutoSize = false;
            l.Padding = new Padding(S(10), S(2), S(10), S(2));
            return l;
        }

        RichView MkRich(float sizeDelta, FontStyle style, Color fore, Color back)
        {
            RichView r = new RichView();
            r.Dock = DockStyle.Top;
            r.ForeColor = fore;
            r.BackColor = back;
            r.Font = new Font("Segoe UI", Math.Max(7f, settings.fontSize + sizeDelta), style);
            return r;
        }

        // Couleurs des mots-clés : récompenses en or, dangers / skips en orange, zones en bleu
        Control[] dockOrder;
        GuideData rulesFor;
        List<string> zoneNames = new List<string>();

        // En-tête de bloc (EXP / SORTIE / OBJECTIFS)
        Label MkHeader(string text, Color back, Color fore)
        {
            Label h = MkLabel(-3, FontStyle.Bold, fore, DockStyle.Top);
            h.Text = text;
            h.BackColor = back;
            h.Height = S(settings.fontSize * 1.9f);
            h.TextAlign = ContentAlignment.BottomLeft;
            h.Padding = new Padding(S(10), S(4), S(10), 0);
            AddTopLine(h, fore);
            return h;
        }
        // Ligne de séparation en haut d'un bloc (le fond de l'overlay est transparent)
        void AddTopLine(Control c, Color col)
        {
            c.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Color.FromArgb(col.R * 3 / 4, col.G * 3 / 4, col.B * 3 / 4), Math.Max(1, S(1))))
                    e.Graphics.DrawLine(p, S(6), 0, c.Width - S(6), 0);
            };
        }

        // Fond transparent : la couleur KeyBg n'est pas dessinée (on voit le jeu au travers).
        // Déverrouillé : seul un cadre fin reste visible autour, pour attraper les bords et redimensionner.
        static readonly Color KeyBg = Color.FromArgb(3, 1, 4);
        static readonly Color FrameBg = Color.FromArgb(90, 70, 25);
        int bodyMode = -1;
        void ApplyBodyBg(bool unlocked)
        {
            int mode = unlocked ? 1 : 0;
            if (mode == bodyMode) return;
            bodyMode = mode;
            TransparencyKey = KeyBg;
            BackColor = unlocked ? FrameBg : KeyBg;
            Padding = unlocked ? new Padding(S(5)) : Padding.Empty;
            foreach (Control x in dockOrder) if (x != pnlTop) x.BackColor = KeyBg;
            if (collapsed) Height = pnlTop.Height + Padding.Vertical;
            Invalidate(true);
        }

        void BuildRules()
        {
            if (rulesFor == guide) return;
            rulesFor = guide;
            List<string> zones = new List<string>(new string[] { "Lightless Passage", "Well of Souls", "Heart of Keth", "Blackrib Pit", "Dais of Reckoning", "Areagne's Hut", "Una's Home", "Tree of Souls" });
            foreach (Act a in guide.acts)
                foreach (Step s in a.steps)
                    if (!string.IsNullOrEmpty(s.zone) && !zones.Contains(s.zone)) zones.Add(s.zone);
            zones.Sort(delegate(string x, string y) { return y.Length.CompareTo(x.Length); });
            List<string> esc = new List<string>();
            foreach (string z in zones) esc.Add(Regex.Escape(z));
            Regex zoneRx = new Regex(string.Join("|", esc.ToArray()));
            Regex reward = new Regex(@"(Level \d+ )?(Skill|Spirit) Gems?( garantie)?|Uncut Support Gem( \(T\d\))?|\d+ Passive Skill Points|\+\d+%? (Maximum )?[A-Z][a-z]+( Resistance)?|Charm Slot|Artificer's Orbs?|Salvage Bench|Sapphire Charm|Lesser \w+ Rune|Movement Speed|Amulets?\b|Iron Ring|Lazuli Ring");
            Regex danger = new Regex(@"\b(SKIP|[Ss]kip|ARRÊTE[^.]*|AVANT|AU MOINS|PAS|Attention|mortels?|dangereuse|fait mal|LAISSE|TOUS|Low Life|STOP[^.]*|BEFORE|AT LEAST|NOT|DON'T|Careful|deadly|dangerous|hits hard|LEAVE|ALL)\b");
            Regex nav = new Regex(@"\b(Portal|Waypoint|Checkpoint|Desert Map|Elevator)\b");
            zoneNames = zones;
            foreach (RichView r in new RichView[] { lblText, lblRoute })
            {
                r.Rules.Clear();
                if (r != lblRoute) r.Rules.Add(new KeyValuePair<Regex, Color>(zoneRx, Zone));
                r.Rules.Add(new KeyValuePair<Regex, Color>(new Regex("→|➜"), Gold));
                r.Rules.Add(new KeyValuePair<Regex, Color>(nav, Green));
                r.Rules.Add(new KeyValuePair<Regex, Color>(reward, Gold));
                r.Rules.Add(new KeyValuePair<Regex, Color>(danger, Orange));
                r.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^♦ Build ?:"), Color.FromArgb(150, 200, 230)));
                r.Invalidate2();
            }
        }

        // Petit bouton cliquable (Label : ne prend jamais le focus)
        Label MkIcon(string text, string tip, DockStyle dock, EventHandler onClick)
        {
            Label b = new Label();
            b.Text = text;
            b.Dock = dock;
            b.AutoSize = false;
            b.Width = S(30);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.ForeColor = Fg;
            b.BackColor = Color.Transparent;
            b.Font = new Font("Segoe UI Symbol", 11f);
            b.Cursor = Cursors.Hand;
            new ToolTip().SetToolTip(b, tip);
            b.MouseEnter += delegate { b.BackColor = Color.FromArgb(70, 70, 85); };
            b.MouseLeave += delegate { b.BackColor = Color.Transparent; };
            b.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left && onClick != null) onClick(b, EventArgs.Empty); };
            return b;
        }

        static string HkTip(string hk) { return string.IsNullOrEmpty(hk) ? "" : " (" + hk + ")"; }

        void BuildUi()
        {
            // Barre du haut : 🔓 | acte | chrono ◀ ▶ ⏯ ☰
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = S(settings.fontSize * 2.6f);
            top.BackColor = Panel2;
            lblAct = MkLabel(0, FontStyle.Bold, Gold, DockStyle.Fill);
            lblAct.TextAlign = ContentAlignment.MiddleLeft;
            lblAct.Padding = new Padding(S(4), 0, 0, 0);
            lblTimer = MkLabel(0, FontStyle.Bold, Fg, DockStyle.Right);
            lblTimer.Width = S(76);
            lblTimer.Padding = new Padding(0, 0, S(4), 0);
            lblTimer.TextAlign = ContentAlignment.MiddleRight;
            lblTimer.Font = new Font("Consolas", settings.fontSize + 1, FontStyle.Bold);
            lblLock = MkIcon("🔓", L("Verrouiller / déverrouiller la position\nDéverrouillé : glisse l'overlay, coin ↘ pour redimensionner", "Lock / unlock the position\nUnlocked: drag the overlay, ↘ corner to resize"), DockStyle.Left, delegate { ToggleOverlayLock(); });
            lblLock.Font = new Font("Segoe UI Emoji", 10f);
            btnPrev = MkIcon("◀", L("Étape précédente", "Previous step") + HkTip(settings.hotkeyPrev), DockStyle.Right, delegate { Go(-1); });
            btnNext = MkIcon("▶", L("Étape suivante", "Next step") + HkTip(settings.hotkeyNext), DockStyle.Right, delegate { Go(1); });
            btnTimer = MkIcon("▶", L("Play / pause du chrono", "Play / pause the timer") + HkTip(settings.hotkeyTimer) + L("\nIl reprend aussi tout seul au prochain changement de zone (sauf si tu l'as mis en pause)", "\nIt also resumes by itself on the next zone change (unless you paused it)"), DockStyle.Right, delegate { ToggleTimer(); });
            btnTimer.Width = S(20);
            btnTimer.Font = new Font("Segoe UI Symbol", 8f);            btnMenu = MkIcon("☰", L("Menu : étapes, Weapon type, options, quitter…", "Menu: steps, Weapon type, options, quit…"), DockStyle.Right, null);
            btnMenu.MouseClick += delegate(object s, MouseEventArgs e) { ShowMenu(btnMenu, new Point(0, btnMenu.Height)); };
            btnFold = MkIcon("▲", L("Replier l'overlay sur sa barre (pour voir le vendor, le stash…)\nIl se déplie tout seul au prochain changement de zone", "Fold the overlay to its bar (to see the vendor, stash…)\nIt unfolds by itself on the next zone change"), DockStyle.Right, delegate { SetCollapsed(!collapsed); });
            btnFold.Width = S(22);
            btnFold.Font = new Font("Segoe UI Symbol", 8f);
            // Raccourcis souris de la barre (le corps de l'overlay verrouillé laisse passer les clics vers le jeu)
            btnGems = MkIcon("BUILD", L("Onglets : CAMPAGNE (où aller, objectifs) / BUILD (équipement, regex vendor, gems)\n« BUILD ! » en orange = du nouveau à voir dans l'onglet BUILD\nL'overlay revient sur la campagne au prochain changement de zone", "Tabs: CAMPAIGN (where to go, objectives) / BUILD (gear, vendor regexes, gems)\nOrange « BUILD ! » = something new in the BUILD tab\nThe overlay goes back to the campaign on the next zone change"), DockStyle.Right, delegate { SetTab(!tabBuild); });
            btnMap = MkIcon("🗺", L("Agrandir le layout de la zone", "Enlarge the zone layout"), DockStyle.Right, delegate
            {
                if (lblLayout.Images.Count == 0) return;
                if (layoutPopup.Visible) { layoutPopup.Hide(); return; }
                layoutShownIdx = 0; layoutPopup.ShowImages(lblLayout.Images, 0, Bounds);
            });
            btnCopy = MkIcon("⚔", L("Copier la regex ARMES (puis Ctrl+V dans la recherche du vendor)", "Copy the WEAPONS regex (then Ctrl+V in the vendor search)"), DockStyle.Right, delegate { CopyVendorRow(L("Armes", "Weapons")); });
            btnCopyA = MkIcon("🛡", L("Copier la regex ARMURE (puis Ctrl+V dans la recherche du vendor)\nType de défense : menu ☰ → Défense", "Copy the ARMOUR regex (then Ctrl+V in the vendor search)\nDefence type: menu ☰ → Defence"), DockStyle.Right, delegate { CopyVendorRow(L("Armure", "Armour")); });
            btnCopyB = MkIcon("★", L("Copier la regex BASES DU BUILD : les bases exactes du guide à ton level\n(puis Ctrl+V dans la recherche du vendor)", "Copy the BUILD BASES regex: the guide's exact bases at your level\n(then Ctrl+V in the vendor search)"), DockStyle.Right, delegate { CopyVendorRow("Bases"); });
            btnCopyR = MkIcon("🎯", L("Copier la regex BUILD : armes du build + armure / bijoux, stats utiles au build\n(puis Ctrl+V dans la recherche du vendor)", "Copy the BUILD regex: the build's weapons + armour / jewellery, stats that help the build\n(then Ctrl+V in the vendor search)"), DockStyle.Right, delegate { CopyVendorRow("Build"); });
            foreach (Label b in new Label[] { btnGems, btnCopy, btnCopyA, btnCopyB, btnCopyR, btnMap }) { b.Width = S(24); b.Font = new Font("Segoe UI Emoji", 9f); b.Visible = false; }
            btnCopyB.ForeColor = Hot;
            btnGems.Width = S(62); btnGems.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            // Fill d'abord ; ensuite les derniers ajoutés sont placés le plus à l'extérieur
            top.Controls.Add(lblAct);
            top.Controls.Add(lblLock);
            top.Controls.Add(btnGems);
            top.Controls.Add(btnCopyB);
            top.Controls.Add(btnCopyR);
            top.Controls.Add(btnCopyA);
            top.Controls.Add(btnCopy);
            top.Controls.Add(btnTimer);
            top.Controls.Add(lblTimer);
            top.Controls.Add(btnPrev);
            top.Controls.Add(btnNext);
            top.Controls.Add(btnFold);
            top.Controls.Add(btnMenu);

            lblActTime = MkLabel(-2, FontStyle.Regular, Dim, DockStyle.Top);
            lblActTime.Height = S(settings.fontSize * 2.0f);
            lblActTime.TextAlign = ContentAlignment.MiddleRight;

            lblZone = MkLabel(4, FontStyle.Bold, Blue, DockStyle.Top);
            lblZone.Height = S(settings.fontSize * 3.0f);
            lblZone.TextAlign = ContentAlignment.BottomLeft;
            // Temps passé dans la zone actuelle (ce run) + meilleur temps des runs précédents
            lblZoneTime = MkLabel(-1.5f, FontStyle.Bold, Dim, DockStyle.Right);
            lblZoneTime.TextAlign = ContentAlignment.BottomRight;
            lblZoneTime.Width = S(10);
            new ToolTip().SetToolTip(lblZoneTime, L("Temps passé dans la zone où tu es (tous les passages de ce run)\net meilleur temps des runs précédents. Vert = en avance, rouge = en retard.\nHistorique complet : menu ☰ → Temps.", "Time spent in your current zone (all visits this run)\nand best time from previous runs. Green = ahead, red = behind.\nFull history: menu ☰ → Times."));
            lblZone.Controls.Add(lblZoneTime);

            // Bloc 1 : EXP (verdict + pourquoi + levels)
            hdrXp = MkHeader("EXP", XpBg, Color.FromArgb(120, 170, 125));
            lblXp = MkLabel(1.5f, FontStyle.Bold, Fg, DockStyle.Top);
            lblXp.BackColor = XpBg;
            lblXp.TextAlign = ContentAlignment.MiddleLeft;
            lblXpWhy = MkLabel(-0.5f, FontStyle.Regular, Fg, DockStyle.Top);
            lblXpWhy.BackColor = XpBg;
            lblXpWhy.TextAlign = ContentAlignment.TopLeft;
            lblLevel = MkLabel(-1, FontStyle.Regular, Dim, DockStyle.Top);
            lblLevel.BackColor = XpBg;
            lblLevel.TextAlign = ContentAlignment.TopLeft;

            // Bloc 2 : SORTIE (où aller + zones optionnelles)
            hdrRoute = MkHeader(L("SORTIE", "EXIT"), RouteBg, Color.FromArgb(120, 160, 215));
            lblRoute = MkRich(1.5f, FontStyle.Bold, Color.FromArgb(235, 240, 250), RouteBg);
            lblRoute.Pad = new Padding(S(10), S(2), S(10), S(8));
            lblRoute.ParaGap = S(3);

            // Bloc LAYOUT : vignettes des cartes de layout (layouts\<zone>-N.jpg), clic = agrandir
            // (tout en bas de l'overlay ; l'image prend toute la largeur du bloc)
            hdrLayout = MkHeader("LAYOUT", LayoutBg, Color.FromArgb(180, 155, 220));
            hdrLayout.Dock = DockStyle.Bottom;
            lblLayout = new LayoutStrip();
            lblLayout.Dock = DockStyle.Bottom;
            lblLayout.BackColor = Color.FromArgb(10, 15, 24); // même fond que les cartes → l'image remplit le bloc
            lblLayout.ForeColor = Color.Empty;                 // pas de cadre
            lblLayout.Pad = 0;
            layoutPopup = new LayoutPopup();
            lblLayout.ThumbClicked += delegate(int k)
            {
                if (edgeResized) { edgeResized = false; return; }
                if (layoutPopup.Visible && layoutShownIdx == k) { layoutPopup.Hide(); return; }
                layoutShownIdx = k;
                layoutPopup.ShowImages(lblLayout.Images, k, Bounds);
            };

            // Bloc VENDOR (en ville) : regex de recherche du vendor, clic = copie dans le presse-papiers
            hdrVendor = MkHeader(L("VENDOR  ·  clic = copier la regex", "VENDOR  ·  click = copy the regex"), VendorBg, Color.FromArgb(120, 200, 190));
            hdrVendor.Dock = DockStyle.Top;
            lblVendor = new VendorRows();
            lblVendor.Dock = DockStyle.Top;
            lblVendor.BackColor = VendorBg;
            lblVendor.LabelFont = new Font("Segoe UI", settings.fontSize - 1f, FontStyle.Bold);
            lblVendor.RegexFont = new Font("Consolas", settings.fontSize - 0.5f, FontStyle.Regular);
            lblVendor.LabelColor = Color.FromArgb(120, 200, 190);
            lblVendor.RegexColor = Color.FromArgb(235, 235, 225);
            lblVendor.CopiedColor = Green;
            lblVendor.CopiedText = L("✔ Copié : Ctrl+V dans la recherche du vendor", "✔ Copied: Ctrl+V in the vendor search");
            lblVendor.PadX = S(10); lblVendor.PadY = S(2); lblVendor.Gap = S(5); lblVendor.BtnW = S(26);
            lblVendor.ShowRegex = false;
            lblVendor.RowClicked += delegate(string rx)
            {
                if (edgeResized) { edgeResized = false; return; }
                try { Clipboard.SetText(rx); } catch { }
            };

            // Bloc GEMS : skills + supports du fichier .build suivi, selon le level actuel
            hdrGems = MkHeader("GEMS", ObjBg, Color.FromArgb(150, 200, 230));
            hdrGems.Dock = DockStyle.Top;
            lblGems = MkRich(0f, FontStyle.Bold, Fg, ObjBg);
            lblGems.Dock = DockStyle.Top;
            lblGems.Pad = new Padding(S(10), S(2), S(10), S(6));
            lblGems.ParaGap = S(2);
            lblGems.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^[^:]+:?"), Color.FromArgb(150, 200, 230)));
            lblGems.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"(?<=[:,] )[^,]+"), Color.FromArgb(200, 198, 190)));
            lblGems.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"✦[^,:]+"), Gold));
            lblGems.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^(Prochain|Next).*"), Dim));
            lblGems.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^\s*✎.*"), Dim));
            hdrGems.Visible = lblGems.Visible = false;

            // Bloc ÉQUIPEMENT : objets du fichier .build ; bases mises en avant par le guide = grosses upgrades (orange)
            hdrEquip = MkHeader("GEAR TO AIM AT", ObjBg, EquipCol);
            hdrEquip.Dock = DockStyle.Top;
            lblEquip = MkRich(0f, FontStyle.Bold, Fg, ObjBg);
            lblEquip.Dock = DockStyle.Top;
            lblEquip.Pad = new Padding(S(10), S(2), S(10), S(6));
            lblEquip.ParaGap = S(2);
            lblEquip.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^[^:(]+:"), EquipCol));
            lblEquip.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^★[^(✎]*"), Hot));
            lblEquip.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"\([^)]*\)"), Color.FromArgb(185, 182, 172)));
            lblEquip.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"✎.*$"), Color.FromArgb(130, 190, 180)));
            lblEquip.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^(Prochain|Next).*"), Dim));
            lblEquip.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^↻.*"), Blue));
            hdrEquip.Visible = lblEquip.Visible = false;

            // Onglet BUILD : nom du build, ascendancy, prochain passif
            lblBuildInfo = MkRich(-0.5f, FontStyle.Bold, Fg, ObjBg);
            lblBuildInfo.Pad = new Padding(S(10), S(6), S(10), S(4));
            lblBuildInfo.ParaGap = S(2);
            lblBuildInfo.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"Ascendancy ?:.*$"), Gold));
            lblBuildInfo.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^🌳.*"), Color.FromArgb(150, 200, 150)));
            lblBuildInfo.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^↻.*"), Blue));
            lblBuildInfo.Visible = false;

            // Onglet CAMPAGNE : notification « du nouveau dans l'onglet BUILD » (clic = ouvrir l'onglet)
            lblNotif = MkLabel(-1, FontStyle.Bold, Hot, DockStyle.Top);
            lblNotif.TextAlign = ContentAlignment.MiddleLeft;
            lblNotif.Cursor = Cursors.Hand;
            lblNotif.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) SetTab(true); };
            lblNotif.Visible = false;

            // Bloc 3 : OBJECTIFS (titre + instructions + optionnels dans la zone)
            hdrObj = MkHeader(L("OBJECTIFS", "OBJECTIVES"), ObjBg, Color.FromArgb(200, 170, 110));
            lblTitle = MkLabel(2.5f, FontStyle.Bold, Fg, DockStyle.Top);
            lblTitle.BackColor = ObjBg;
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;

            lblText = MkRich(1.5f, FontStyle.Bold, Fg, ObjBg);
            lblText.Dock = DockStyle.Fill;
            lblText.Pad = new Padding(S(10), S(4), S(10), S(4));
            lblText.Bullet = "• "; lblText.BulletColor = Gold; lblText.ParaGap = S(5);

            // Bas : suite, Weapon, bonus (optionnels)
            lblBonus = MkLabel(-1, FontStyle.Regular, Fg, DockStyle.Bottom);
            lblBonus.Height = S(settings.fontSize * 6.4f);
            lblBonus.BackColor = Panel2;

            lblNext = MkLabel(-1, FontStyle.Regular, Dim, DockStyle.Bottom);
            lblNext.Height = S(settings.fontSize * 7.6f);

            lblWeapon = MkLabel(-1, FontStyle.Regular, Fg, DockStyle.Bottom);
            lblWeapon.Height = S(settings.fontSize * 6.8f);
            lblWeapon.BackColor = Color.FromArgb(34, 30, 24);
            lblWeapon.Cursor = Cursors.Hand;
            AddTopLine(lblWeapon, Gold);
            lblWeapon.MouseUp += delegate(object s, MouseEventArgs e) { ShowWeaponMenu(lblWeapon, e.Location); };

            // Ordre d'ajout : Fill d'abord, puis Bottom/Top de l'intérieur vers l'extérieur
            // De haut en bas : barre, Zone, [EXP], [SORTIE], [OBJECTIFS]
            pnlTop = top;
            // Haut (Top) : index le plus grand = le plus haut. Les blocs BUILD (onglet BUILD) sont entre la barre et la zone :
            // ils ne sont jamais visibles en même temps que les blocs de la campagne.
            dockOrder = new Control[] { lblText, lblTitle, hdrObj, lblRoute, hdrRoute, lblLevel, lblXpWhy, lblXp, hdrXp, lblNotif, lblZone, lblActTime, lblGems, hdrGems, lblVendor, hdrVendor, lblEquip, hdrEquip, lblBuildInfo, top, lblNext, lblWeapon, lblBonus, hdrLayout, lblLayout };
            Controls.AddRange(dockOrder);

            // Clic droit = menu ; overlay déverrouillé : glisser = déplacer, coin bas-droit = redimensionner
            // (pas sur la ligne Weapon ni sur les boutons, qui restent cliquables)
            foreach (Control c in dockOrder)
            {
                if (c == lblWeapon) continue;
                c.MouseUp += OnRightClick;
                if (c != lblLayout && c != lblVendor) c.MouseDown += OnOverlayDrag; // carte et regex restent cliquables
            }
            foreach (Control c in new Control[] { this, top, lblAct, lblTimer, lblZoneTime })
                c.MouseDown += OnOverlayDrag;
            lblAct.MouseUp += OnRightClick;
            lblZoneTime.MouseUp += OnRightClick;
            // Bords de la fenêtre : curseur de redimensionnement + redimensionnement (si déverrouillé)
            HashSet<Control> dragOnes = new HashSet<Control>(new Control[] { top, lblAct, lblTimer, lblZoneTime });
            foreach (Control c in dockOrder) if (c != lblWeapon && c != lblLayout && c != lblVendor) dragOnes.Add(c);
            MouseMove += OnEdgeMove;
            HookEdges(this, dragOnes);
        }

        // ---------- Overlay en jeu ----------
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        const int WM_NCLBUTTONDOWN = 0xA1, HTCAPTION = 2, HTBOTTOMRIGHT = 17;
        const string GameTitle = "Path of Exile 2";

        Control pnlTop;
        readonly Timer focusTimer = new Timer();

        // L'overlay ne prend jamais le focus : cliquer dessus laisse le jeu au premier plan
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE; // pas de barre des tâches / Alt+Tab, pas de vol de focus
                if (ghost) cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT;
                return cp;
            }
        }

        // ---------- Mode fantôme ----------
        // Verrouillé : quand la souris passe sur le corps de l'overlay (sous la barre du haut), il devient presque
        // invisible et laisse passer les clics → on peut utiliser les fenêtres du jeu qui sont dessous
        // (gems, inventaire, vendor…). Il revient dès que la souris en sort. La barre du haut reste cliquable.
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        const int GWL_EXSTYLE = -20;
        bool ghost;
        readonly Timer ghostTimer = new Timer();

        double NormalOpacity() { return Math.Max(0.3, Math.Min(0.99, settings.overlayOpacity)); }

        void SetGhost(bool on)
        {
            if (ghost == on || !IsHandleCreated) return;
            ghost = on;
            int ex = GetWindowLong(Handle, GWL_EXSTYLE);
            ex = on ? (ex | WS_EX_LAYERED | WS_EX_TRANSPARENT) : (ex & ~WS_EX_TRANSPARENT);
            SetWindowLong(Handle, GWL_EXSTYLE, ex);
            Opacity = on ? 0.12 : NormalOpacity();
        }

        void CheckGhost()
        {
            bool want = false;
            if (settings.overlayLocked && !collapsed && Visible)
            {
                Point p = Cursor.Position;
                Rectangle bar = pnlTop.RectangleToScreen(pnlTop.ClientRectangle);
                want = Bounds.Contains(p) && !bar.Contains(p);
            }
            SetGhost(want);
        }

        void SaveGeometry()
        {
            if (WindowState != FormWindowState.Normal || !IsHandleCreated) return;
            settings.ox = Location.X; settings.oy = Location.Y; settings.ow = Size.Width;
            // Hauteur choisie par toi (pas celle agrandie automatiquement pour tout afficher)
            settings.oh = baseH > 0 ? baseH : collapsed && expandedH > 0 ? expandedH : Size.Height;
        }

        // Hauteur auto : la fenêtre s'agrandit vers le bas quand le contenu (regex en ville, gems…) dépasse,
        // puis revient à la hauteur choisie (baseH) quand il y a de nouveau la place.
        int baseH, sizeMoveH; bool fitting;
        const int WM_ENTERSIZEMOVE = 0x231, WM_EXITSIZEMOVE = 0x232;

        void ApplyGeometry()
        {
            StartPosition = FormStartPosition.Manual;
            baseH = 0; // recalculée à partir de la hauteur enregistrée
            // Par défaut : collé en haut à gauche de l'écran principal (sous le compteur FPS),
            // ~19 % de la largeur et ~60 % de la hauteur de l'écran
            Rectangle sb = Screen.PrimaryScreen.Bounds;
            Size = new Size(settings.ow > 0 ? settings.ow : Math.Max(S(300), sb.Width * 192 / 1000),
                            settings.oh > 0 ? settings.oh : Math.Max(S(400), sb.Height * 595 / 1000));
            bool unset = settings.ox == -1 && settings.oy == -1;
            if (!unset && settings.ox >= -S(20) && settings.oy >= 0 && IsOnScreen(settings.ox, settings.oy)) Location = new Point(settings.ox, settings.oy);
            else Location = new Point(sb.Left, sb.Top + sb.Height * 22 / 1000);
        }

        void ApplyMode()
        {
            SuspendLayout();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            Opacity = Math.Max(0.3, Math.Min(0.99, settings.overlayOpacity));
            collapsed = false; if (btnFold != null) btnFold.Text = "▲";
            if (dockOrder != null) foreach (Control x in dockOrder) x.Visible = true;
            lblActTime.Visible = settings.showActTime;
            lblNext.Visible = settings.showNext;
            MinimumSize = new Size(S(240), S(140));
            ApplyGeometry();
            ResumeLayout();
            if (guide != null) RefreshView();
        }

        // La ligne Weapon prend juste la hauteur de son texte (plus grande quand il y a une alerte Vendor)
        void FitWeapon()
        {
            if (dockOrder == null || ClientSize.Width <= 0) return;
            if (collapsed)
            {
                foreach (Control x in dockOrder) if (x != pnlTop && x.Visible) x.Visible = false;
                return;
            }
            FitHeight(lblWeapon, S(8));
            if (lblXp.Text.Length > 0) FitHeight(lblXp, S(4)); else lblXp.Height = 0;
            if (lblXpWhy.Text.Length > 0) FitHeight(lblXpWhy, 0); else lblXpWhy.Height = 0;
            FitHeight(lblLevel, S(6));
            FitHeight(lblTitle, S(6));
            lblRoute.Height = lblRoute.MeasureHeight(DisplayRectangle.Width);
            lblVendor.Height = lblVendor.MeasureHeight(DisplayRectangle.Width);
            lblGems.Height = lblGems.MeasureHeight(DisplayRectangle.Width);
            lblEquip.Height = lblEquip.MeasureHeight(DisplayRectangle.Width);
            lblBuildInfo.Height = lblBuildInfo.MeasureHeight(DisplayRectangle.Width);
            if (lblNotif.Text.Length > 0) FitHeight(lblNotif, S(4)); else lblNotif.Height = 0;
            // L'image prend toute la place qui reste une fois le guide affiché (objectifs compris)
            int used = 0;
            foreach (Control c in dockOrder)
                if (c != lblText && c != lblLayout && IsShown(c)) used += c.Height;
            int textH = IsShown(lblText) ? lblText.MeasureHeight(DisplayRectangle.Width) : 0; // IsShown : .Visible vaut false tant que la fenêtre n'est pas affichée
            if (!fitting && IsHandleCreated && WindowState == FormWindowState.Normal)
            {
                if (baseH <= 0) baseH = Height;
                int chrome = Height - DisplayRectangle.Height;
                // Hauteur choisie (baseH) gardée seulement s'il y a une carte de zone pour remplir la place ;
                // sinon l'overlay colle au contenu (pas de grand vide sous les objectifs)
                int content = used + textH + chrome + S(4);
                int want = IsShown(lblLayout) ? Math.Max(baseH, content + S(110)) : content;
                int maxH = Screen.FromControl(this).WorkingArea.Bottom - Top;
                want = Math.Min(want, Math.Max(baseH, maxH));
                if (want != Height)
                {
                    fitting = true;
                    Height = want;
                    fitting = false;
                }
            }
            int avail = DisplayRectangle.Height - used - textH;
            // (les objectifs sont toujours affichés en entier ; agrandir l'overlay agrandit la carte)
            lblLayout.MaxThumbH = Math.Max(S(110), avail);
            lblLayout.Height = lblLayout.MeasureHeight(DisplayRectangle.Width);
            // Rendre un contrôle visible le passe au premier plan → on remet l'ordre de docking
            for (int i = 0; i < dockOrder.Length; i++)
                if (Controls.GetChildIndex(dockOrder[i]) != i) Controls.SetChildIndex(dockOrder[i], i);
            PerformLayout();
            lblText.Invalidate();
        }

        // Visible "demandé" du contrôle, même quand l'overlay lui-même est masqué
        static readonly System.Reflection.MethodInfo getState = typeof(Control).GetMethod("GetState",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new Type[] { typeof(int) }, null);
        static bool IsShown(Control c)
        {
            if (getState == null) return c.Visible;
            return (bool)getState.Invoke(c, new object[] { 2 }); // STATE_VISIBLE
        }

        void FitHeight(Label l, int extra)
        {
            int w = DisplayRectangle.Width - l.Padding.Horizontal;
            Size sz = TextRenderer.MeasureText(l.Text, l.Font, new Size(Math.Max(50, w), int.MaxValue), TextFormatFlags.WordBreak);
            l.Height = sz.Height + l.Padding.Vertical + extra;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            FitWeapon();
        }

        void ToggleOverlayLock()
        {
            settings.overlayLocked = !settings.overlayLocked;
            RefreshView();
            SaveAll();
        }

        void OnOverlayDrag(object sender, MouseEventArgs e)
        {
            if (settings.overlayLocked || e.Button != MouseButtons.Left) return;
            int hit = EdgeHit(sender, e.Location);
            if (hit == 0) hit = HTCAPTION;
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)hit, IntPtr.Zero);
            SaveGeometry(); SaveAll();
        }

        // Redimensionnement par les bords (comme une fenêtre Windows) quand l'overlay n'est pas verrouillé
        const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16;
        Dictionary<Control, Cursor> baseCursors = new Dictionary<Control, Cursor>();
        bool edgeResized;

        int EdgeHit(object sender, Point loc)
        {
            if (settings.overlayLocked) return 0;
            Point p = PointToClient(((Control)sender).PointToScreen(loc));
            int b = S(7), c = S(18), W = ClientSize.Width, H = ClientSize.Height;
            bool l = p.X < b, r = p.X >= W - b, t = p.Y < b, bo = p.Y >= H - b;
            if (collapsed) return l ? HTLEFT : r ? HTRIGHT : 0; // replié : largeur seulement
            if ((r && p.Y >= H - c) || (bo && p.X >= W - c)) return HTBOTTOMRIGHT;
            if ((l && p.Y >= H - c) || (bo && p.X < c)) return HTBOTTOMLEFT;
            if ((r && p.Y < c) || (t && p.X >= W - c)) return HTTOPRIGHT;
            if ((l && p.Y < c) || (t && p.X < c)) return HTTOPLEFT;
            if (l) return HTLEFT; if (r) return HTRIGHT; if (t) return HTTOP; if (bo) return HTBOTTOM;
            return 0;
        }

        static Cursor EdgeCursor(int hit)
        {
            switch (hit)
            {
                case HTLEFT: case HTRIGHT: return Cursors.SizeWE;
                case HTTOP: case HTBOTTOM: return Cursors.SizeNS;
                case HTTOPLEFT: case HTBOTTOMRIGHT: return Cursors.SizeNWSE;
                case HTTOPRIGHT: case HTBOTTOMLEFT: return Cursors.SizeNESW;
            }
            return null;
        }

        void OnEdgeMove(object sender, MouseEventArgs e)
        {
            Control c = (Control)sender;
            if (!baseCursors.ContainsKey(c)) baseCursors[c] = c.Cursor;
            Cursor cur = EdgeCursor(EdgeHit(sender, e.Location));
            Cursor want = cur ?? baseCursors[c];
            if (c.Cursor != want) c.Cursor = want;
        }

        // Pour les contrôles cliquables (boutons, carte, ligne Weapon) : seul le bord redimensionne
        void OnEdgeDown(object sender, MouseEventArgs e)
        {
            edgeResized = false;
            if (e.Button != MouseButtons.Left) return;
            int hit = EdgeHit(sender, e.Location);
            if (hit == 0) return;
            edgeResized = true;
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)hit, IntPtr.Zero);
            SaveGeometry(); SaveAll();
        }

        void HookEdges(Control parent, HashSet<Control> dragOnes)
        {
            foreach (Control c in parent.Controls)
            {
                c.MouseMove += OnEdgeMove;
                if (!dragOnes.Contains(c)) c.MouseDown += OnEdgeDown;
                HookEdges(c, dragOnes);
            }
        }

        // Masque l'overlay quand le jeu (lancé) n'est pas au premier plan
        void CheckGameFocus()
        {
            bool gameOpen = FindWindow(null, GameTitle) != IntPtr.Zero;
            // Jeu fermé alors qu'il était ouvert → pause du chrono (reprise auto à la prochaine zone de campagne)
            if (gameWasOpen && !gameOpen && sw.IsRunning)
            {
                sw.Stop(); pausedByClose = true;
                UpdateTimer(); SaveAll();
            }
            gameWasOpen = gameOpen;
            if (gameOpen) forceShow = false;
            bool show = true;
            // Jeu pas lancé → overlay caché (sauf si on l'a fait apparaître depuis l'icône de la barre des tâches)
            if (settings.overlayAutoHide && !gameOpen) show = forceShow;
            else if (settings.overlayAutoHide && gameOpen)
            {
                IntPtr fg = GetForegroundWindow();
                uint pid; GetWindowThreadProcessId(fg, out pid);
                bool ours = pid == (uint)Process.GetCurrentProcess().Id;
                StringBuilder sb = new StringBuilder(256);
                GetWindowText(fg, sb, sb.Capacity);
                show = ours || sb.ToString() == GameTitle;
            }
            if (show && !Visible) Show();
            else if (!show && Visible) { Hide(); layoutPopup.Hide(); }
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);

        void OnRightClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) ShowMenu((Control)sender, e.Location);
        }

        // Texte de l'interface selon la langue choisie (menu ☰ → Langue)
        bool En { get { return settings.lang == "en"; } }
        string L(string fr, string en) { return En ? en : fr; }

        Font menuFont, menuHeaderFont;
        void StyleMenu(ToolStrip ts)
        {
            if (menuFont == null)
            {
                // Police à empattements proche de celle du jeu (Fontin) : Palatino Linotype, livrée avec Windows
                string serif = FontExists("Fontin SmallCaps") ? "Fontin SmallCaps" : FontExists("Palatino Linotype") ? "Palatino Linotype" : "Georgia";
                menuFont = new Font(serif, 10f);
                menuHeaderFont = new Font(serif, 8.5f, FontStyle.Bold);
            }
            PoeMenuRenderer.Style(ts, menuFont, menuHeaderFont);
        }
        static bool FontExists(string name)
        {
            using (Font f = new Font(name, 10f)) return string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase);
        }

        static ToolStripMenuItem Check(string text, bool on, EventHandler click)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            it.Checked = on; it.Click += click;
            return it;
        }

        void ShowMenu(Control anchor, Point p)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.ShowImageMargin = true;
            ToolStripMenuItem title = PoeMenuRenderer.Title("PoE2 Guide  ·  v" + AppVersion);
            m.Items.Add(title);

            // ── GUIDE ──
            m.Items.Add(PoeMenuRenderer.Header(L("Campagne", "Campaign")));
            for (int a = 0; a < guide.acts.Count; a++)
            {
                ToolStripMenuItem actItem = new ToolStripMenuItem(guide.acts[a].name + (a == state.act ? "   ◂" : ""));
                for (int s = 0; s < guide.acts[a].steps.Count; s++)
                {
                    Step st = guide.acts[a].steps[s];
                    int ca = a, cs = s;
                    ToolStripMenuItem si = new ToolStripMenuItem((s + 1) + ".  " + st.zone + "  —  " + st.title);
                    if (a == state.act && s == state.step) si.Checked = true;
                    si.Click += delegate { state.act = ca; state.step = cs; ClearFar(); RefreshView(); SaveAll(); };
                    actItem.DropDownItems.Add(si);
                }
                m.Items.Add(actItem);
            }
            m.Items.Add(L("Nouveau run (chrono et étape à zéro)", "New run (reset timer and step)"), null, delegate { NewRun(); });
            ToolStripMenuItem help = new ToolStripMenuItem(L("Aide-mémoire", "Cheat sheets"));
            help.DropDownItems.Add(L("XP / levels", "XP / levels"), null, delegate { ShowHelp("XP / levels", guide.expGuide); });
            help.DropDownItems.Add("Weapon crafting", null, delegate { ShowHelp("Weapon crafting", guide.weaponGuide); });
            m.Items.Add(help);

            // ── BUILD ──
            m.Items.Add(PoeMenuRenderer.Header(L("Personnage", "Character")));
            string bwk = BuildWeaponKey();
            ToolStripMenuItem wItem = new ToolStripMenuItem("Weapon : " + (bwk != null ? bwk + L("  (du build)", "  (from the build)")
                : (string.IsNullOrEmpty(settings.weapon) ? L("(aucune)", "(none)") : settings.weapon) + (Profile() != null ? L("  (regex : celle du build)", "  (regex: the build's)") : "")));
            if (bwk != null) wItem.Enabled = false; // choix manuel = repli sans fichier build
            FillWeaponItems(wItem.DropDownItems);
            m.Items.Add(wItem);
            m.Items.Add(DefenseMenu());
            m.Items.Add(BuildMenu());

            // ── OVERLAY ──
            m.Items.Add(PoeMenuRenderer.Header("Overlay"));
            m.Items.Add(Check(L("Position verrouillée (🔒)", "Lock position (🔒)"), settings.overlayLocked, delegate { ToggleOverlayLock(); }));
            ToolStripMenuItem disp = new ToolStripMenuItem(L("Blocs affichés", "Visible blocks"));
            disp.DropDownItems.Add(Check(L("Chrono de l'Act + état du log", "Act timer + log status"), settings.showActTime, delegate { settings.showActTime = !settings.showActTime; ApplyMode(); SaveAll(); }));
            disp.DropDownItems.Add(Check(L("Ensuite (3 prochaines étapes)", "Up next (3 next steps)"), settings.showNext, delegate { settings.showNext = !settings.showNext; ApplyMode(); SaveAll(); }));
            disp.DropDownItems.Add(Check(L("Bonus permanents de l'Act", "Act permanent buffs"), settings.showBonus, delegate { settings.showBonus = !settings.showBonus; ApplyMode(); SaveAll(); }));
            m.Items.Add(disp);
            m.Items.Add(Check(L("Masquer si le jeu n'est pas lancé / au premier plan", "Hide when the game is closed / not in front"), settings.overlayAutoHide, delegate { settings.overlayAutoHide = !settings.overlayAutoHide; SaveAll(); }));
            ToolStripMenuItem op = new ToolStripMenuItem(L("Opacité", "Opacity") + " : " + Math.Round(settings.overlayOpacity * 100) + " %");
            foreach (int pct in new int[] { 70, 80, 85, 90, 95, 99 })
            {
                int cp = pct;
                op.DropDownItems.Add(Check(pct + " %", Math.Abs(settings.overlayOpacity * 100 - pct) < 1, delegate { settings.overlayOpacity = cp / 100.0; Opacity = Math.Min(0.99, settings.overlayOpacity); SaveAll(); }));
            }
            m.Items.Add(op);
            ToolStripMenuItem lang = new ToolStripMenuItem(L("Langue : Français", "Language: English"));
            lang.DropDownItems.Add(Check("Français", !En, delegate { SetLang("fr"); }));
            lang.DropDownItems.Add(Check("English", En, delegate { SetLang("en"); }));
            m.Items.Add(lang);

            // ── CLIENT.TXT ──
            m.Items.Add(PoeMenuRenderer.Header("Client.txt"));
            ToolStripMenuItem logItem = new ToolStripMenuItem(L("Suivi des zones : ", "Zone tracking: ") + (logPath != null ? L("actif", "on") : settings.logEnabled ? L("Client.txt introuvable", "Client.txt not found") : L("désactivé", "off")));
            logItem.DropDownItems.Add(Check(L("Activé (avance auto + level réel)", "Enabled (auto-advance + real level)"), settings.logEnabled, delegate { settings.logEnabled = !settings.logEnabled; SaveAll(); StartLog(); }));
            logItem.DropDownItems.Add(L("Choisir le fichier Client.txt…", "Choose Client.txt…"), null, delegate { ChooseLogFile(); });
            if (!string.IsNullOrEmpty(settings.clientTxtPath))
                logItem.DropDownItems.Add(L("Revenir à la détection automatique", "Back to auto-detection"), null, delegate { settings.clientTxtPath = ""; SaveAll(); StartLog(); });
            logItem.DropDownItems.Add(L("Changer de perso suivi", "Change tracked character") + " (" + (string.IsNullOrEmpty(settings.characterName) ? "auto" : settings.characterName) + ")", null, delegate
            {
                settings.characterName = ""; playerLevel = 0; SaveAll(); RefreshView();
            });
            ToolStripMenuItem logStatus = new ToolStripMenuItem(logPath != null ? L("Fichier : ", "File: ") + logPath : (settings.logEnabled ? L("Client.txt introuvable", "Client.txt not found") : L("Désactivée", "Disabled")));
            logStatus.Enabled = false;
            logItem.DropDownItems.Add(logStatus);
            m.Items.Add(logItem);
            ToolStripMenuItem hist = new ToolStripMenuItem(L("Temps", "Times"));
            hist.DropDownItems.Add(L("Historique zone par zone", "Zone by zone history"), null, delegate
            {
                SaveHistory();
                try { Process.Start(CsvPath()); }
                catch { MessageBox.Show(this, L("Fichier : ", "File: ") + CsvPath(), "PoE2 Guide"); }
            });
            hist.DropDownItems.Add(L("Effacer les meilleurs temps", "Clear best times"), null, delegate
            {
                if (MessageBox.Show(this, L("Effacer tous les meilleurs temps par Act ?", "Clear all best Act times?"), "PoE2 Guide", MessageBoxButtons.YesNo) == DialogResult.Yes)
                { state.bestActTimes.Clear(); RefreshView(); SaveAll(); }
            });
            m.Items.Add(hist);

            // ── APP ──
            m.Items.Add(PoeMenuRenderer.Header("Application"));
            ToolStripMenuItem files = new ToolStripMenuItem(L("Fichiers", "Files"));
            files.DropDownItems.Add(L("Recharger le guide", "Reload the guide"), null, delegate { LoadGuide(true); });
            files.DropDownItems.Add(L("Ouvrir le dossier de l'app", "Open the app folder"), null, delegate { Process.Start("explorer.exe", "\"" + baseDir + "\""); });
            m.Items.Add(files);
            m.Items.Add(L("Mettre à jour l'app", "Update the app"), null, delegate { CheckUpdate(); });
            m.Items.Add(L("Quitter", "Quit"), null, delegate { Close(); });
            StyleMenu(m);
            m.Show(anchor, p);
        }

        void SetLang(string lang)
        {
            if (settings.lang == lang) return;
            settings.lang = lang;
            SaveAll();
            // Les textes fixes de l'interface sont créés au démarrage : on relance l'app pour tout basculer.
            // Avant de fermer, on rend le premier plan à la fenêtre du jeu (comme un Alt+Tab, aucune touche envoyée) :
            // sinon Windows ne donne le focus à personne et la nouvelle instance se cache (masquage auto).
            IntPtr game = FindWindow(null, GameTitle);
            if (game != IntPtr.Zero) SetForegroundWindow(game);
            ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath, "--wait " + Process.GetCurrentProcess().Id);
            Process.Start(psi);
            Close();
        }

        // ---------- Données ----------
        T LoadJson<T>(string name) where T : class
        {
            string path = Path.Combine(baseDir, name);
            if (!File.Exists(path)) return null;
            try { return json.Deserialize<T>(File.ReadAllText(path, Encoding.UTF8)); }
            catch (Exception ex)
            {
                MessageBox.Show(L("Erreur de lecture de ", "Could not read ") + name + " :\n" + ex.Message, "PoE2 Guide");
                return null;
            }
        }

        void SaveJson(string name, object o)
        {
            try { File.WriteAllText(Path.Combine(baseDir, name), Pretty(json.Serialize(o)), new UTF8Encoding(false)); }
            catch { }
        }

        static string Pretty(string s)
        {
            StringBuilder sb = new StringBuilder();
            int indent = 0; bool inStr = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"' && (i == 0 || s[i - 1] != '\\')) inStr = !inStr;
                if (inStr) { sb.Append(c); continue; }
                if (c == '{' || c == '[') { sb.Append(c); sb.Append('\n'); indent++; sb.Append(new string(' ', indent * 2)); }
                else if (c == '}' || c == ']') { sb.Append('\n'); indent--; sb.Append(new string(' ', indent * 2)); sb.Append(c); }
                else if (c == ',') { sb.Append(c); sb.Append('\n'); sb.Append(new string(' ', indent * 2)); }
                else if (c == ':') sb.Append(": ");
                else sb.Append(c);
            }
            return sb.ToString();
        }

        // Images de layout : layouts\<slug>-1.jpg, -2.jpg… (slug = nom de zone sans "The ", minuscules, tirets)
        // Source des images : guides "Campaign Layout" de Mobalytics (Lolcohol).
        static string ZoneSlug(string z)
        {
            z = (z ?? "").Trim();
            if (z.StartsWith("The ", StringComparison.OrdinalIgnoreCase)) z = z.Substring(4);
            return Regex.Replace(z.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        }
        string[] LayoutFiles(string zone)
        {
            string slug = ZoneSlug(zone);
            if (slug == "dreadnought-vanguard") slug = "dreadnought";
            string dir = Path.Combine(baseDir, "layouts");
            if (slug.Length == 0 || !Directory.Exists(dir)) return new string[0];
            string[] f = Directory.GetFiles(dir, slug + "-*.jpg");
            List<string> ok = new List<string>();
            foreach (string p in f) if (Regex.IsMatch(Path.GetFileNameWithoutExtension(p), "^" + Regex.Escape(slug) + @"-\d+$")) ok.Add(p);
            ok.Sort(StringComparer.OrdinalIgnoreCase);
            return ok.ToArray();
        }
        // Coupe les marges vides (couleur du coin) autour de la carte pour qu'elle occupe tout le bloc
        static Bitmap TrimDark(Bitmap src)
        {
            Bitmap b = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b)) g.DrawImage(src, 0, 0, src.Width, src.Height);
            src.Dispose();
            int W = b.Width, H = b.Height;
            System.Drawing.Imaging.BitmapData d = b.LockBits(new Rectangle(0, 0, W, H), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            int[] px = new int[d.Stride / 4 * H];
            Marshal.Copy(d.Scan0, px, 0, px.Length);
            int stride = d.Stride / 4;
            b.UnlockBits(d);
            int bg = px[2 * stride + 2];
            int br = (bg >> 16) & 255, bgg = (bg >> 8) & 255, bb = bg & 255;
            int x0 = W, y0 = H, x1 = -1, y1 = -1;
            for (int y = 0; y < H; y += 2)
                for (int x = 0; x < W; x += 2)
                {
                    int c = px[y * stride + x];
                    int diff = Math.Abs(((c >> 16) & 255) - br) + Math.Abs(((c >> 8) & 255) - bgg) + Math.Abs((c & 255) - bb);
                    if (diff > 60) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
                }
            if (x1 < 0) return b;
            int m = 10;
            Rectangle r = Rectangle.FromLTRB(Math.Max(0, x0 - m), Math.Max(0, y0 - m), Math.Min(W, x1 + m), Math.Min(H, y1 + m));
            if (r.Width < W / 4 || r.Height < H / 4 || (r.Width == W && r.Height == H)) return b;
            Bitmap cr = new Bitmap(r.Width, r.Height);
            using (Graphics g = Graphics.FromImage(cr)) g.DrawImage(b, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
            b.Dispose();
            return cr;
        }
        // ---------- Regex du vendor (morceaux générés avec poe2.re/vendor) ----------
        // Deux termes entre guillemets séparés par un espace = ET : "classe d'objet" "mod1|mod2|…"
        const string RxAttack = @"ph.*da|\d [cfl].+da|ck spe";
        const string RxProj = @"|^\+.*ile skills$", RxMelee = @"|^\+.*ee skills$";
        const string RxRes = @"(re|ld|ng) res", RxLife = @"\d.+m life";

        // Renvoie { classe, mods } pour le type de Weapon choisi, ou null
        static string[] WeaponRx(string weapon)
        {
            switch (weapon ?? "")
            {
                case "Bow": return new string[] { "s: bow", RxAttack + RxProj };
                case "Crossbow": return new string[] { "s: cr", RxAttack + RxProj };
                case "Spear": return new string[] { "s: spe", RxAttack + @"|^\+.*(ile|ee) skills$" };
                case "Talisman": return new string[] { "s: tali", RxAttack + RxMelee };
                case "Quarterstaff": return new string[] { "s: qua", RxAttack + RxMelee };
                case "One Hand Mace": return new string[] { "s: one hand mac", RxAttack + RxMelee };
                case "Two Hand Mace": return new string[] { "s: two hand mac", RxAttack + RxMelee };
                case "One Hand Sword": return new string[] { "s: one hand sw", RxAttack + RxMelee };
                case "Two Hand Sword": return new string[] { "s: two hand sw", RxAttack + RxMelee };
                case "One Hand Axe": return new string[] { "s: one hand ax", RxAttack + RxMelee };
                case "Two Hand Axe": return new string[] { "s: two hand ax", RxAttack + RxMelee };
                case "Claw": return new string[] { "s: cla", RxAttack + RxMelee };
                case "Dagger": return new string[] { "s: dag", RxAttack + RxMelee };
                case "Traps": return new string[] { "s: trap", RxAttack };
                case "Flail": return new string[] { "s: fla", RxAttack + RxMelee };
                case "Wand (caster)": return new string[] { "s: wa", @"ell.*ge$|st spe|^\+.*sp.*ls$" };
                case "Staff (caster)": return new string[] { "s: stav", @"ell.*ge$|st spe|^\+.*sp.*ls$" };
                case "Sceptre (minions)": return new string[] { "s: sc", @"o sp|^\+.*ion skills$" };
            }
            return null;
        }

        // Choix de défense : "Energy Shield" / "Evasion" / "Armour" (ou "" = pas de préférence)
        // Le type de défense est repéré par son mot sur l'objet : ligne de propriété (« Evasion Rating: 30 ») et mods
        // de défense (« +12 to Evasion Rating », « 20% increased Armour and Evasion »…). Les bases mixtes contiennent
        // les 2 mots, elles s'allument donc pour les 2 choix.
        static readonly string[] DefenseNames = { "Energy Shield", "Evasion", "Armour" };
        static string DefenseKey(string d)
        {
            string s = d ?? "";
            if (s == "Energy Shield" || s.EndsWith("· ES")) return "es"; // anciens choix (« Armour/ES · ES »…)
            if (s == "Evasion") return "eva";
            if (s == "Armour") return "ar";
            return "";
        }
        static string DefenseLabel(string d)
        {
            string p = DefenseKey(d);
            return p == "es" ? "Energy Shield" : p == "eva" ? "Evasion" : p == "ar" ? "Armour" : "";
        }
        string DefenseDesc(string key)
        {
            return key == "es" ? "Energy Shield + Res" : key == "eva" ? "Evasion + Life + Res" : key == "ar" ? "Armour + Life + Res" : L("Res + Life ou ES", "Res + Life or ES");
        }

        ToolStripMenuItem DefenseMenu()
        {
            string cur = DefenseLabel(settings.defense);
            ToolStripMenuItem di = new ToolStripMenuItem(L("Défense (regex 🛡) : ", "Defence (🛡 regex): ") + (cur == "" ? L("pas de préférence", "no preference") : cur) + (Profile() != null ? L("  (inutilisé : regex du build)", "  (unused: build regex)") : ""));
            foreach (string n in DefenseNames)
            {
                string name = n;
                ToolStripMenuItem it = new ToolStripMenuItem(name + " : " + DefenseDesc(DefenseKey(name)));
                it.Checked = cur == name;
                it.Click += delegate { settings.defense = name; RefreshView(); SaveAll(); };
                di.DropDownItems.Add(it);
            }
            di.DropDownItems.Add(new ToolStripSeparator());
            ToolStripMenuItem gen = new ToolStripMenuItem(L("Pas de préférence : Res + Life ou ES (tous types)", "No preference: Res + Life or ES (all types)"));
            gen.Checked = cur == "";
            gen.Click += delegate { settings.defense = ""; RefreshView(); SaveAll(); };
            di.DropDownItems.Add(gen);
            ToolStripMenuItem note = new ToolStripMenuItem(L("Les bases mixtes (ex. Evasion/ES) s'allument pour les 2 types", "Hybrid bases (e.g. Evasion/ES) light up for both types"));
            note.Enabled = false;
            di.DropDownItems.Add(note);
            return di;
        }

        // Coupe "a|b|(c|d) e" sur les | de premier niveau (pas ceux entre parenthèses)
        static List<string> SplitAlt(string s)
        {
            List<string> r = new List<string>(); int depth = 0, start = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '(') depth++; else if (s[i] == ')') depth--;
                else if (s[i] == '|' && depth == 0) { r.Add(s.Substring(start, i - start)); start = i + 1; }
            }
            r.Add(s.Substring(start));
            return r;
        }

        // Une seule regex par étape de ville : "s: (classes utiles)" "mod1|mod2|…"
        // (les 2 termes sont combinés en ET par le jeu : un objet s'allume s'il est d'une classe utile ET a un mod utile)
        void UpdateVendor(Step st)
        {
            List<KeyValuePair<string, string>> rows = new List<KeyValuePair<string, string>>();
            bool inTown = IsTown(st) || (logPath != null && IsTownCode(areaCode));
            bool town = inTown || tabBuild; // onglet BUILD : regex toujours affichées
            if (town)
            {
                // 0) Build : bases exactes du guide + une seule regex tirée du build (armes + armure / bijoux).
                //    Quand il y a un build, elle remplace les regex génériques Weapon / Défense ci-dessous.
                bool bB = BuildVendorRows(rows);
                bool bW = bB, bA = bB;
                string[] w = WeaponRx(settings.weapon);
                bool caster = w != null && (settings.weapon.Contains("caster") || settings.weapon.Contains("minions"));
                // 1) ARMES : la classe de ton arme + ses mods utiles
                if (w != null && !bW)
                {
                    string wr = "\"" + w[0] + "\" \"" + w[1] + "\"";
                    rows.Add(new KeyValuePair<string, string>(L("Armes : ", "Weapons: ") + settings.weapon + "  (" + wr.Length + "/250)", wr));
                }
                // 2) ARMURE : termes en ET. Chaque objet doit avoir un mod du 2e terme ET un mod du 3e :
                //    Helmet / Body Armour / Gloves / Rings / Amulets → Resistance ET (Life ou ES selon la défense choisie)
                //    Boots → Movement Speed (présent dans les 2 termes) ; Belts → toutes ("s: belt" dans les 2 termes)
                //    Gloves / Rings / Amulets → aussi les mods de dégâts du build (dans les 2 termes)
                //    Type de défense choisi : Helmet / Body Armour / Gloves / Boots doivent en plus avoir le mot de la défense
                //    (Rings / Amulets n'ont pas de type de défense : elles passent ce filtre)
                string key = DefenseKey(settings.defense);
                string dmg = caster ? @"ell.*ge$" : @"ph.*da|\d [cfl].+da";
                string both = @"s: belt|\d+% i.+mov|" + dmg;
                string defWord = key == "es" ? "energy sh" : key == "eva" ? "evasion" : key == "ar" ? "armour($|:| a)" : null;
                // ES : l'ES sert de réserve. Evasion / Armour : il faut de la Life. Sans préférence : Life ou ES.
                string pool = key == "es" ? null : key == "" ? RxLife + "|[md] energy sh" : RxLife;
                StringBuilder ar = new StringBuilder();
                ar.Append("\"s: (he|bod|gl|boo|be|am|ri)\"");
                if (defWord != null) ar.Append(" \"").Append(both).Append("|s: (am|ri)|").Append(defWord).Append("\"");
                ar.Append(" \"").Append(both).Append("|").Append(RxRes).Append("\"");
                if (pool != null) ar.Append(" \"").Append(both).Append("|").Append(pool).Append("\"");
                string arx = ar.ToString();
                if (!bA) rows.Add(new KeyValuePair<string, string>(L("Armure : ", "Armour: ") + DefenseDesc(key) + " · Boots MS · Belts  (" + arx.Length + "/250)", arx));
            }
            lblVendor.SetRows(rows);
            hdrVendor.Visible = tabBuild && rows.Count > 0; // en campagne : seulement les boutons ★ ⚔ 🛡 de la barre
            lblVendor.Visible = tabBuild && rows.Count > 0;
            bool hasW = false, hasA = false, hasB = false, hasR = false;
            foreach (KeyValuePair<string, string> r in rows) { if (r.Key.StartsWith(L("Armes", "Weapons"))) hasW = true; if (r.Key.StartsWith(L("Armure", "Armour"))) hasA = true; if (r.Key.StartsWith("Bases")) hasB = true; if (r.Key.StartsWith("Build")) hasR = true; }
            btnCopy.Visible = tabBuild && hasW; // boutons de copie : onglet BUILD uniquement
            btnCopyA.Visible = tabBuild && hasA;
            btnCopyB.Visible = tabBuild && hasB;
            btnCopyR.Visible = tabBuild && hasR;
        }

        string layoutKey = null; int layoutShownIdx = -1;
        void SetLayoutImages(string key, string[] files)
        {
            if (key == layoutKey) return;
            layoutKey = key;
            layoutPopup.Hide();
            List<Image> imgs = new List<Image>();
            foreach (string p in files)
            {
                try { imgs.Add(TrimDark(new Bitmap(new MemoryStream(File.ReadAllBytes(p))))); } catch { }
            }
            lblLayout.SetImages(imgs);
        }

        void LoadGuide(bool reload)
        {
            layoutKey = null;
            // Guide anglais si la langue est EN et que guide.en.json existe, sinon le guide français
            GuideData g = En && File.Exists(Path.Combine(baseDir, "guide.en.json")) ? LoadJson<GuideData>("guide.en.json") : LoadJson<GuideData>("guide.json");
            if (g == null || g.acts == null || g.acts.Count == 0)
            {
                if (!reload)
                {
                    g = new GuideData();
                    g.acts = new List<Act>();
                    Act a = new Act(); a.name = L("Aucun guide", "No guide");
                    Step s = new Step(); s.zone = L("guide.json introuvable", "guide.json not found"); s.title = L("Place guide.json à côté de l'exe", "Put guide.json next to the exe"); s.text = baseDir; s.type = "nav";
                    a.steps = new List<Step> { s };
                    g.acts.Add(a);
                    guide = g;
                }
            }
            else
            {
                foreach (Act a in g.acts) if (a.steps == null || a.steps.Count == 0)
                {
                    Step s = new Step(); s.zone = "—"; s.title = L("Pas encore d'étapes", "No steps yet"); s.text = ""; s.type = "nav";
                    a.steps = new List<Step> { s };
                }
                guide = g;
            }
            if (state.act >= guide.acts.Count) state.act = guide.acts.Count - 1;
            if (state.act < 0) state.act = 0;
            if (state.step >= guide.acts[state.act].steps.Count) state.step = guide.acts[state.act].steps.Count - 1;
            if (state.step < 0) state.step = 0;
            RefreshView();
        }

        void SaveAll()
        {
            state.elapsedMs = Elapsed();
            SaveGeometry();
            SaveJson("settings.json", settings);
            SaveJson("state.json", state);
        }

        // ---------- Navigation ----------
        void Go(int dir)
        {
            int a = state.act, s = state.step + dir;
            if (s >= guide.acts[a].steps.Count)
            {
                if (a + 1 >= guide.acts.Count) { RecordSplit(a); s = guide.acts[a].steps.Count - 1; }
                else { RecordSplit(a); a++; s = 0; }
            }
            else if (s < 0)
            {
                if (a == 0) s = 0;
                else { a--; s = guide.acts[a].steps.Count - 1; }
            }
            if (dir > 0 && !sw.IsRunning && Elapsed() == 0) sw.Start(); // le chrono démarre au premier "suivant"
            state.act = a; state.step = s;
            ClearFar(); // navigation explicite : on oublie l'éventuel retour en arrière automatique
            RefreshView();
            SaveAll();
        }

        long ActStart(int act)
        {
            return act == 0 ? 0 : (act - 1 < state.actSplits.Count ? state.actSplits[act - 1] : -1);
        }

        void RecordSplit(int act)
        {
            long now = Elapsed();
            while (state.actSplits.Count < act) state.actSplits.Add(-1);
            if (state.actSplits.Count == act) state.actSplits.Add(now);
            else state.actSplits[act] = now;
            long start = ActStart(act);
            if (start >= 0)
            {
                long dur = now - start;
                while (state.bestActTimes.Count <= act) state.bestActTimes.Add(0);
                if (state.bestActTimes[act] == 0 || dur < state.bestActTimes[act]) state.bestActTimes[act] = dur;
            }
        }

        void NewRun()
        {
            if (MessageBox.Show(this, L("Recommencer un run ? (étape 1, chrono à 0, meilleurs temps conservés)", "Start a new run? (step 1, timer at 0, best times kept)"), "PoE2 Guide", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            CloseZone(); state.runId = null; SaveHistory(); ComputeBest();
            sw.Reset(); elapsedBase = 0;
            state.act = 0; state.step = 0; state.elapsedMs = 0; state.actSplits.Clear();
            state.lastTownLevel = 0; ClearFar();
            // On oublie la zone où l'on était : layout, regex vendor… suivent l'étape 1 jusqu'au prochain changement de zone
            areaCode = ""; areaName = ""; areaLevel = 0;
            state.gemAck = 0; state.gemDeltaZones = 0; state.equipAck = 0; state.equipDeltaZones = 0;
            settings.characterName = ""; // le prochain perso qui monte de niveau devient le perso suivi
            RefreshView(); SaveAll();
        }

        // ---------- Historique zone par zone ----------
        History history;
        Dictionary<string, long> bestSpent = new Dictionary<string, long>(); // meilleur temps par zone (runs précédents)

        RunRec CurRun(bool create)
        {
            if (string.IsNullOrEmpty(state.runId))
            {
                if (!create) return null;
                state.runId = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            }
            foreach (RunRec r in history.runs) if (r.id == state.runId) return r;
            if (!create) return null;
            RunRec n = new RunRec(); n.id = state.runId;
            history.runs.Add(n);
            ComputeBest();
            return n;
        }

        static ZoneRec FindZone(RunRec r, string code)
        {
            if (r == null || code == null) return null;
            foreach (ZoneRec z in r.zones) if (z.code == code) return z;
            return null;
        }

        ZoneRec CurZoneRec() { return string.IsNullOrEmpty(state.curZone) ? null : FindZone(CurRun(false), state.curZone); }

        // Temps passé dans la zone actuelle pendant ce run (tous passages), -1 si non suivie
        long CurZoneSpent()
        {
            ZoneRec z = CurZoneRec();
            if (z == null) return -1;
            return z.spent + Math.Max(0, Elapsed() - state.zoneEnterMs);
        }

        // Ajoute le temps du passage en cours à la zone qu'on quitte
        void CloseZone()
        {
            ZoneRec z = CurZoneRec();
            if (z != null) z.spent += Math.Max(0, Elapsed() - state.zoneEnterMs);
            state.curZone = null;
        }

        void TrackZone(string code)
        {
            CloseZone();
            RunRec r = CurRun(false);
            if (sw.IsRunning && !string.IsNullOrEmpty(code))
            {
                r = CurRun(true);
                r.character = settings.characterName; r.weapon = CurWeapon();
                ZoneRec z = FindZone(r, code);
                if (z == null)
                {
                    z = new ZoneRec(); z.code = code; z.arrive = Elapsed(); z.name = "";
                    System.Text.RegularExpressions.Match m = Regex.Match(code, @"^G(\d+)_");
                    z.act = m.Success ? int.Parse(m.Groups[1].Value) : state.act + 1;
                    r.zones.Add(z);
                }
                state.curZone = code; state.zoneEnterMs = Elapsed();
            }
            if (r != null) SaveHistory();
        }

        void ComputeBest()
        {
            bestSpent.Clear();
            foreach (RunRec r in history.runs)
            {
                if (r.id == state.runId) continue;
                foreach (ZoneRec z in r.zones)
                {
                    long b;
                    if (CountsForBest(z, z.spent) && (!bestSpent.TryGetValue(z.code, out b) || z.spent < b)) bestSpent[z.code] = z.spent;
                }
            }
        }

        // Moins de 20 s dans une zone (hors ville) = simple passage, pas un vrai temps : jamais un meilleur temps
        const long MinBestMs = 20000;
        static bool CountsForBest(ZoneRec z, long spent) { return spent > 0 && (spent >= MinBestMs || IsTownCode(z.code) || (z.code ?? "").StartsWith("Hideout", StringComparison.OrdinalIgnoreCase)); }

        string CsvPath() { return Path.Combine(baseDir, "historique.csv"); }

        void SaveHistory()
        {
            SaveJson("historique.json", history);
            try { File.WriteAllText(CsvPath(), BuildCsv(), new UTF8Encoding(true)); }
            catch { /* fichier ouvert dans Excel : on réécrira au prochain changement de zone */ }
        }

        // Format non interprété par Excel comme une heure : 3'05 / 1h02'05
        static string FmtCsv(long ms)
        {
            if (ms < 0) return "";
            TimeSpan t = TimeSpan.FromMilliseconds(ms);
            return t.TotalHours >= 1 ? string.Format("{0}h{1:00}'{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                                     : string.Format("{0}'{1:00}", t.Minutes, t.Seconds);
        }

        string BuildCsv()
        {
            // Colonnes : runs du plus récent au plus ancien ; lignes : zones dans l'ordre du run le plus complet
            List<RunRec> runs = new List<RunRec>(history.runs);
            runs.Reverse();
            List<string> order = new List<string>();
            Dictionary<string, ZoneRec> info = new Dictionary<string, ZoneRec>();
            List<RunRec> bySize = new List<RunRec>(runs);
            bySize.Sort(delegate(RunRec a, RunRec b) { return b.zones.Count.CompareTo(a.zones.Count); });
            foreach (RunRec r in bySize)
                foreach (ZoneRec z in r.zones)
                {
                    if (!order.Contains(z.code)) order.Add(z.code);
                    ZoneRec cur;
                    if (!info.TryGetValue(z.code, out cur) || (string.IsNullOrEmpty(cur.name) && !string.IsNullOrEmpty(z.name))) info[z.code] = z;
                }

            StringBuilder sb = new StringBuilder();
            StringBuilder head = new StringBuilder(L("Act;Zone;Meilleur", "Act;Zone;Best"));
            foreach (RunRec r in runs)
            {
                DateTime d;
                string lbl = DateTime.TryParse(r.id, out d) ? d.ToString("dd/MM HH:mm") : r.id;
                if (!string.IsNullOrEmpty(r.character)) lbl += " " + r.character;
                if (!string.IsNullOrEmpty(r.weapon)) lbl += " (" + r.weapon + ")";
                if (r.id == state.runId) lbl += L(" [en cours]", " [current]");
                head.Append(";").Append(lbl.Replace(";", ","));
            }

            for (int block = 0; block < 2; block++)
            {
                sb.AppendLine(block == 0 ? L("TEMPS PASSÉ DANS LA ZONE (tous les passages)", "TIME SPENT IN THE ZONE (all visits)") : L("CHRONO À L'ARRIVÉE DANS LA ZONE", "TIMER WHEN ENTERING THE ZONE"));
                sb.AppendLine(head.ToString());
                foreach (string code in order)
                {
                    ZoneRec zi = info[code];
                    long best = -1;
                    foreach (RunRec r in runs)
                    {
                        ZoneRec z = FindZone(r, code);
                        if (z == null) continue;
                        long v = block == 0 ? z.spent : z.arrive;
                        if ((block == 0 ? CountsForBest(z, v) : v > 0) && (best < 0 || v < best)) best = v;
                    }
                    sb.Append(zi.act).Append(";").Append((string.IsNullOrEmpty(zi.name) ? code : zi.name).Replace(";", ","))
                      .Append(";").Append(FmtCsv(best));
                    foreach (RunRec r in runs)
                    {
                        ZoneRec z = FindZone(r, code);
                        sb.Append(";").Append(z == null ? "" : FmtCsv(block == 0 ? z.spent : z.arrive));
                    }
                    sb.AppendLine();
                }
                if (block == 0)
                {
                    sb.Append(";TOTAL;");
                    foreach (RunRec r in runs)
                    {
                        long tot = 0; foreach (ZoneRec z in r.zones) tot += z.spent;
                        sb.Append(";").Append(FmtCsv(tot));
                    }
                    sb.AppendLine();
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        void UpdateZoneTime()
        {
            long cur = CurZoneSpent();
            string txt = "";
            Color c = Dim;
            if (cur >= 0)
            {
                long best;
                bool has = bestSpent.TryGetValue(state.curZone, out best);
                txt = "⏱ " + Fmt(cur) + (has ? "   best " + Fmt(best) : "   best —");
                if (has) c = cur <= best ? Green : Red;
            }
            if (lblZoneTime.Text != txt)
            {
                lblZoneTime.Text = txt;
                lblZoneTime.Width = txt.Length == 0 ? 0 : TextRenderer.MeasureText(txt, lblZoneTime.Font).Width + lblZoneTime.Padding.Horizontal + S(4);
            }
            if (lblZoneTime.ForeColor != c) lblZoneTime.ForeColor = c;
        }

        // ---------- Texte selon l'arme choisie ----------
        // Dans guide.json, une ligne qui commence par "[attaque] " ne s'affiche que pour une Martial Weapon,
        // "[sort] " que pour Wand / Staff / Sceptre. Sans arme choisie : les deux, préfixées.
        // Type d'arme : celui de l'arme principale du build chargé (Weapon1), sinon le choix manuel (menu ☰ → Weapon)
        string CurWeapon()
        {
            string b = BuildWeaponKey();
            return b ?? settings.weapon;
        }
        string BuildWeaponKey()
        {
            if (build == null || guide.weapons == null) return null;
            foreach (GearItem g in BuildWeapons(BuildLvl()))
            {
                if (g.slot != "Weapon") continue;
                // 1) base connue d'une liste d'armes du guide (règle aussi 1 main / 2 mains)
                string bn = BuildRx.BaseForSearch(g.baseName);
                foreach (KeyValuePair<string, List<WeaponBase>> kv in guide.weapons)
                    foreach (WeaponBase wb in kv.Value)
                        if (string.Equals(BuildRx.BaseForSearch(wb.name), bn, StringComparison.OrdinalIgnoreCase)) return kv.Key;
                // 2) sinon d'après la classe d'arme
                string c = BuildRx.WeaponClass(g.baseName);
                bool two = Regex.IsMatch(bn, @"great|maul|hammer|claymore|longsword|poleaxe|halberd");
                string k = null;
                switch (c ?? "")
                {
                    case "bow": k = "Bow"; break;
                    case "cr": k = "Crossbow"; break;
                    case "spe": k = "Spear"; break;
                    case "tali": k = "Talisman"; break;
                    case "qua": k = "Quarterstaff"; break;
                    case "wa": k = "Wand (caster)"; break;
                    case "stav": k = "Staff (caster)"; break;
                    case "sc": k = "Sceptre (minions)"; break;
                    case "cla": k = "Claw"; break;
                    case "dag": k = "Dagger"; break;
                    case "fla": k = "Flail"; break;
                    case "trap": k = "Traps"; break;
                    case "(one|two) hand mac": k = two ? "Two Hand Mace" : "One Hand Mace"; break;
                    case "(one|two) hand sw": k = two ? "Two Hand Sword" : "One Hand Sword"; break;
                    case "(one|two) hand ax": k = two ? "Two Hand Axe" : "One Hand Axe"; break;
                }
                if (k != null && guide.weapons.ContainsKey(k)) return k;
            }
            return null;
        }
        bool IsSpellWeapon()
        {
            string w = CurWeapon() ?? "";
            return w.Contains("caster") || w.Contains("minions");
        }

        string WeaponText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            bool none = string.IsNullOrEmpty(CurWeapon()), spell = IsSpellWeapon();
            List<string> keep = new List<string>();
            foreach (string line in text.Replace("\\n", "\n").Split('\n'))
            {
                if (line.StartsWith("[attaque] "))
                {
                    if (none) keep.Add(L("Arme d'attaque : ", "Attack weapon: ") + line.Substring(10));
                    else if (!spell) keep.Add(line.Substring(10));
                }
                else if (line.StartsWith("[sort] "))
                {
                    if (none) keep.Add("Wand / Staff / Sceptre : " + line.Substring(7));
                    else if (spell) keep.Add(line.Substring(7));
                }
                else keep.Add(line);
            }
            return string.Join("\n", keep.ToArray());
        }

        // ---------- Build (.build du Build Planner) → GEMS, ÉQUIPEMENT, regex vendor, passifs, conseils ----------
        static string BuildDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"My Games\Path of Exile 2\BuildPlanner");
        }

        BuildFile build; string buildLoaded; DateTime buildStamp;
        List<GearItem> gear = new List<GearItem>();
        int seriesAct = -1;      // acte pour lequel la série de fichiers a été vérifiée
        string seriesNote;       // "passé au fichier X" (affiché dans la zone du changement)

        static BuildFile ReadBuild(string path)
        {
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 32 * 1024 * 1024;
                return js.Deserialize<BuildFile>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch { return null; }
        }

        void LoadBuild()
        {
            build = null; buildLoaded = settings.buildFile; gear = new List<GearItem>();
            if (string.IsNullOrEmpty(settings.buildFile) || !File.Exists(settings.buildFile)) return;
            try { buildStamp = File.GetLastWriteTimeUtc(settings.buildFile); } catch { }
            build = ReadBuild(settings.buildFile);
            if (build != null && build.inventory_slots != null)
                foreach (BuildItem it in build.inventory_slots)
                {
                    GearItem g = BuildText.Parse(it);
                    if (!string.IsNullOrEmpty(g.baseName)) gear.Add(g);
                }
        }

        // Recharge le build si le fichier choisi ou son contenu a changé
        void EnsureBuild()
        {
            if (buildLoaded != settings.buildFile) LoadBuild();
            else if (build != null)
            {
                try { if (File.GetLastWriteTimeUtc(settings.buildFile) != buildStamp) LoadBuild(); } catch { }
            }
        }

        // Level utilisé pour le build : level réel (Client.txt), sinon level conseillé de l'étape
        int BuildLvl() { return playerLevel > 0 ? playerLevel : Math.Max(1, (int)Math.Floor(EffLevel(state.act, state.step))); }

        static bool IsGearSlot(string slot) { return slot != "Flask" && slot != "Charm"; }

        string SlotName(string slot)
        {
            switch (slot)
            {
                case "Helm": return "Helmet";
                case "BodyArmour": return "Body Armour";
                case "Offhand": return "Off-hand";
            }
            return slot;
        }

        // ----- Série de fichiers par acte ("Act 1 - X", "Act 2 - X", "Act 4+ - X"…) -----
        int ActNumber(int a)
        {
            Match m = Regex.Match(guide.acts[a].name ?? "", @"\d+");
            return m.Success ? int.Parse(m.Value) : a + 1;
        }

        readonly Dictionary<string, KeyValuePair<DateTime, BuildFile>> buildPeek = new Dictionary<string, KeyValuePair<DateTime, BuildFile>>();
        BuildFile PeekBuild(string f)
        {
            DateTime t; try { t = File.GetLastWriteTimeUtc(f); } catch { return null; }
            KeyValuePair<DateTime, BuildFile> c;
            if (buildPeek.TryGetValue(f, out c) && c.Key == t) return c.Value;
            BuildFile b = ReadBuild(f);
            buildPeek[f] = new KeyValuePair<DateTime, BuildFile>(t, b);
            return b;
        }

        // Même série : même lien de guide, sinon même nom une fois le préfixe d'acte retiré
        static bool SameSeries(string fa, BuildFile a, string fb, BuildFile b)
        {
            if (a != null && b != null && !string.IsNullOrEmpty(a.link) && a.link == b.link) return true;
            string ka = BuildText.SeriesKey(Path.GetFileNameWithoutExtension(fa)), kb = BuildText.SeriesKey(Path.GetFileNameWithoutExtension(fb));
            return ka.Length >= 8 && ka == kb;
        }

        // En changeant d'acte, passe au fichier de la même série prévu pour cet acte
        void AutoSeries()
        {
            if (seriesAct == state.act) return;
            seriesAct = state.act;
            if (!settings.buildAutoSeries || build == null || string.IsNullOrEmpty(settings.buildFile)) return;
            int n = ActNumber(state.act);
            int[] cur = BuildText.ActRange(Path.GetFileNameWithoutExtension(settings.buildFile));
            if (cur == null || (n >= cur[0] && n <= cur[1])) return;
            string best = null; int bestW = int.MaxValue;
            try
            {
                foreach (string f in Directory.GetFiles(Path.GetDirectoryName(settings.buildFile), "*.build"))
                {
                    if (string.Equals(f, settings.buildFile, StringComparison.OrdinalIgnoreCase)) continue;
                    int[] r = BuildText.ActRange(Path.GetFileNameWithoutExtension(f));
                    if (r == null || n < r[0] || n > r[1]) continue;
                    if (!SameSeries(settings.buildFile, build, f, PeekBuild(f))) continue;
                    if (r[1] - r[0] < bestW) { bestW = r[1] - r[0]; best = f; }
                }
            }
            catch { }
            if (best == null) return;
            settings.buildFile = best;
            LoadBuild();
            seriesNote = L("Build : passé à « ", "Build: switched to « ") + Path.GetFileNameWithoutExtension(best) + " »";
            SaveAll();
        }

        // ----- Bloc ÉQUIPEMENT -----
        bool HasNewGear()
        {
            int lvl = BuildLvl();
            foreach (GearItem g in gear)
                if (IsGearSlot(g.slot) && g.min <= lvl && g.max >= lvl && g.min > state.equipAck) return true;
            return false;
        }

        // Appelé à chaque changement de zone : les nouveaux objets restent affichés dans la zone actuelle + 2 suivantes
        void EquipOnZone()
        {
            seriesNote = null;
            if (HasNewGear())
            {
                state.equipDeltaZones++;
                if (state.equipDeltaZones >= 3) { state.equipAck = BuildLvl(); state.equipDeltaZones = 0; }
            }
            else state.equipDeltaZones = 0;
        }

        string GearLine(GearItem g, int maxStats)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(SlotName(g.slot)).Append(g.swap ? L(" (set 2)", " (set 2)") : "").Append(" : ").Append(g.unique ? "◆ " : "").Append(g.baseName);
            if (g.stats.Count > 0)
            {
                List<string> st = new List<string>();
                BuildProfile prof = Profile();
                foreach (string s in g.stats) { if (!BuildRx.Keep(s, prof)) continue; string x = BuildText.Short(s); if (x.Length > 0 && !st.Contains(x)) st.Add(x); }
                bool more = st.Count > maxStats;
                if (more) st.RemoveRange(maxStats, st.Count - maxStats);
                sb.Append("  (").Append(string.Join(", ", st.ToArray())).Append(more ? "…" : "").Append(")");
            }
            if (g.notes.Count > 0) sb.Append("  ✎ ").Append(string.Join(" ", g.notes.ToArray()));
            return sb.ToString();
        }

        void UpdateEquip(Step st)
        {
            // Onglet BUILD uniquement : l'équipement du palier actuel (grosses upgrades en orange d'abord)
            bool has = gear.Count > 0;
            if (!tabBuild || !has) { hdrEquip.Visible = lblEquip.Visible = false; lblEquip.Text = ""; return; }
            int lvl = BuildLvl();
            StringBuilder sb = new StringBuilder();
            int hot = 0, shown = 0;
            foreach (GearItem g in gear)
            {
                if (g.min > lvl || g.max < lvl || !g.highlight) continue;
                sb.Append("★ ").Append(GearLine(g, 2)).Append('\n');
                hot++;
            }
            foreach (GearItem g in gear)
            {
                if (g.min > lvl || g.max < lvl || g.highlight || !IsGearSlot(g.slot)) continue;
                sb.Append(g.min > state.equipAck ? "✦" : "").Append(GearLine(g, 2)).Append('\n');
                shown++;
            }
            bool show = hot > 0 || shown > 0;
            // Prochain palier d'équipement
            int next = int.MaxValue;
            foreach (GearItem g in gear) if (IsGearSlot(g.slot) && g.min > lvl) next = Math.Min(next, g.min);
            if (show && next <= 100)
            {
                List<string> up = new List<string>();
                foreach (bool hl in new bool[] { true, false })
                    foreach (GearItem g in gear) if (IsGearSlot(g.slot) && g.min == next && g.highlight == hl) { string x = (hl ? "★" : "") + g.baseName; if (!up.Contains(x)) up.Add(x); }
                if (up.Count > 4) { int more = up.Count - 4; up.RemoveRange(4, more); up.Add("+" + more); }
                sb.Append(L("Prochain palier au level ", "Next gear at level ")).Append(next).Append(" : ").Append(string.Join(", ", up.ToArray()));
            }
            hdrEquip.Visible = lblEquip.Visible = show;
            if (!show) { lblEquip.Text = ""; return; }
            string txt = sb.ToString().TrimEnd('\n');
            if (lblEquip.Text != txt) lblEquip.Text = txt;
            hdrEquip.Text = "GEAR TO AIM AT  ·  level " + lvl + (hot > 0 ? L("  ·  ★ = mis en avant par le guide", "  ·  ★ = highlighted by the guide") : "");
            hdrEquip.ForeColor = hot > 0 ? Hot : EquipCol;
        }

        // Grosses upgrades du palier actuel pas encore vues dans l'onglet BUILD
        // Notification de l'onglet campagne : seulement les nouvelles armes du build à ton level (★ = mise en avant par le guide)
        List<string> HotBases()
        {
            List<string> r = new List<string>();
            int lvl = BuildLvl();
            foreach (bool hl in new bool[] { true, false })
                foreach (GearItem g in gear)
                {
                    if (g.slot != "Weapon" || g.swap || g.highlight != hl || g.min > lvl || g.max < lvl || g.min <= state.hotAck) continue;
                    string n = (hl ? "★ " : "") + g.baseName;
                    if (!r.Contains(n)) r.Add(n);
                }
            return r;
        }

        // Onglet BUILD : nom du build, ascendancy, prochain passif, changement de fichier
        void UpdateBuildInfo()
        {
            if (!tabBuild) { lblBuildInfo.Visible = false; return; }
            StringBuilder sb = new StringBuilder();
            if (build == null) sb.Append(L("Aucun build choisi : ☰ → Personnage → Build (fichier .build du Build Planner du jeu).", "No build selected: ☰ → Character → Build (in-game Build Planner .build file)."));
            else
            {
                sb.Append(build.name ?? Path.GetFileNameWithoutExtension(settings.buildFile));
                string asc = BuildText.Ascendancy(build);
                if (asc != null) sb.Append("  ·  Ascendancy : ").Append(asc);
                string pas = NextPassiveText();
                if (pas != null) sb.Append('\n').Append(pas);
                if (seriesNote != null) sb.Append("\n↻ ").Append(seriesNote);
            }
            lblBuildInfo.Text = sb.ToString();
            lblBuildInfo.Visible = true;
        }

        // Onglet CAMPAGNE : une ligne qui signale ce qu'il y a de nouveau dans l'onglet BUILD
        void UpdateNotif()
        {
            List<string> parts = new List<string>();
            if (build != null || gear.Count > 0)
            {
                List<string> hot = HotBases();
                if (hot.Count > 0) parts.Add(L("⚔ Upgrade d'arme : ", "⚔ Weapon upgrade: ") + string.Join(", ", hot.Count > 2 ? hot.GetRange(0, 2).ToArray() : hot.ToArray()) + (hot.Count > 2 ? " +" + (hot.Count - 2) : ""));
                if (build != null && build.skills != null && HasNewGems()) parts.Add(L("✦ nouvelles gems", "✦ new gems"));
                if (seriesNote != null) parts.Add("↻ " + seriesNote);
            }
            bool on = parts.Count > 0;
            lblNotif.Text = on ? string.Join("  ·  ", parts.ToArray()) + L("  → onglet BUILD", "  → BUILD tab") : "";
            lblNotif.Visible = on && !tabBuild;
            btnGems.Visible = true;
            btnGems.Text = tabBuild ? L("GUIDE", "GUIDE") : (on ? "BUILD !" : "BUILD");
            btnGems.ForeColor = tabBuild ? Gold : on ? Hot : Fg;
        }

        // Bascule Campagne / Build. Quitter l'onglet BUILD marque gems et objets comme vus.
        void SetTab(bool b)
        {
            if (b == tabBuild) return;
            if (b) state.hotAck = BuildLvl();
            else { state.gemAck = GemLevel(); state.equipAck = BuildLvl(); state.gemDeltaZones = 0; state.equipDeltaZones = 0; seriesNote = null; }
            tabBuild = b;
            RefreshView(); SaveAll();
        }

        // Visibilité des blocs selon l'onglet
        void ApplyTab()
        {
            bool c = !tabBuild;
            foreach (Control x in new Control[] { lblZone, hdrXp, lblXp, lblXpWhy, lblLevel, hdrRoute, lblRoute, hdrObj, lblTitle, lblText, lblWeapon }) x.Visible = c;
            lblActTime.Visible = c && settings.showActTime;
            lblNext.Visible = c && settings.showNext;
            if (!c) lblBonus.Visible = false;
            if (tabBuild) lblAct.Text = "BUILD";
            btnPrev.Visible = btnNext.Visible = c; // onglet BUILD : place pour le titre
        }

        // ----- Regex vendor générées à partir du build -----
        // Morceaux de regex : stats essentielles du profil d'abord, puis les stats des objets du guide qui servent au build
        // (stat n°1 de chaque objet, puis n°2…)
        static List<string> RoundRobin(List<GearItem> items, BuildProfile p, List<string> core)
        {
            List<string> f = new List<string>(core);
            int max = 0;
            foreach (GearItem g in items) max = Math.Max(max, g.stats.Count);
            for (int i = 0; i < max; i++)
                foreach (GearItem g in items)
                    if (i < g.stats.Count && BuildRx.Keep(g.stats[i], p)) { string x = BuildRx.Frag(g.stats[i]); if (x != null) f.Add(x); }
            return f;
        }

        // Armes du build pour ce level : celles du palier actuel, sinon celles du palier le plus proche
        // (le fichier, puis les autres fichiers de la même série). Un Talisman au level 36 l'est aussi au level 12.
        List<GearItem> BuildWeapons(int lvl)
        {
            List<GearItem> res = NearestWeapons(gear, lvl);
            if (res.Count > 0 || string.IsNullOrEmpty(settings.buildFile)) return res;
            List<GearItem> all = new List<GearItem>();
            try
            {
                foreach (string f in Directory.GetFiles(Path.GetDirectoryName(settings.buildFile), "*.build"))
                {
                    if (string.Equals(f, settings.buildFile, StringComparison.OrdinalIgnoreCase)) continue;
                    BuildFile b = PeekBuild(f);
                    if (b == null || b.inventory_slots == null || !SameSeries(settings.buildFile, build, f, b)) continue;
                    foreach (BuildItem it in b.inventory_slots) { GearItem g = BuildText.Parse(it); if (!string.IsNullOrEmpty(g.baseName)) all.Add(g); }
                }
            }
            catch { }
            return NearestWeapons(all, lvl);
        }

        // Armes du set principal (Weapon1 / Offhand1) au palier le plus proche, emplacement par emplacement.
        // Le 2e set (Weapon2 / Offhand2, ex. Talisman pour Pounce sur un build arc) ne sert que s'il n'y a pas de set principal.
        static List<GearItem> NearestWeapons(List<GearItem> items, int lvl)
        {
            foreach (bool swap in new bool[] { false, true })
            {
                List<GearItem> res = new List<GearItem>();
                foreach (string slot in new string[] { "Weapon", "Offhand" })
                {
                    List<GearItem> near = new List<GearItem>();
                    int best = int.MaxValue;
                    foreach (GearItem g in items)
                    {
                        if (g.unique || g.slot != slot || g.swap != swap || BuildRx.WeaponClass(g.baseName) == null) continue;
                        int d = lvl < g.min ? g.min - lvl : lvl > g.max ? lvl - g.max : 0;
                        if (d < best) { best = d; near.Clear(); }
                        if (d == best) near.Add(g);
                    }
                    res.AddRange(near);
                }
                if (res.Count > 0) return res;
            }
            return new List<GearItem>();
        }

        // Ajoute les lignes ★ Bases et 🎯 Build (une seule regex : armes du build + armure / bijoux, stats du profil).
        // Renvoie true si la regex Build est faite (elle remplace alors les regex génériques Weapon / Défense).
        bool BuildVendorRows(List<KeyValuePair<string, string>> rows)
        {
            BuildProfile prof = Profile();
            if (gear.Count == 0 && prof == null) return false;
            int lvl = BuildLvl();
            List<GearItem> act = new List<GearItem>();
            foreach (GearItem g in gear) if (IsGearSlot(g.slot) && g.min <= lvl && g.max >= lvl) act.Add(g);

            // ★ Bases exactes du guide (mises en avant d'abord)
            List<string> bases = new List<string>();
            foreach (bool hl in new bool[] { true, false })
                foreach (GearItem g in act)
                    if (!g.unique && g.highlight == hl) { string b = BuildRx.BaseForSearch(g.baseName); if (b.Length > 2 && !bases.Contains(b)) bases.Add(b); }
            if (bases.Count > 0)
            {
                string bx = "";
                foreach (string b in bases) { string t = bx.Length == 0 ? b : bx + "|" + b; if (t.Length + 2 > 250) break; bx = t; }
                bx = "\"" + bx + "\"";
                rows.Add(new KeyValuePair<string, string>(L("Bases du build : ", "Bases (build): ") + bases.Count + L(" bases à ton level  (", " bases at your level  (") + bx.Length + "/250)", bx));
            }

            // 🎯 Build : classes d'arme du build + armure / bijoux, stats essentielles du profil puis stats utiles des objets du guide
            List<GearItem> wItems = BuildWeapons(lvl);
            List<string> cls = new List<string>(), wNames = new List<string>();
            foreach (GearItem g in wItems)
            {
                string c = BuildRx.WeaponClass(g.baseName);
                if (!cls.Contains(c)) cls.Add(c);
                string kind = g.baseName.Substring(g.baseName.LastIndexOf(' ') + 1);
                if (!wNames.Contains(kind)) wNames.Add(kind);
            }
            List<GearItem> aItems = new List<GearItem>();
            foreach (GearItem g in act) if (BuildRx.ArmourClass(g.slot) != null && !g.unique && g.stats.Count > 0) aItems.Add(g);
            if (prof == null && (wItems.Count == 0 || aItems.Count < 2)) return false;
            foreach (string c in new string[] { "he", "bod", "gl", "boo", "be", "am", "ri" }) cls.Add(c);
            List<string> core = BuildRx.Core(prof, false);
            core.AddRange(BuildRx.Core(prof, true));
            List<GearItem> items = new List<GearItem>(wItems);
            items.AddRange(aItems);
            string pre = "\"s: (" + string.Join("|", cls.ToArray()) + ")\" \"";
            string mods = BuildRx.Join(RoundRobin(items, prof, core), 250 - pre.Length - 1);
            if (mods.Length == 0) return false;
            string rx = pre + mods + "\"";
            string what = (wNames.Count > 0 ? string.Join("/", wNames.ToArray()) + L(" + armure", " + armour") : L("Armure", "Armour"))
                + (prof != null ? " · " + ProfileLabel(prof) : "");
            rows.Add(new KeyValuePair<string, string>("Build : " + what + "  (" + rx.Length + "/250)", rx));
            return true;
        }

        string ProfileLabel(BuildProfile p)
        {
            List<string> t = new List<string>();
            if (p.attack) t.Add(p.melee ? L("attaque mêlée", "melee attack") : p.projectile ? L("attaque à distance", "ranged attack") : L("attaque", "attack"));
            if (p.spell) t.Add(L("sorts", "spells"));
            if (p.minion) t.Add("minions");
            if (p.es) t.Add("ES"); if (p.evasion) t.Add("Evasion"); if (p.armour) t.Add("Armour");
            return string.Join(" · ", t.ToArray());
        }

        // ----- Passifs (fichiers maxroll : "Allocation Step #N" / "Next node: X") -----
        int QuestPassivePoints()
        {
            int n = 0;
            for (int a = 0; a <= state.act && a < guide.acts.Count; a++)
                for (int s = 0; s < guide.acts[a].steps.Count && (a < state.act || s < state.step); s++)
                {
                    Match m = Regex.Match(guide.acts[a].steps[s].bonus ?? "", @"\+(\d+) Passive");
                    if (m.Success) n += int.Parse(m.Groups[1].Value);
                }
            return n;
        }

        string NextPassiveText()
        {
            if (build == null || build.passives == null) return null;
            int lvl = BuildLvl();
            Dictionary<int, string> steps = new Dictionary<int, string>();
            foreach (BuildPassive p in build.passives)
            {
                if (string.IsNullOrEmpty(p.additional_text)) continue;
                if (p.level_interval != null && p.level_interval.Count > 1 && (lvl < p.level_interval[0] || lvl > p.level_interval[1])) continue;
                string t = BuildText.Strip(p.additional_text);
                Match a = Regex.Match(t, @"Allocation Step #(\d+)"), nx = Regex.Match(t, @"Next node:\s*([^\r\n]+)");
                if (a.Success && nx.Success) steps[int.Parse(a.Groups[1].Value)] = nx.Groups[1].Value.Trim();
            }
            int pts = lvl - 1 + QuestPassivePoints();
            string next;
            if (pts < 1 || !steps.TryGetValue(pts, out next)) return null;
            return L("🌳 Prochain passif (point n°", "🌳 Next passive (point #") + (pts + 1) + ") : " + next;
        }

        // ----- Description / notes -----
        List<string> DescLines()
        {
            List<string> r = new List<string>();
            if (build == null || string.IsNullOrEmpty(build.description)) return r;
            foreach (string l in BuildText.Strip(build.description).Replace("\r", "").Split('\n'))
            {
                string t = l.Trim().TrimStart('-', '•', '*').Trim();
                if (t.Length > 0) r.Add(t);
            }
            return r;
        }

        // Conseils de la description qui citent la zone (« Tame … at the Jungle Ruins in Act 3 »)
        List<string> TipsForZone(string zone)
        {
            List<string> r = new List<string>();
            if (string.IsNullOrEmpty(zone)) return r;
            string z = zone.StartsWith("The ") ? zone.Substring(4) : zone;
            if (z.Length < 5) return r;
            foreach (string l in DescLines())
                if (Regex.IsMatch(l, @"\b" + Regex.Escape(z) + @"\b", RegexOptions.IgnoreCase)) r.Add(l);
            return r;
        }

        static string NoteText(string raw)
        {
            List<string> r = new List<string>();
            foreach (string l in BuildText.Strip(raw).Replace("\r", "").Split('\n'))
            {
                string t = l.Trim();
                if (t.Length == 0 || t == "Notes" || t.StartsWith("---")) continue;
                r.Add(t);
            }
            return string.Join(" ", r.ToArray());
        }

        static bool IsWebLink(string s) { return !string.IsNullOrEmpty(s) && (s.StartsWith("https://") || s.StartsWith("http://")); }

        string BuildNotesText()
        {
            if (build == null) return L("(aucun build choisi)", "(no build selected)");
            StringBuilder sb = new StringBuilder();
            sb.Append(build.name ?? Path.GetFileNameWithoutExtension(settings.buildFile)).Append('\n');
            if (!string.IsNullOrEmpty(build.author)) sb.Append(L("Auteur : ", "Author: ")).Append(build.author).Append('\n');
            string asc = BuildText.Ascendancy(build);
            if (asc != null) sb.Append("Ascendancy : ").Append(asc).Append('\n');
            if (IsWebLink(build.link)) sb.Append(L("Guide : ", "Guide: ")).Append(build.link).Append('\n');
            List<string> desc = DescLines();
            if (desc.Count > 0)
            {
                sb.Append(L("\nCONSEILS DU GUIDE\n", "\nGUIDE TIPS\n"));
                foreach (string l in desc) sb.Append("• ").Append(l).Append('\n');
            }
            if (gear.Count > 0)
            {
                sb.Append(L("\nÉQUIPEMENT (★ = base mise en avant par le guide)\n", "\nGEAR (★ = base highlighted by the guide)\n"));
                List<GearItem> sorted = new List<GearItem>(gear);
                sorted.Sort(delegate(GearItem x, GearItem y) { return x.min != y.min ? x.min.CompareTo(y.min) : 0; });
                int lastMin = -1;
                foreach (GearItem g in sorted)
                {
                    if (g.min != lastMin) { sb.Append(L("Level ", "Level ")).Append(g.min).Append(g.max < 100 ? "-" + g.max : "+").Append(" :\n"); lastMin = g.min; }
                    sb.Append("  ").Append(g.highlight ? "★ " : "").Append(GearLine(g, 8)).Append('\n');
                }
            }
            if (build.skills != null)
            {
                bool any = false;
                foreach (BuildSkill sk in build.skills)
                {
                    if (string.IsNullOrEmpty(sk.additional_text)) continue;
                    string n = NoteText(sk.additional_text);
                    if (n.Length == 0 || sb.ToString().Contains(GemName(sk.id) + " : " + n)) continue;
                    if (!any) { sb.Append(L("\nNOTES DES GEMS\n", "\nGEM NOTES\n")); any = true; }
                    sb.Append("• ").Append(GemName(sk.id)).Append(" : ").Append(n).Append('\n');
                }
            }
            string pas = NextPassiveText();
            if (pas != null) sb.Append('\n').Append(pas).Append(L("\n(compte : level - 1 + Passive Points de quête déjà récupérés)", "\n(count: level - 1 + quest Passive Points already collected)")).Append('\n');
            return sb.ToString();
        }

        ToolStripMenuItem BuildMenu()
        {
            string cur = string.IsNullOrEmpty(settings.buildFile) ? L("(aucun)", "(none)") : Path.GetFileNameWithoutExtension(settings.buildFile);
            ToolStripMenuItem bi = new ToolStripMenuItem("Build : " + cur);
            ToolStripMenuItem none = new ToolStripMenuItem(L("Aucun (masque les blocs GEMS / ÉQUIPEMENT)", "None (hides the GEMS / GEAR blocks)"));
            none.Checked = string.IsNullOrEmpty(settings.buildFile);
            none.Click += delegate { settings.buildFile = ""; state.gemAck = 0; state.gemDeltaZones = 0; state.equipAck = 0; state.equipDeltaZones = 0; LoadBuild(); RefreshView(); SaveAll(); };
            bi.DropDownItems.Add(none);
            string dir = BuildDir();
            string[] files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.build") : new string[0];
            Array.Sort(files, delegate(string x, string y) { return File.GetLastWriteTime(y).CompareTo(File.GetLastWriteTime(x)); });
            foreach (string f in files)
            {
                string path = f;
                ToolStripMenuItem it = new ToolStripMenuItem(Path.GetFileNameWithoutExtension(f));
                it.Checked = string.Equals(f, settings.buildFile, StringComparison.OrdinalIgnoreCase);
                it.Click += delegate
                {
                    // Même série (autre acte du même guide) : on garde les gems / objets déjà vus
                    bool same = build != null && SameSeries(settings.buildFile, build, path, PeekBuild(path));
                    settings.buildFile = path;
                    if (!same) { state.gemAck = 0; state.gemDeltaZones = 0; state.equipAck = 0; state.equipDeltaZones = 0; }
                    seriesAct = state.act; // choix manuel : pas de changement automatique avant le prochain acte
                    LoadBuild(); RefreshView(); SaveAll();
                };
                bi.DropDownItems.Add(it);
            }
            if (files.Length == 0) bi.DropDownItems.Add(new ToolStripMenuItem(L("(aucun fichier .build trouvé)", "(no .build file found)")) { Enabled = false });
            bi.DropDownItems.Add(new ToolStripSeparator());
            bi.DropDownItems.Add(Check(L("Changer de fichier tout seul à chaque acte (« Act 1 - … » → « Act 2 - … »)", "Switch file by itself each act (« Act 1 - … » → « Act 2 - … »)"), settings.buildAutoSeries, delegate
            {
                settings.buildAutoSeries = !settings.buildAutoSeries; seriesAct = -1; RefreshView(); SaveAll();
            }));
            ToolStripMenuItem notes = new ToolStripMenuItem(L("Notes du build (conseils, équipement, gems)…", "Build notes (tips, gear, gems)…"), null, delegate { ShowHelp(L("Notes du build", "Build notes"), BuildNotesText()); });
            notes.Enabled = build != null;
            bi.DropDownItems.Add(notes);
            if (build != null && IsWebLink(build.link))
            {
                string link = build.link;
                bi.DropDownItems.Add(L("Ouvrir le guide du build (navigateur)", "Open the build guide (browser)"), null, delegate { try { Process.Start(link); } catch { } });
            }
            bi.DropDownItems.Add(L("Ouvrir le dossier BuildPlanner", "Open the BuildPlanner folder"), null, delegate
            {
                try { Process.Start(Directory.Exists(dir) ? dir : Path.GetDirectoryName(dir)); } catch { }
            });
            return bi;
        }

        // Table des gems (gems.tsv, tirée de Path of Building + poe2db pour les classes 1.0) : id du fichier .build → nom en jeu + tier
        Dictionary<string, KeyValuePair<string, int>> gemTable;
        Dictionary<string, string> gemIdByName; // nom normalisé → id (repli si l'id du fichier .build n'est pas dans la table)
        static string NameKey(string n) { return Regex.Replace((n ?? "").ToLowerInvariant(), "[^a-z0-9]", ""); }

        void LoadGemTable()
        {
            gemTable = new Dictionary<string, KeyValuePair<string, int>>(StringComparer.OrdinalIgnoreCase);
            gemTags = new Dictionary<string, string[]>();
            gemIdByName = new Dictionary<string, string>();
            try
            {
                foreach (string line in File.ReadAllLines(Path.Combine(baseDir, "gems.tsv"), Encoding.UTF8))
                {
                    if (line.StartsWith("#")) continue;
                    string[] p = line.Split('\t');
                    if (p.Length < 3) continue;
                    int tier; int.TryParse(p[2], out tier);
                    gemTable[p[0]] = new KeyValuePair<string, int>(p[1], tier);
                    // 5e colonne : tags de la gem (spell, attack, melee, minion, cold…)
                    string[] tg = p.Length > 4 && p[4].Length > 0 ? p[4].Split(',') : new string[0];
                    gemTags[p[0].ToLowerInvariant().Replace("/items/gem/", "/items/gems/")] = tg;
                    // les fichiers .build écrivent parfois "Items/Gem/" au lieu de "Items/Gems/"
                    gemTable[p[0].Replace("/Items/Gems/", "/Items/Gem/")] = gemTable[p[0]];
                    gemTable[p[0].Replace("/Items/Gem/", "/Items/Gems/")] = gemTable[p[0]];
                    string nk = NameKey(p[1]) + (p.Length > 3 && p[3] == "1" ? "#s" : "");
                    if (!gemIdByName.ContainsKey(nk)) gemIdByName[nk] = p[0];
                }
            }
            catch { }
        }

        // Id connu de la table : tel quel, sinon d'après le nom déduit de l'id (SkillGemViperStrike → Viper Strike)
        string KnownGemId(string id)
        {
            if (gemTable == null) LoadGemTable();
            if (id == null) return null;
            if (gemTable.ContainsKey(id)) return id;
            string tail = id.Substring(id.LastIndexOf('/') + 1);
            string k = NameKey(GemNameGuess(id)) + (tail.StartsWith("SupportGem") ? "#s" : "");
            string r;
            return gemIdByName.TryGetValue(k, out r) ? r : null;
        }

        // Level de personnage requis par niveau de gem (tier N = gem taillée au niveau N)
        static readonly int[] GemLevelReq = { 1, 3, 6, 10, 14, 18, 22, 26, 31, 36, 41, 46, 52, 58, 64, 66, 72, 78, 84, 90 };

        KeyValuePair<string, int> GemInfo(string id)
        {
            if (gemTable == null) LoadGemTable();
            KeyValuePair<string, int> v;
            string kid = KnownGemId(id);
            if (kid != null && gemTable.TryGetValue(kid, out v)) return v;
            return new KeyValuePair<string, int>(GemNameGuess(id), 0);
        }

        static string GemNameGuess(string id)
        {
            if (string.IsNullOrEmpty(id)) return "?";
            string n = id.Substring(id.LastIndexOf('/') + 1);
            if (n.StartsWith("SkillGem")) n = n.Substring(8);
            else if (n.StartsWith("SupportGem")) n = n.Substring(10);
            string suffix = "";
            foreach (string[] r in new string[][] { new[] { "Four", " IV" }, new[] { "Three", " III" }, new[] { "Two", " II" } })
                if (n.Length > r[0].Length && n.EndsWith(r[0])) { n = n.Substring(0, n.Length - r[0].Length); suffix = r[1]; break; }
            n = Regex.Replace(n, @"(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
            n = Regex.Replace(n, @"(?<=\S) (Of|The|And|To) ", m => " " + m.Groups[1].Value.ToLower() + " ");
            return n + suffix;
        }

        string GemName(string id) { return GemInfo(id).Key; }

        Dictionary<string, string[]> gemTags;
        string[] GemTags(string id)
        {
            if (gemTable == null) LoadGemTable();
            string[] t;
            string kid = KnownGemId(id);
            return kid != null && gemTags.TryGetValue(kid.ToLowerInvariant().Replace("/items/gem/", "/items/gems/"), out t) ? t : new string[0];
        }

        // Profil du build au level donné (gems actives + passifs) ; null sans build
        BuildFile profileFor; int profileLvl = -1; BuildProfile profileCache;
        BuildProfile Profile()
        {
            if (build == null || build.skills == null || build.skills.Count == 0) return null;
            int lvl = BuildLvl();
            if (profileFor == build && profileLvl == lvl) return profileCache;
            List<string[]> sk = new List<string[]>();
            foreach (BuildSkill s in build.skills) if (MinLvl(s) <= lvl && MaxLvl(s) >= lvl) sk.Add(GemTags(s.id));
            List<string> pas = new List<string>();
            if (build.passives != null)
                foreach (BuildPassive p in build.passives)
                {
                    if (p.level_interval != null && p.level_interval.Count > 1 && (lvl < p.level_interval[0] || lvl > p.level_interval[1])) continue;
                    pas.Add(Regex.Replace(p.id ?? "", @"\d+_*$", ""));
                }
            profileFor = build; profileLvl = lvl; profileCache = BuildProfile.From(sk, pas);
            return profileCache;
        }

        static int MinLvl(BuildSkill s) { return s.level_interval != null && s.level_interval.Count > 0 ? s.level_interval[0] : 0; }
        static int MaxLvl(BuildSkill s) { return s.level_interval != null && s.level_interval.Count > 1 ? s.level_interval[1] : 100; }

        // Level à partir duquel la gem est utilisable : palier du guide, et au plus tôt le level requis par son tier
        int Avail(BuildSkill s)
        {
            int tier = GemInfo(s.id).Value;
            int req = tier <= 0 ? 1 : GemLevelReq[Math.Min(tier, GemLevelReq.Length) - 1];
            return Math.Max(Math.Max(1, MinLvl(s)), req);
        }
        int AvailSup(BuildSkill skill, BuildSkill sup) { return Math.Max(Avail(skill), Avail(sup)); }


        int GemLevel() { return BuildLvl(); }

        // Nouvelles gems débloquées depuis le dernier level "vu"
        bool HasNewGems()
        {
            if (build == null || build.skills == null) return false;
            int lvl = GemLevel();
            foreach (BuildSkill sk in build.skills)
            {
                if (MaxLvl(sk) < lvl) continue;
                int a = Avail(sk);
                if (a <= lvl && a > state.gemAck) return true;
                if (a <= lvl && sk.support_skills != null)
                    foreach (BuildSkill sp in sk.support_skills)
                    {
                        int b = AvailSup(sk, sp);
                        if (MaxLvl(sp) >= lvl && b <= lvl && b > state.gemAck) return true;
                    }
            }
            return false;
        }

        // Appelé à chaque changement de zone : les nouvelles gems restent affichées dans la zone actuelle + 2 suivantes
        void GemsOnZone()
        {
            if (HasNewGems())
            {
                state.gemDeltaZones++;
                if (state.gemDeltaZones >= 3) { state.gemAck = GemLevel(); state.gemDeltaZones = 0; }
            }
            else state.gemDeltaZones = 0;
        }

        void UpdateGems()
        {
            // Onglet BUILD uniquement : toutes les gems du build à ton level (✦ = nouvelles)
            bool gemsAll = true;
            bool has = build != null && build.skills != null && build.skills.Count > 0;
            bool show = tabBuild && has;
            hdrGems.Visible = lblGems.Visible = show;
            if (!show) { lblGems.Text = ""; return; }

            int lvl = GemLevel();
            StringBuilder sb = new StringBuilder();
            foreach (BuildSkill sk in build.skills)
            {
                int a = Avail(sk);
                if (a > lvl || MaxLvl(sk) < lvl) continue;
                bool newSkill = a > state.gemAck;
                List<string> sup = new List<string>();
                bool anyNewSup = false;
                if (sk.support_skills != null)
                    foreach (BuildSkill sp in sk.support_skills)
                    {
                        int b = AvailSup(sk, sp);
                        if (b > lvl || MaxLvl(sp) < lvl) continue;
                        bool n = b > state.gemAck;
                        anyNewSup |= n;
                        if (gemsAll || newSkill || n) sup.Add((n ? "✦" : "") + GemName(sp.id));
                    }
                // Vue normale : seulement ce qui est nouveau (skill nouvelle avec ses supports, ou supports à ajouter)
                if (!gemsAll && !newSkill && !anyNewSup) continue;
                sb.Append(newSkill ? "✦" : "").Append(GemName(sk.id));
                if (sup.Count > 0) sb.Append(newSkill || gemsAll ? " : " : " : + ").Append(string.Join(", ", sup.ToArray()));
                sb.Append("\n");
                // Note du guide sur la gem (liste complète, ou gem nouvelle)
                if ((gemsAll || newSkill) && !string.IsNullOrEmpty(sk.additional_text))
                {
                    string note = NoteText(sk.additional_text);
                    if (note.Length > 0) sb.Append("   ✎ ").Append(note).Append("\n");
                }
            }
            // Prochain palier
            int next = int.MaxValue;
            foreach (BuildSkill sk in build.skills)
            {
                if (MaxLvl(sk) < lvl) continue;
                int a = Avail(sk);
                if (a > lvl) next = Math.Min(next, a);
                if (sk.support_skills != null)
                    foreach (BuildSkill sp in sk.support_skills) { int b = AvailSup(sk, sp); if (b > lvl) next = Math.Min(next, b); }
            }
            if (next != int.MaxValue && next <= 100)
            {
                List<string> up = new List<string>();
                foreach (BuildSkill sk in build.skills)
                {
                    if (Avail(sk) == next) { up.Add(GemName(sk.id)); continue; }
                    if (Avail(sk) < next && sk.support_skills != null)
                        foreach (BuildSkill sp in sk.support_skills) if (AvailSup(sk, sp) == next) up.Add(GemName(sp.id) + " (" + GemName(sk.id) + ")");
                }
                sb.Append(L("Prochain au level ", "Next at level ")).Append(next).Append(" : ").Append(string.Join(", ", up.ToArray()));
            }
            string txt = sb.ToString().TrimEnd('\n');
            if (lblGems.Text != txt) lblGems.Text = txt;
            hdrGems.Text = L("GEMS  ·  level ", "GEMS  ·  level ") + lvl + L("  ·  ✦ = nouvelle", "  ·  ✦ = new");
        }

        // ---------- Chrono ----------
        long Elapsed() { return elapsedBase + sw.ElapsedMilliseconds; }

        bool manualPause; // pause demandée par l'utilisateur : pas de reprise auto sur changement de zone
        bool forceShow; // overlay affiché à la main depuis l'icône alors que le jeu est fermé
        bool gameWasOpen, pausedByClose; // pause automatique quand la fenêtre du jeu disparaît

        void ToggleTimer()
        {
            if (sw.IsRunning) { sw.Stop(); manualPause = true; }
            else { sw.Start(); manualPause = false; }
            UpdateTimer();
            SaveAll();
        }

        static string Fmt(long ms)
        {
            if (ms < 0) ms = 0;
            TimeSpan t = TimeSpan.FromMilliseconds(ms);
            return t.TotalHours >= 1 ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                                     : string.Format("{0:00}:{1:00}", t.Minutes, t.Seconds);
        }

        void UpdateTimer()
        {
            long e = Elapsed();
            lblTimer.Text = Fmt(e);
            lblTimer.ForeColor = sw.IsRunning ? Green : Dim;
            string ic = sw.IsRunning ? "⏸" : "▶";
            if (btnTimer.Text != ic) btnTimer.Text = ic;
            btnTimer.ForeColor = sw.IsRunning ? Dim : Gold;
            long start = ActStart(state.act);
            string actPart = start >= 0 ? "Act : " + Fmt(e - start) : "";
            if (state.act < state.bestActTimes.Count && state.bestActTimes[state.act] > 0)
                actPart += "   (record " + Fmt(state.bestActTimes[state.act]) + ")";
            if (sw.IsRunning) pausedByClose = false;
            if (!sw.IsRunning) actPart += e == 0 ? L("   ⏸ démarre au 1er ▶", "   ⏸ starts on first ▶") : (pausedByClose ? L("   ⏸ jeu fermé", "   ⏸ game closed") : L("   ⏸ en pause", "   ⏸ paused"));
            string logTxt = logPath != null ? "● log" : (settings.logEnabled ? L("○ log introuvable", "○ log not found") : "○ log off");
            lblActTime.Text = logTxt + "      " + actPart;
            UpdateZoneTime();
        }

        // ---------- Affichage ----------
        string TypeTag(string type)
        {
            switch (type)
            {
                case "town": return L("⌂ VILLE  ", "⌂ TOWN  ");
                case "boss": return "⚔ ";
                case "bonus": return "★ ";
                case "optional": return L("(optionnel) ", "(optional) ");
                default: return "";
            }
        }

        // ---------- Niveaux & armes ----------
        void FillWeaponItems(ToolStripItemCollection items)
        {
            if (guide.weapons == null) return;
            foreach (string key in guide.weapons.Keys)
            {
                string k = key;
                ToolStripMenuItem it = new ToolStripMenuItem(k);
                it.Checked = k == CurWeapon();
                it.Click += delegate { settings.weapon = k; RefreshView(); SaveAll(); };
                items.Add(it);
            }
        }

        void ShowWeaponMenu(Control anchor, Point p)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add(PoeMenuRenderer.Header("Weapon"));
            FillWeaponItems(m.Items);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(L("Aide-mémoire : Weapon crafting", "Cheat sheet: Weapon crafting"), null, delegate { ShowHelp("Weapon crafting", guide.weaponGuide); });
            StyleMenu(m);
            m.Show(anchor, p);
        }

        void ShowHelp(string title, string text)
        {
            Form f = new Form();
            f.Text = "PoE2 Guide — " + title;
            f.BackColor = Bg; f.ForeColor = Fg;
            f.Size = new Size(S(560), S(620));
            f.StartPosition = FormStartPosition.CenterParent;
            f.TopMost = TopMost;
            TextBox tb = new TextBox();
            tb.Multiline = true; tb.ReadOnly = true; tb.ScrollBars = ScrollBars.Vertical;
            tb.Dock = DockStyle.Fill; tb.BorderStyle = BorderStyle.None;
            tb.BackColor = Bg; tb.ForeColor = Fg;
            tb.Font = new Font("Segoe UI", settings.fontSize);
            tb.Text = (text ?? L("(vide dans guide.json)", "(empty in guide.json)")).Replace("\r\n", "\n").Replace("\n", "\r\n");
            tb.Select(0, 0);
            f.Padding = new Padding(S(10));
            f.Controls.Add(tb);
            f.Show(this);
        }

        // Niveau estimé à une étape : son "level" s'il existe ; en ville, le niveau conseillé
        // de la prochaine zone (= ton niveau en sortant de la ville) ; sinon le dernier connu.
        double EffLevel(int act, int step)
        {
            Step st = guide.acts[act].steps[step];
            if (st.level > 0) return st.level;
            if (IsTown(st))
            {
                for (int a = act; a < guide.acts.Count; a++)
                    for (int s = (a == act ? step + 1 : 0); s < guide.acts[a].steps.Count; s++)
                        if (guide.acts[a].steps[s].level > 0) return guide.acts[a].steps[s].level;
            }
            for (int a = act; a >= 0; a--)
            {
                int s0 = a == act ? step : guide.acts[a].steps.Count - 1;
                for (int s = s0; s >= 0; s--)
                    if (guide.acts[a].steps[s].level > 0) return guide.acts[a].steps[s].level;
            }
            return 1;
        }

        // Où aller : "route" du guide, sinon la zone de la prochaine étape obligatoire
        string RouteText(int act, int step)
        {
            Step st = guide.acts[act].steps[step];
            if (!string.IsNullOrEmpty(st.route)) return st.route;
            int a = act, s = step;
            while (true)
            {
                s++;
                if (s >= guide.acts[a].steps.Count) { a++; s = 0; if (a >= guide.acts.Count) return L("fin du guide", "end of guide"); }
                Step n = guide.acts[a].steps[s];
                if (n.type == "optional") continue;
                return n.zone == st.zone ? L("reste dans ", "stay in ") + st.zone : st.zone + " → " + n.zone;
            }
        }

        // Niveau visé en quittant l'étape = niveau conseillé de la prochaine étape qui en a un
        double NextLevel(int act, int step)
        {
            for (int a = act; a < guide.acts.Count; a++)
                for (int s = (a == act ? step + 1 : 0); s < guide.acts[a].steps.Count; s++)
                    if (guide.acts[a].steps[s].level > 0) return guide.acts[a].steps[s].level;
            return EffLevel(act, step);
        }

        // Faut-il tuer des monstres ici ? Base = guide (clear/path/rush), ajustée avec ton level réel.
        // Un seul verdict, cohérent : base du guide, corrigée par ton level réel.
        //  - trop haut pour la zone → RUSH ; en retard sur le level d'entrée → un cran au-dessus ;
        //  - level de sortie déjà atteint → un cran en dessous. La note du guide ne s'affiche que si rien n'a changé le verdict.
        void UpdateXpAdvice(Step st, bool town, bool live, double rec, double outLv, bool inZone, double mult)
        {
            string catchUp = live ? CatchUpText(town ? outLv : rec) : null;
            if (town || string.IsNullOrEmpty(st.xp))
            {
                lblXp.Text = "";
                lblXpWhy.Text = (town ? L("En ville : rien à tuer.", "In town: nothing to kill.") : "") + (catchUp != null ? (town ? "\n" : "") + catchUp : "");
                lblXpWhy.ForeColor = catchUp != null ? Orange : Dim;
                return;
            }
            int rank = st.xp == "clear" ? 2 : st.xp == "rush" ? 0 : 1;
            string why = null; Color whyCol = Fg;
            if (live)
            {
                int thr = 3 + playerLevel / 16;
                if (inZone && playerLevel > areaLevel + thr)
                { rank = 0; why = L("Trop haut level pour la zone : XP à ", "Overleveled for the zone: XP at ") + Math.Round(mult * 100) + " %."; whyCol = Orange; }
                else if (playerLevel <= rec - 1)
                { rank = Math.Min(2, rank + 1); why = L("En retard : level ", "Behind: level ") + playerLevel + L(", il faudrait ", ", you should be ") + Lv(rec) + L(" en entrant.", " when entering."); whyCol = Orange; }
                else if (playerLevel >= outLv && rank > 0)
                { rank--; why = L("Level visé (", "Target level (") + Lv(outLv) + L(") déjà atteint : pas besoin de plus d'XP ici.", ") already reached: no need for more XP here."); whyCol = Green; }
            }
            if (why == null)
            {
                why = !string.IsNullOrEmpty(st.xpNote) ? st.xpNote
                    : live ? L("Dans les temps : vise level ", "On track: aim for level ") + Lv(outLv) + L(" en sortant.", " when leaving.") : "";
                whyCol = Fg;
            }
            if (rank == 2) { lblXp.Text = L("✔ CLEAR : tue tout ce qui est rentable", "✔ CLEAR: kill everything worth it"); lblXp.ForeColor = Green; }
            else if (rank == 1) { lblXp.Text = L("➜ CHEMIN : tue seulement ce qui est sur ta route", "➜ PATH: only kill what is on your way"); lblXp.ForeColor = Gold; }
            else { lblXp.Text = L("✘ RUSH : ignore les monstres, fonce à la sortie", "✘ RUSH: ignore monsters, run to the exit"); lblXp.ForeColor = Color.FromArgb(175, 175, 170); }
            lblXpWhy.Text = why + (catchUp != null ? "\n" + catchUp : "");
            lblXpWhy.ForeColor = whyCol;
        }

        // Zone déjà atteinte dans le guide (Waypoint dispo) : présente à l'étape actuelle ou avant
        bool ZoneReached(string code)
        {
            for (int a = 0; a <= state.act && a < guide.acts.Count; a++)
            {
                int last = a == state.act ? state.step : guide.acts[a].steps.Count - 1;
                for (int s = 0; s <= last && s < guide.acts[a].steps.Count; s++)
                    foreach (string c in (guide.acts[a].steps[s].code ?? "").Split('|'))
                        if (c == code) return true;
            }
            return false;
        }

        // En retard (1 level ou plus sous le level visé) : meilleure zone XP déjà atteinte pour rattraper.
        // Score ≈ XP par monstre : plus les monstres sont hauts, plus ils rapportent (~ +10 % par level),
        // multiplié par la pénalité d'écart de level (seuil = 3 + 1 par tranche de 16 levels).
        int AreaLevelOf(string code, int fallback)
        {
            int l;
            if (state.areaLevels != null && state.areaLevels.TryGetValue(code, out l)) return l;
            if (guide.areaLevels != null && guide.areaLevels.TryGetValue(code, out l)) return l;
            return fallback;
        }

        string CatchUpText(double needLv)
        {
            if (guide == null || guide.xpZones == null || playerLevel <= 0 || playerLevel > needLv - 1) return null;
            // Candidats : les bonnes zones XP déjà atteintes + la zone où tu es (ou celle de l'étape)
            List<XpZone> cands = new List<XpZone>();
            foreach (XpZone z in guide.xpZones) if (ZoneReached(z.code)) cands.Add(z);
            Step st = guide.acts[state.act].steps[state.step];
            string hereCode = logPath != null && areaLevel > 0 && !IsTownCode(areaCode) ? areaCode
                            : IsTown(st) ? null : (st.code ?? "").Split('|')[0];
            if (!string.IsNullOrEmpty(hereCode))
            {
                XpZone h = new XpZone(); h.code = hereCode; h.zone = hereCode == areaCode && areaName != "" ? areaName : st.zone;
                h.level = hereCode == areaCode ? areaLevel : 0; h.note = "__here";
                cands.Insert(0, h);
            }
            XpZone best = null; int bestLvl = 0; double bestScore = 0, bestMult = 0;
            foreach (XpZone z in cands)
            {
                int lvl = z.note == "__here" && z.level > 0 ? z.level : AreaLevelOf(z.code, z.level);
                if (lvl <= 0) continue;
                double mult = XpMultiplier(playerLevel, lvl);
                double dens = z.note == "__here" ? 1 : (z.bonus > 0 ? z.bonus : 1.3);
                double score = mult * Math.Pow(1.1, lvl) * dens;
                if (score > bestScore * 1.001) { best = z; bestLvl = lvl; bestScore = score; bestMult = mult; }
            }
            if (best == null) return null;
            double late = needLv - playerLevel;
            string head = L("⟳ Rattrapage XP (", "⟳ XP catch-up (") + Lv(late) + " level" + (late >= 2 ? "s" : "") + L(" de retard) : ", " behind): ");
            string info = L(" · monstres level ", " · monsters level ") + bestLvl + " · XP " + Math.Round(bestMult * 100) + " %";
            bool here = best.note == "__here" || best.code == areaCode;
            XpZone known = null;
            foreach (XpZone z in guide.xpZones) if (z.code == best.code) known = z;
            string s = here ? head + L("clear ici (", "clear here (") + best.zone + ")" + info
                            : head + "Waypoint → " + best.zone + info;
            if (known != null && !string.IsNullOrEmpty(known.note)) s += "\n   " + known.note;
            return s;
        }

        // Niveau à la ville précédente (pour savoir quelles bases sont "nouvelles" depuis)
        double PrevTownLevel(int act, int step)
        {
            int a = act, s = step;
            while (true)
            {
                s--;
                if (s < 0) { a--; if (a < 0) return 0; s = guide.acts[a].steps.Count - 1; }
                if (IsTown(guide.acts[a].steps[s])) return EffLevel(a, s);
            }
        }

        static bool IsTown(Step s)
        {
            if (s.type == "town") return true;
            string z = s.zone ?? "";
            return z.Contains("Encampment") || z.Contains("Caravan") || z.Contains("Kingsmarch");
        }

        static string Lv(double l) { return l.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")); }

        void UpdateLevelAndWeapon(Step st)
        {
            double rec = EffLevel(state.act, state.step);
            bool live = logPath != null && playerLevel > 0;
            double Lp = live ? playerLevel : rec;
            bool town = IsTown(st);
            double outLv = NextLevel(state.act, state.step);
            string target = town ? L("level visé en sortant : ", "target level when leaving: ") + Lv(outLv)
                                 : L("visé : ", "target: ") + Lv(rec) + L(" en entrant", " entering") + (outLv > rec ? " → " + Lv(outLv) + L(" en sortant", " leaving") : "");
            bool inZone = live && areaLevel > 0 && !IsTownCode(areaCode);
            double mult = inZone ? XpMultiplier(playerLevel, areaLevel) : 1;
            if (live)
            {
                lblLevel.Text = L("Toi : level ", "You: level ") + playerLevel + "   ·   " + target
                    + (inZone ? "   ·   zone " + areaLevel + " (XP " + Math.Round(mult * 100) + " %)" : "");
                lblLevel.ForeColor = Dim;
            }
            else
            {
                lblLevel.Text = "🎯 " + target + L("   ·   XP pleine à ±", "   ·   full XP within ±") + (3 + (int)Math.Floor(Lp / 16.0)) + L(" levels de la zone", " levels of the zone");
                lblLevel.ForeColor = Dim;
            }
            UpdateXpAdvice(st, town, live, rec, outLv, inZone, mult);

            List<WeaponBase> list = null;
            string wk = CurWeapon();
            if (guide.weapons != null && !string.IsNullOrEmpty(wk)) guide.weapons.TryGetValue(wk, out list);
            if (list == null || list.Count == 0)
            {
                lblWeapon.Text = L("⚔ Weapon : clic ici (ou ☰) pour choisir ton type de Weapon → rappels de bases au bon level.", "⚔ Weapon: click here (or ☰) to pick your Weapon type → base reminders at the right level.");
                lblWeapon.ForeColor = Dim;
                return;
            }
            WeaponBase cur = null, next = null;
            foreach (WeaponBase w in list)
            {
                if (w.lvl <= Lp && (cur == null || w.lvl >= cur.lvl)) cur = w;
                if (w.lvl > Lp && (next == null || w.lvl < next.lvl)) next = w;
            }
            StringBuilder sb = new StringBuilder("⚔ " + wk + " : ");
            sb.Append(cur != null ? cur.name + " (" + cur.lvl + ")" : "—");
            if (next != null) sb.Append(L("   ›  prochaine : ", "   ›  next: ") + next.name + " (" + next.lvl + ")" + (next.craft ? " ⚒" : ""));

            bool alert = false;
            if (IsTown(st))
            {
                double prev = live ? state.lastTownLevel : PrevTownLevel(state.act, state.step);
                foreach (WeaponBase w in list)
                {
                    if (w.lvl > prev && w.lvl <= Lp)
                    {
                        alert = true;
                        sb.Append(L("\n⚑ Vendor : regarde les ", "\n⚑ Vendor: look for ") + w.name + " (level " + w.lvl + ")");
                        if (w.craft) sb.Append(L(" — ⚒ CRAFT À FOND", " — ⚒ CRAFT IT HARD"));
                        if (!string.IsNullOrEmpty(w.note)) sb.Append(" — " + w.note);
                    }
                }
            }
            else if (next != null && next.lvl <= Lp + 1.5)
            {
                sb.Append(L("\nBientôt level ", "\nSoon level ") + next.lvl + L(" → nouvelle base au prochain passage en ville.", " → new base on your next town visit."));
            }
            lblWeapon.Text = sb.ToString();
            lblWeapon.ForeColor = alert ? Gold : Fg;
        }

        void RefreshView()
        {
            Act act = guide.acts[state.act];
            Step st = act.steps[state.step];
            lblAct.Text = act.name + "   " + (state.step + 1) + "/" + act.steps.Count;
            lblZone.Text = st.zone ?? "";
            lblTitle.Text = TypeTag(st.type) + (st.title ?? "");
            lblTitle.ForeColor = st.type == "bonus" ? Gold : st.type == "optional" ? Dim : st.type == "town" ? Green : Fg;
            BuildRules();
            EnsureBuild();
            AutoSeries();
            // Optionnels : une zone annexe va dans SORTIE, le reste (dans la zone) dans OBJECTIFS
            StringBuilder routeSb = new StringBuilder("➜ " + RouteText(state.act, state.step));
            StringBuilder objSb = new StringBuilder(WeaponText(st.text).Replace("\\n", "\n").Trim());
            bool anyObj = objSb.Length > 0;
            if (st.side != null)
                foreach (string sd in st.side)
                {
                    bool zoneDetour = false;
                    foreach (string z in zoneNames) if (sd.StartsWith(z + " ") || sd.StartsWith(z + ":")) { zoneDetour = true; break; }
                    if (zoneDetour) routeSb.Append(L("\n★ Zone optionnelle : ", "\n★ Optional zone: ") + sd);
                    else { if (objSb.Length > 0) objSb.Append('\n'); objSb.Append(L("★ Optionnel : ", "★ Optional: ") + sd); }
                }
            // Build : conseils du guide qui citent cette zone, ascendancy à prendre au Trial
            if (build != null)
            {
                List<string> tips = TipsForZone(st.zone);
                if (logPath != null && !string.IsNullOrEmpty(areaName) && areaName != st.zone)
                    foreach (string t in TipsForZone(areaName)) if (!tips.Contains(t)) tips.Add(t);
                foreach (string t in tips) { if (objSb.Length > 0) objSb.Append('\n'); objSb.Append(L("♦ Build : ", "♦ Build: ")).Append(t); }
                string asc = BuildText.Ascendancy(build);
                string all = (st.text ?? "") + " " + (st.side != null ? string.Join(" ", st.side.ToArray()) : "");
                if (asc != null && all.Contains("Ascendancy"))
                { if (objSb.Length > 0) objSb.Append('\n'); objSb.Append(L("♦ Build : Ascendancy → ", "♦ Build: Ascendancy → ")).Append(asc); }
            }
            if (!anyObj)
            {
                string r = RouteText(state.act, state.step);
                int ix = r.LastIndexOf('→');
                string dest = ix >= 0 ? r.Substring(ix + 1).Trim() : r;
                objSb.Insert(0, L("Rien à faire ici : file vers ", "Nothing to do here: head to ") + dest + "." + (objSb.Length > 0 ? "\n" : ""));
            }
            if (HasFar())
            {
                // Le guide est revenu sur une zone déjà visitée : rappelle où il reprend
                Step fs = guide.acts[state.farAct].steps[state.farStep];
                routeSb.Append(L("\n↩ Zone revisitée : le guide reprend à ", "\n↩ Revisited zone: the guide resumes at ") + fs.zone + " (« " + fs.title + L(" ») quand tu y retournes.", " ») when you go back there."));
            }
            lblRoute.Text = routeSb.ToString();
            lblText.Text = objSb.ToString();

            // LAYOUT : zone réelle (Client.txt) si on a un layout pour elle, sinon la zone de l'étape
            string lzone = st.zone ?? "";
            string[] lfiles = new string[0];
            if (logPath != null && !string.IsNullOrEmpty(areaName) && !IsTownCode(areaCode)) { lfiles = LayoutFiles(areaName); if (lfiles.Length > 0) lzone = areaName; }
            if (lfiles.Length == 0) lfiles = LayoutFiles(st.zone);
            bool showLayout = false; // bloc LAYOUT retiré : la plupart des cartes étaient obsolètes
            SetLayoutImages(showLayout ? ZoneSlug(lzone) : "", showLayout ? lfiles : new string[0]);
            hdrLayout.Visible = showLayout;
            lblLayout.Visible = showLayout;
            btnMap.Visible = showLayout;
            if (showLayout)
                hdrLayout.Text = "LAYOUT" + (ZoneSlug(lzone) != ZoneSlug(st.zone) ? "  ·  " + lzone : "") + L("  ·  clic = agrandir", "  ·  click = enlarge");
            UpdateVendor(st);
            UpdateGems();
            UpdateEquip(st);
            UpdateBuildInfo();
            UpdateNotif();

            StringBuilder nx = new StringBuilder(L("Ensuite :\n", "Up next:\n"));
            int a = state.act, s = state.step;
            for (int i = 0; i < 3; i++)
            {
                s++;
                if (s >= guide.acts[a].steps.Count) { a++; s = 0; if (a >= guide.acts.Count) break; }
                Step n = guide.acts[a].steps[s];
                nx.Append("  › ").Append(n.zone).Append(" — ").Append(TypeTag(n.type)).Append(n.title).Append('\n');
            }
            lblNext.Text = nx.ToString();

            StringBuilder b = new StringBuilder(L("Bonus permanents de l'Act :\n", "Act permanent buffs:\n"));
            bool any = false;
            for (int i = 0; i < act.steps.Count; i++)
            {
                Step x = act.steps[i];
                if (string.IsNullOrEmpty(x.bonus)) continue;
                any = true;
                b.Append(i < state.step ? "✔ " : (i == state.step ? "➜ " : "○ ")).Append(x.bonus).Append("   ");
            }
            lblBonus.Text = any ? b.ToString() : "";
            lblBonus.Visible = any && settings.showBonus;
            bool unlocked = !settings.overlayLocked;
            pnlTop.BackColor = unlocked ? Color.FromArgb(90, 70, 25) : Panel2;
            ApplyBodyBg(unlocked);
            lblLock.Text = unlocked ? "🔓" : "🔒";
            lblLock.ForeColor = unlocked ? Gold : Dim;
            Cursor = unlocked ? Cursors.SizeAll : Cursors.Default;
            UpdateLevelAndWeapon(st);
            ApplyTab();
            FitWeapon();
            UpdateTimer();
        }

        // ---------- Raccourcis ----------
        // Optionnels : vides par défaut (tout se fait à la souris). Ex. dans settings.json : "hotkeyNext": "F9"
        bool ParseHotkey(string s, out uint mods, out uint vk)
        {
            mods = MOD_NOREPEAT; vk = 0;
            if (string.IsNullOrEmpty(s)) return false;
            foreach (string raw in s.Split('+'))
            {
                string p = raw.Trim();
                string lp = p.ToLowerInvariant();
                if (lp == "ctrl" || lp == "control") mods |= MOD_CTRL;
                else if (lp == "alt") mods |= MOD_ALT;
                else if (lp == "shift") mods |= MOD_SHIFT;
                else
                {
                    try { vk = (uint)(Keys)Enum.Parse(typeof(Keys), p, true); }
                    catch { return false; }
                }
            }
            return vk != 0;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            string[] hk = { settings.hotkeyNext, settings.hotkeyPrev, settings.hotkeyTimer };
            List<string> failed = new List<string>();
            for (int i = 0; i < hk.Length; i++)
            {
                if (string.IsNullOrEmpty(hk[i])) continue;
                uint m, v;
                if (!ParseHotkey(hk[i], out m, out v) || !RegisterHotKey(Handle, i + 1, m, v)) failed.Add(hk[i]);
            }
            if (failed.Count > 0 && !hotkeysWarned)
            {
                hotkeysWarned = true;
                BeginInvoke((MethodInvoker)delegate
                {
                    MessageBox.Show(this, "Raccourci(s) global(aux) indisponible(s) : " + string.Join(", ", failed.ToArray()) +
                        "\nModifie-les dans settings.json (ex. \"F9\", \"Ctrl+Alt+N\") ou laisse \"\" pour aucun.", "PoE2 Guide");
                });
            }
        }
        bool hotkeysWarned;

        protected override void OnHandleDestroyed(EventArgs e)
        {
            for (int i = 1; i <= 3; i++) UnregisterHotKey(Handle, i);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            // Redimensionnement à la main : la nouvelle hauteur devient la hauteur de base
            if (m.Msg == WM_ENTERSIZEMOVE) { fitting = true; sizeMoveH = Height; }
            else if (m.Msg == WM_EXITSIZEMOVE)
            {
                fitting = false;
                if (Height != sizeMoveH && !collapsed) baseH = Height;
                FitWeapon();
            }
            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == 1) Go(1);
                else if (id == 2) Go(-1);
                else if (id == 3) ToggleTimer();
            }
            base.WndProc(ref m);
        }
    }

    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread]
        static void Main(string[] args)
        {
            // Relance (changement de langue, mise à jour) : on attend que l'ancienne instance ait fini d'enregistrer
            if (args.Length == 2 && args[0] == "--wait")
            {
                int pid;
                if (int.TryParse(args[1], out pid))
                    try { Process.GetProcessById(pid).WaitForExit(5000); } catch { }
            }
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
