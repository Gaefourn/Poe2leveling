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

    // Lignes "libellé + regex" du bloc VENDOR ; clic sur une ligne = copie la regex (à coller soi-même dans la recherche du vendor)
    public class VendorRows : Control
    {
        public List<KeyValuePair<string, string>> Rows = new List<KeyValuePair<string, string>>();
        public Font LabelFont, RegexFont;
        public Color LabelColor = Color.Gold, RegexColor = Color.White, CopiedColor = Color.LightGreen;
        public int PadX = 10, PadY = 3, Gap = 4;
        public event Action<string> RowClicked;
        int copied = -1; readonly Timer t = new Timer();
        List<Rectangle> rects = new List<Rectangle>();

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
            return LabelH(width, r.Key + "   ✔ copié, Ctrl+V au vendor") + TextH(width, r.Value, RegexFont) + Gap;
        }
        int TextH(int width, string s, Font f)
        {
            return TextRenderer.MeasureText(s, f, new Size(Math.Max(50, width - PadX * 2), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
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
            int y = PadY, w = Width - PadX * 2;
            for (int i = 0; i < Rows.Count; i++)
            {
                KeyValuePair<string, string> r = Rows[i];
                int h = RowH(Width, r);
                rects.Add(new Rectangle(0, y, Width, h));
                string lab = r.Key + (i == copied ? "   ✔ copié, Ctrl+V au vendor" : "   ⧉");
                int lh = LabelH(Width, r.Key + "   ✔ copié, Ctrl+V au vendor");
                TextRenderer.DrawText(e.Graphics, lab, LabelFont, new Rectangle(PadX, y, w, lh), i == copied ? CopiedColor : LabelColor, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, r.Value, RegexFont, new Rectangle(PadX, y + lh, w, h - lh), RegexColor, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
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
                    TextRenderer.DrawText(e.Graphics, (idx + 1) + "/" + imgs.Count + "  (clic = suivante)", f, new Point(8, Height - 26), Color.FromArgb(240, 215, 150), Color.Black);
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

        public Settings()
        {
            overlayLocked = false;
            overlayAutoHide = true;
            overlayOpacity = 0.95;
            showActTime = false;
            showNext = false;
            showBonus = false;
            showLayout = true;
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
        // Historique zone par zone : run en cours + zone où l'on se trouve (temps du chrono à l'entrée)
        public string runId { get; set; }
        public string curZone { get; set; }
        public long zoneEnterMs { get; set; }

        public RunState()
        {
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
    }
    public class BuildFile
    {
        public string name { get; set; }
        public string ascendancy { get; set; }
        public List<BuildSkill> skills { get; set; }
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

        // Multiplicateur d'XP approximatif (formule PoE1, proche de PoE2 selon GuyThatDies)
        static double XpMultiplier(int player, int area)
        {
            if (player <= 0 || area <= 0) return 1;
            int thr = 3 + player / 16;
            int diff = Math.Max(Math.Abs(player - area) - thr, 0);
            if (diff == 0) return 1;
            return Math.Pow((player + 5.0) / (player + 5.0 + Math.Pow(diff, 2.5)), 1.5);
        }

        void ChooseLogFile()
        {
            OpenFileDialog d = new OpenFileDialog();
            d.Title = "Choisir Client.txt (dossier logs de Path of Exile 2)";
            d.Filter = "Client.txt|Client.txt|Fichiers texte|*.txt";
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

        Label lblZoneTime, hdrGems, btnGems, btnCopy, btnMap;
        int copyIdx = -1, copyTick = int.MinValue / 2;
        RichView lblGems;
        Label lblAct, lblTimer, lblZone, lblTitle, lblNext, lblBonus, lblActTime, lblLevel, lblWeapon, lblXp, lblXpWhy;
        Label hdrXp, hdrRoute, hdrObj, hdrLayout;
        RichView lblText, lblRoute;
        LayoutStrip lblLayout; LayoutPopup layoutPopup;
        Label hdrVendor; VendorRows lblVendor;
        static readonly Color LayoutBg = Color.FromArgb(34, 27, 46);
        static readonly Color VendorBg = Color.FromArgb(18, 38, 40);
        static readonly Color RouteBg = Color.FromArgb(22, 36, 58), XpBg = Color.FromArgb(24, 36, 28), ObjBg = Color.FromArgb(26, 24, 22);
        static readonly Color Zone = Color.FromArgb(130, 190, 255), Orange = Color.FromArgb(240, 140, 80);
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
        public const string AppVersion = "1.0.2";
        const string UpdateRepo = "Gaefourn/Poe2leveling";
        static readonly string[] UpdateFiles = { "PoE2Guide.exe", "guide.json", "gems.tsv" };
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
                catch (Exception ex) { msg = "Impossible de vérifier les mises à jour :\n" + ex.Message; }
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
            { MessageBox.Show(this, "Tu as déjà la dernière version (" + AppVersion + ").", "PoE2 Guide"); return; }
            if (!urls.ContainsKey("PoE2Guide.exe"))
            { MessageBox.Show(this, "La version " + tag + " existe mais n'a pas de PoE2Guide.exe.", "PoE2 Guide"); return; }
            if (MessageBox.Show(this, "Nouvelle version " + tag + " (tu as " + AppVersion + ").\nTélécharger et redémarrer l'app ?\n\nTes réglages, ton run et ton historique sont conservés.",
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
                catch (Exception ex) { e2 = "Téléchargement échoué :\n" + ex.Message; }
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
                Process.Start(exe);
                Close();
            }
            catch (Exception ex) { MessageBox.Show(this, "Installation de la mise à jour échouée :\n" + ex.Message, "PoE2 Guide"); }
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
            tm.Items.Add("Afficher / masquer l'overlay (jeu fermé)", null, delegate { forceShow = !forceShow; CheckGameFocus(); });
            tm.Items.Add("Replacer l'overlay à l'écran", null, delegate { forceShow = true; ResetPosition(); CheckGameFocus(); });
            tm.Items.Add("Quitter PoE2 Guide", null, delegate { Close(); });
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
            Regex danger = new Regex(@"\b(SKIP|[Ss]kip|ARRÊTE[^.]*|AVANT|AU MOINS|PAS|Attention|mortels?|dangereuse|fait mal|LAISSE|TOUS|Low Life)\b");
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
            lblLock = MkIcon("🔓", "Verrouiller / déverrouiller la position\nDéverrouillé : glisse l'overlay, coin ↘ pour redimensionner", DockStyle.Left, delegate { ToggleOverlayLock(); });
            lblLock.Font = new Font("Segoe UI Emoji", 10f);
            btnPrev = MkIcon("◀", "Étape précédente" + HkTip(settings.hotkeyPrev), DockStyle.Right, delegate { Go(-1); });
            btnNext = MkIcon("▶", "Étape suivante" + HkTip(settings.hotkeyNext), DockStyle.Right, delegate { Go(1); });
            btnTimer = MkIcon("▶", "Play / pause du chrono" + HkTip(settings.hotkeyTimer) + "\nIl reprend aussi tout seul au prochain changement de zone (sauf si tu l'as mis en pause)", DockStyle.Right, delegate { ToggleTimer(); });
            btnTimer.Width = S(20);
            btnTimer.Font = new Font("Segoe UI Symbol", 8f);            btnMenu = MkIcon("☰", "Menu : étapes, Weapon type, options, quitter…", DockStyle.Right, null);
            btnMenu.MouseClick += delegate(object s, MouseEventArgs e) { ShowMenu(btnMenu, new Point(0, btnMenu.Height)); };
            btnFold = MkIcon("▲", "Replier l'overlay sur sa barre (pour voir le vendor, le stash…)\nIl se déplie tout seul au prochain changement de zone", DockStyle.Right, delegate { SetCollapsed(!collapsed); });
            btnFold.Width = S(22);
            btnFold.Font = new Font("Segoe UI Symbol", 8f);
            // Raccourcis souris de la barre (le corps de l'overlay verrouillé laisse passer les clics vers le jeu)
            btnGems = MkIcon("💎", "Gems du build : affiche / masque la liste complète à ton level\n(les nouvelles gems s'affichent toutes seules quand tu montes de level)", DockStyle.Right, delegate { gemsAll = !gemsAll; RefreshView(); });
            btnCopy = MkIcon("⧉", "Copier la regex vendor (puis Ctrl+V dans la recherche du vendor)", DockStyle.Right, delegate
            {
                // Plusieurs regex : chaque clic copie la suivante
                if (lblVendor.Rows.Count == 0) return;
                copyIdx = (copyIdx + 1) % lblVendor.Rows.Count;
                if (Environment.TickCount - copyTick > 20000) copyIdx = 0; // longtemps après : on repart de la 1re
                copyTick = Environment.TickCount;
                try { Clipboard.SetText(lblVendor.Rows[copyIdx].Value); lblVendor.MarkCopied(copyIdx); } catch { }
            });
            btnMap = MkIcon("🗺", "Agrandir le layout de la zone", DockStyle.Right, delegate
            {
                if (lblLayout.Images.Count == 0) return;
                if (layoutPopup.Visible) { layoutPopup.Hide(); return; }
                layoutShownIdx = 0; layoutPopup.ShowImages(lblLayout.Images, 0, Bounds);
            });
            foreach (Label b in new Label[] { btnGems, btnCopy, btnMap }) { b.Width = S(24); b.Font = new Font("Segoe UI Emoji", 9f); b.Visible = false; }
            // Fill d'abord ; ensuite les derniers ajoutés sont placés le plus à l'extérieur
            top.Controls.Add(lblAct);
            top.Controls.Add(lblLock);
            top.Controls.Add(btnGems);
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
            new ToolTip().SetToolTip(lblZoneTime, "Temps passé dans la zone où tu es (tous les passages de ce run)\net meilleur temps des runs précédents. Vert = en avance, rouge = en retard.\nHistorique complet : menu ☰ → Ouvrir l'historique des temps.");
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
            hdrRoute = MkHeader("SORTIE", RouteBg, Color.FromArgb(120, 160, 215));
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
            hdrVendor = MkHeader("VENDOR  ·  clic = copier la regex", VendorBg, Color.FromArgb(120, 200, 190));
            hdrVendor.Dock = DockStyle.Bottom;
            lblVendor = new VendorRows();
            lblVendor.Dock = DockStyle.Bottom;
            lblVendor.BackColor = VendorBg;
            lblVendor.LabelFont = new Font("Segoe UI", settings.fontSize - 1f, FontStyle.Bold);
            lblVendor.RegexFont = new Font("Consolas", settings.fontSize - 0.5f, FontStyle.Regular);
            lblVendor.LabelColor = Color.FromArgb(120, 200, 190);
            lblVendor.RegexColor = Color.FromArgb(235, 235, 225);
            lblVendor.CopiedColor = Green;
            lblVendor.PadX = S(10); lblVendor.PadY = S(2); lblVendor.Gap = S(5);
            lblVendor.RowClicked += delegate(string rx)
            {
                if (edgeResized) { edgeResized = false; return; }
                try { Clipboard.SetText(rx); } catch { }
            };

            // Bloc GEMS : skills + supports du fichier .build suivi, selon le level actuel
            hdrGems = MkHeader("GEMS", ObjBg, Color.FromArgb(150, 200, 230));
            hdrGems.Dock = DockStyle.Bottom;
            lblGems = MkRich(0f, FontStyle.Bold, Fg, ObjBg);
            lblGems.Dock = DockStyle.Bottom;
            lblGems.Pad = new Padding(S(10), S(2), S(10), S(6));
            lblGems.ParaGap = S(2);
            lblGems.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^[^:]+:?"), Color.FromArgb(150, 200, 230)));
            lblGems.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"(?<=[:,] )[^,]+"), Color.FromArgb(200, 198, 190)));
            lblGems.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"✦[^,:]+"), Gold));
            lblGems.Rules.Add(new KeyValuePair<Regex, Color>(new Regex(@"^Prochain.*"), Dim));
            hdrGems.Visible = lblGems.Visible = false;

            // Bloc 3 : OBJECTIFS (titre + instructions + optionnels dans la zone)
            hdrObj = MkHeader("OBJECTIFS", ObjBg, Color.FromArgb(200, 170, 110));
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
            dockOrder = new Control[] { lblText, lblTitle, hdrObj, lblRoute, hdrRoute, lblLevel, lblXpWhy, lblXp, hdrXp, lblZone, lblActTime, top, hdrVendor, lblVendor, lblNext, hdrGems, lblGems, lblWeapon, lblBonus, hdrLayout, lblLayout };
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
            settings.oh = collapsed && expandedH > 0 ? expandedH : Size.Height;
        }

        void ApplyGeometry()
        {
            StartPosition = FormStartPosition.Manual;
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
            // L'image prend toute la place qui reste une fois le guide affiché (objectifs compris)
            int used = 0;
            foreach (Control c in dockOrder)
                if (c != lblText && c != lblLayout && IsShown(c)) used += c.Height;
            int avail = DisplayRectangle.Height - used - lblText.MeasureHeight(DisplayRectangle.Width);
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

        void ShowMenu(Control anchor, Point p)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            for (int a = 0; a < guide.acts.Count; a++)
            {
                ToolStripMenuItem actItem = new ToolStripMenuItem(guide.acts[a].name);
                for (int s = 0; s < guide.acts[a].steps.Count; s++)
                {
                    Step st = guide.acts[a].steps[s];
                    int ca = a, cs = s;
                    ToolStripMenuItem si = new ToolStripMenuItem((s + 1) + ". " + st.zone + " — " + st.title);
                    if (a == state.act && s == state.step) si.Checked = true;
                    si.Click += delegate { state.act = ca; state.step = cs; ClearFar(); RefreshView(); SaveAll(); };
                    actItem.DropDownItems.Add(si);
                }
                m.Items.Add(actItem);
            }
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem wItem = new ToolStripMenuItem("Weapon type : " + (string.IsNullOrEmpty(settings.weapon) ? "(aucun)" : settings.weapon));
            FillWeaponItems(wItem.DropDownItems);
            m.Items.Add(wItem);
            m.Items.Add(DefenseMenu());
            m.Items.Add(BuildMenu());
            m.Items.Add("Aide-mémoire : Weapon crafting", null, delegate { ShowHelp("Weapon crafting", guide.weaponGuide); });
            m.Items.Add("Aide-mémoire : XP / levels", null, delegate { ShowHelp("XP / levels", guide.expGuide); });
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem lk = new ToolStripMenuItem("Position verrouillée (🔒 en haut à gauche)");
            lk.Checked = settings.overlayLocked;
            lk.Click += delegate { ToggleOverlayLock(); };
            m.Items.Add(lk);
            ToolStripMenuItem disp = new ToolStripMenuItem("Afficher");
            ToolStripMenuItem d1 = new ToolStripMenuItem("Chrono de l'Act + état du log");
            d1.Checked = settings.showActTime;
            d1.Click += delegate { settings.showActTime = !settings.showActTime; ApplyMode(); SaveAll(); };
            ToolStripMenuItem d2 = new ToolStripMenuItem("Ensuite (3 prochaines étapes)");
            d2.Checked = settings.showNext;
            d2.Click += delegate { settings.showNext = !settings.showNext; ApplyMode(); SaveAll(); };
            ToolStripMenuItem d3 = new ToolStripMenuItem("Bonus permanents de l'Act");
            d3.Checked = settings.showBonus;
            d3.Click += delegate { settings.showBonus = !settings.showBonus; ApplyMode(); SaveAll(); };
            disp.DropDownItems.AddRange(new ToolStripItem[] { d1, d2, d3 });
            m.Items.Add(disp);
            ToolStripMenuItem ah = new ToolStripMenuItem("Masquer si le jeu n'est pas lancé ou pas au premier plan");
            ah.Checked = settings.overlayAutoHide;
            ah.Click += delegate { settings.overlayAutoHide = !settings.overlayAutoHide; SaveAll(); };
            m.Items.Add(ah);
            ToolStripMenuItem op = new ToolStripMenuItem("Opacité");
            foreach (int pct in new int[] { 70, 80, 85, 90, 95, 99 })
            {
                int cp = pct;
                ToolStripMenuItem oi = new ToolStripMenuItem(pct + " %");
                oi.Checked = Math.Abs(settings.overlayOpacity * 100 - pct) < 1;
                oi.Click += delegate { settings.overlayOpacity = cp / 100.0; Opacity = Math.Min(0.99, settings.overlayOpacity); SaveAll(); };
                op.DropDownItems.Add(oi);
            }
            m.Items.Add(op);
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem logItem = new ToolStripMenuItem("Lecture de Client.txt");
            ToolStripMenuItem logOn = new ToolStripMenuItem("Activée (avance auto + level réel)");
            logOn.Checked = settings.logEnabled;
            logOn.Click += delegate { settings.logEnabled = !settings.logEnabled; SaveAll(); StartLog(); };
            logItem.DropDownItems.Add(logOn);
            logItem.DropDownItems.Add("Choisir le fichier Client.txt…", null, delegate { ChooseLogFile(); });
            if (!string.IsNullOrEmpty(settings.clientTxtPath))
                logItem.DropDownItems.Add("Revenir à la détection automatique", null, delegate { settings.clientTxtPath = ""; SaveAll(); StartLog(); });
            logItem.DropDownItems.Add("Changer de perso suivi (" + (string.IsNullOrEmpty(settings.characterName) ? "auto" : settings.characterName) + ")", null, delegate
            {
                settings.characterName = ""; playerLevel = 0; SaveAll(); RefreshView();
            });
            ToolStripMenuItem logStatus = new ToolStripMenuItem(logPath != null ? "Fichier : " + logPath : (settings.logEnabled ? "Client.txt introuvable" : "Désactivée"));
            logStatus.Enabled = false;
            logItem.DropDownItems.Add(logStatus);
            m.Items.Add(logItem);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Recharger guide.json", null, delegate { LoadGuide(true); });
            m.Items.Add("Ouvrir le dossier de l'app", null, delegate { Process.Start("explorer.exe", "\"" + baseDir + "\""); });
            m.Items.Add("Ouvrir l'historique des temps zone par zone", null, delegate
            {
                SaveHistory();
                try { Process.Start(CsvPath()); }
                catch { MessageBox.Show(this, "Fichier : " + CsvPath(), "PoE2 Guide"); }
            });
            m.Items.Add("Nouveau run (remet le chrono et l'étape à zéro)", null, delegate { NewRun(); });
            m.Items.Add("Effacer les meilleurs temps", null, delegate
            {
                if (MessageBox.Show(this, "Effacer tous les meilleurs temps par Act ?", "PoE2 Guide", MessageBoxButtons.YesNo) == DialogResult.Yes)
                { state.bestActTimes.Clear(); RefreshView(); SaveAll(); }
            });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Mettre à jour l'app (version " + AppVersion + ")", null, delegate { CheckUpdate(); });
            m.Items.Add("Quitter PoE2 Guide", null, delegate { Close(); });
            m.Show(anchor, p);
        }

        // ---------- Données ----------
        T LoadJson<T>(string name) where T : class
        {
            string path = Path.Combine(baseDir, name);
            if (!File.Exists(path)) return null;
            try { return json.Deserialize<T>(File.ReadAllText(path, Encoding.UTF8)); }
            catch (Exception ex)
            {
                MessageBox.Show("Erreur de lecture de " + name + " :\n" + ex.Message, "PoE2 Guide");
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
                case "Flail": return new string[] { "s: fla", RxAttack + RxMelee };
                case "Wand (caster)": return new string[] { "s: wa", @"ell.*ge$|st spe|^\+.*sp.*ls$" };
                case "Staff (caster)": return new string[] { "s: stav", @"ell.*ge$|st spe|^\+.*sp.*ls$" };
                case "Sceptre (minions)": return new string[] { "s: sc", @"o sp|^\+.*ion skills$" };
            }
            return null;
        }

        // Choix de défense → réserve ("life" / "es" / "any")
        // (la recherche du jeu ne lit pas les lignes de propriétés « Armour: 45 » : impossible de filtrer le type de base,
        //  on ne choisit donc que la réserve demandée en plus de la Resistance)
        static readonly string[] DefenseNames = { "Life", "Energy Shield" };
        static string[] DefenseRx(string d)
        {
            string s = d ?? "";
            // anciens choix (« Evasion · Life », « Armour/ES · ES »…) → réserve correspondante
            if (s == "Life" || s.EndsWith("· Life")) return new string[] { "life" };
            if (s == "Energy Shield" || s.EndsWith("· ES")) return new string[] { "es" };
            return new string[] { "any" };
        }
        static string DefenseLabel(string d)
        {
            string p = DefenseRx(d)[0];
            return p == "life" ? "Life" : p == "es" ? "Energy Shield" : "";
        }

        ToolStripMenuItem DefenseMenu()
        {
            string cur = DefenseLabel(settings.defense);
            ToolStripMenuItem di = new ToolStripMenuItem("Défense (regex vendor) : " + (cur == "" ? "Life ou ES" : cur));
            ToolStripMenuItem gen = new ToolStripMenuItem("Life ou ES : Res + Life ou ES");
            gen.Checked = cur == "";
            gen.Click += delegate { settings.defense = ""; RefreshView(); SaveAll(); };
            di.DropDownItems.Add(gen);
            foreach (string n in DefenseNames)
            {
                string name = n;
                ToolStripMenuItem it = new ToolStripMenuItem(name + " : Res + " + name);
                it.Checked = cur == name;
                it.Click += delegate { settings.defense = name; RefreshView(); SaveAll(); };
                di.DropDownItems.Add(it);
            }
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
            bool town = IsTown(st) || (logPath != null && IsTownCode(areaCode));
            if (town)
            {
                string[] w = WeaponRx(settings.weapon);
                bool caster = w != null && (settings.weapon.Contains("caster") || settings.weapon.Contains("minions"));
                // 1) ARMES : la classe de ton arme + ses mods utiles
                if (w != null)
                {
                    string wr = "\"" + w[0] + "\" \"" + w[1] + "\"";
                    rows.Add(new KeyValuePair<string, string>("Armes : " + settings.weapon + "  (" + wr.Length + "/250)", wr));
                }
                // 2) ARMURE : termes en ET. Chaque objet doit avoir un mod du 2e terme ET un mod du 3e :
                //    Helmet / Body Armour / Gloves / Rings / Amulets → Resistance ET (Life ou ES selon la défense choisie)
                //    Boots → Movement Speed (présent dans les 2 termes) ; Belts → toutes ("s: belt" dans les 2 termes)
                //    Gloves / Rings / Amulets → aussi les mods de dégâts du build (dans les 2 termes)
                string[] def = DefenseRx(settings.defense);
                string dmg = caster ? @"ell.*ge$" : @"ph.*da|\d [cfl].+da";
                string both = @"s: belt|\d+% i.+mov|" + dmg;
                // (les Rings n'ont jamais d'ES : en build ES, une Resistance suffit sur une Ring)
                string pool = def[0] == "es" ? "[md] energy sh|s: ri" : def[0] == "life" ? RxLife : RxLife + "|[md] energy sh";
                StringBuilder ar = new StringBuilder();
                ar.Append("\"s: (he|bod|gl|boo|be|am|ri)\" \"").Append(both).Append("|").Append(RxRes).Append("\" \"").Append(both).Append("|").Append(pool).Append("\"");
                string arx = ar.ToString();
                string dname = DefenseLabel(settings.defense) == "" ? "Res + Life/ES" : "Res + " + DefenseLabel(settings.defense);
                rows.Add(new KeyValuePair<string, string>("Armure : " + dname + " · Boots MS · Belts  (" + arx.Length + "/250)", arx));            }
            lblVendor.SetRows(rows);
            hdrVendor.Visible = rows.Count > 0;
            lblVendor.Visible = rows.Count > 0;
            btnCopy.Visible = rows.Count > 0;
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
            GuideData g = LoadJson<GuideData>("guide.json");
            if (g == null || g.acts == null || g.acts.Count == 0)
            {
                if (!reload)
                {
                    g = new GuideData();
                    g.acts = new List<Act>();
                    Act a = new Act(); a.name = "Aucun guide";
                    Step s = new Step(); s.zone = "guide.json introuvable"; s.title = "Place guide.json à côté de l'exe"; s.text = baseDir; s.type = "nav";
                    a.steps = new List<Step> { s };
                    g.acts.Add(a);
                    guide = g;
                }
            }
            else
            {
                foreach (Act a in g.acts) if (a.steps == null || a.steps.Count == 0)
                {
                    Step s = new Step(); s.zone = "—"; s.title = "Pas encore d'étapes"; s.text = ""; s.type = "nav";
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
            if (MessageBox.Show(this, "Recommencer un run ? (étape 1, chrono à 0, meilleurs temps conservés)", "PoE2 Guide", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            CloseZone(); state.runId = null; SaveHistory(); ComputeBest();
            sw.Reset(); elapsedBase = 0;
            state.act = 0; state.step = 0; state.elapsedMs = 0; state.actSplits.Clear();
            state.lastTownLevel = 0; ClearFar();
            // On oublie la zone où l'on était : layout, regex vendor… suivent l'étape 1 jusqu'au prochain changement de zone
            areaCode = ""; areaName = ""; areaLevel = 0;
            state.gemAck = 0; state.gemDeltaZones = 0; gemsAll = false;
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
                r.character = settings.characterName; r.weapon = settings.weapon;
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
                    if (z.spent > 0 && (!bestSpent.TryGetValue(z.code, out b) || z.spent < b)) bestSpent[z.code] = z.spent;
                }
            }
        }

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
            StringBuilder head = new StringBuilder("Act;Zone;Meilleur");
            foreach (RunRec r in runs)
            {
                DateTime d;
                string lbl = DateTime.TryParse(r.id, out d) ? d.ToString("dd/MM HH:mm") : r.id;
                if (!string.IsNullOrEmpty(r.character)) lbl += " " + r.character;
                if (!string.IsNullOrEmpty(r.weapon)) lbl += " (" + r.weapon + ")";
                if (r.id == state.runId) lbl += " [en cours]";
                head.Append(";").Append(lbl.Replace(";", ","));
            }

            for (int block = 0; block < 2; block++)
            {
                sb.AppendLine(block == 0 ? "TEMPS PASSÉ DANS LA ZONE (tous les passages)" : "CHRONO À L'ARRIVÉE DANS LA ZONE");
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
                        if (v > 0 && (best < 0 || v < best)) best = v;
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
        bool IsSpellWeapon()
        {
            string w = settings.weapon ?? "";
            return w.Contains("caster") || w.Contains("minions");
        }

        string WeaponText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            bool none = string.IsNullOrEmpty(settings.weapon), spell = IsSpellWeapon();
            List<string> keep = new List<string>();
            foreach (string line in text.Replace("\\n", "\n").Split('\n'))
            {
                if (line.StartsWith("[attaque] "))
                {
                    if (none) keep.Add("Arme d'attaque : " + line.Substring(10));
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

        // ---------- Build (.build du Build Planner) → bloc GEMS ----------
        static string BuildDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"My Games\Path of Exile 2\BuildPlanner");
        }

        BuildFile build; string buildLoaded; DateTime buildStamp;

        void LoadBuild()
        {
            build = null; buildLoaded = settings.buildFile;
            if (string.IsNullOrEmpty(settings.buildFile) || !File.Exists(settings.buildFile)) return;
            try
            {
                buildStamp = File.GetLastWriteTimeUtc(settings.buildFile);
                JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 32 * 1024 * 1024;
                build = js.Deserialize<BuildFile>(File.ReadAllText(settings.buildFile, Encoding.UTF8));
            }
            catch { build = null; }
        }

        ToolStripMenuItem BuildMenu()
        {
            string cur = string.IsNullOrEmpty(settings.buildFile) ? "(aucun)" : Path.GetFileNameWithoutExtension(settings.buildFile);
            ToolStripMenuItem bi = new ToolStripMenuItem("Build (gems) : " + cur);
            ToolStripMenuItem none = new ToolStripMenuItem("Aucun (masque le bloc GEMS)");
            none.Checked = string.IsNullOrEmpty(settings.buildFile);
            none.Click += delegate { settings.buildFile = ""; state.gemAck = 0; state.gemDeltaZones = 0; LoadBuild(); RefreshView(); SaveAll(); };
            bi.DropDownItems.Add(none);
            string dir = BuildDir();
            string[] files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.build") : new string[0];
            Array.Sort(files, delegate(string x, string y) { return File.GetLastWriteTime(y).CompareTo(File.GetLastWriteTime(x)); });
            foreach (string f in files)
            {
                string path = f;
                ToolStripMenuItem it = new ToolStripMenuItem(Path.GetFileNameWithoutExtension(f));
                it.Checked = string.Equals(f, settings.buildFile, StringComparison.OrdinalIgnoreCase);
                it.Click += delegate { settings.buildFile = path; state.gemAck = 0; state.gemDeltaZones = 0; gemsAll = false; LoadBuild(); RefreshView(); SaveAll(); };
                bi.DropDownItems.Add(it);
            }
            if (files.Length == 0) bi.DropDownItems.Add(new ToolStripMenuItem("(aucun fichier .build trouvé)") { Enabled = false });
            bi.DropDownItems.Add(new ToolStripSeparator());
            bi.DropDownItems.Add("Ouvrir le dossier BuildPlanner", null, delegate
            {
                try { Process.Start(Directory.Exists(dir) ? dir : Path.GetDirectoryName(dir)); } catch { }
            });
            return bi;
        }

        // Table des gems (gems.tsv, tirée de Path of Building) : id du fichier .build → nom en jeu + tier
        Dictionary<string, KeyValuePair<string, int>> gemTable;

        void LoadGemTable()
        {
            gemTable = new Dictionary<string, KeyValuePair<string, int>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string line in File.ReadAllLines(Path.Combine(baseDir, "gems.tsv"), Encoding.UTF8))
                {
                    if (line.StartsWith("#")) continue;
                    string[] p = line.Split('\t');
                    if (p.Length < 3) continue;
                    int tier; int.TryParse(p[2], out tier);
                    gemTable[p[0]] = new KeyValuePair<string, int>(p[1], tier);
                    // les fichiers .build écrivent parfois "Items/Gem/" au lieu de "Items/Gems/"
                    gemTable[p[0].Replace("/Items/Gems/", "/Items/Gem/")] = gemTable[p[0]];
                    gemTable[p[0].Replace("/Items/Gem/", "/Items/Gems/")] = gemTable[p[0]];
                }
            }
            catch { }
        }

        // Level de personnage requis par niveau de gem (tier N = gem taillée au niveau N)
        static readonly int[] GemLevelReq = { 1, 3, 6, 10, 14, 18, 22, 26, 31, 36, 41, 46, 52, 58, 64, 66, 72, 78, 84, 90 };

        KeyValuePair<string, int> GemInfo(string id)
        {
            if (gemTable == null) LoadGemTable();
            KeyValuePair<string, int> v;
            if (id != null && gemTable.TryGetValue(id, out v)) return v;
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

        bool gemsAll; // liste complète demandée (bouton 💎), reste ouverte jusqu'au prochain clic

        int GemLevel() { return Math.Max(1, playerLevel); }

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
            // gemsAll n'est plus remis à false ici : la liste complète reste ouverte tant qu'on ne reclique pas sur 💎
            if (HasNewGems())
            {
                state.gemDeltaZones++;
                if (state.gemDeltaZones >= 3) { state.gemAck = GemLevel(); state.gemDeltaZones = 0; }
            }
            else state.gemDeltaZones = 0;
        }

        void UpdateGems()
        {
            if (buildLoaded != settings.buildFile) LoadBuild();
            else if (build != null)
            {
                try { if (File.GetLastWriteTimeUtc(settings.buildFile) != buildStamp) LoadBuild(); } catch { }
            }
            bool has = build != null && build.skills != null && build.skills.Count > 0;
            btnGems.Visible = has;
            if (has) btnGems.ForeColor = gemsAll ? Gold : Fg;
            bool fresh = has && HasNewGems();
            bool show = has && (fresh || gemsAll);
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
                sb.Append("Prochain au level ").Append(next).Append(" : ").Append(string.Join(", ", up.ToArray()));
            }
            string txt = sb.ToString().TrimEnd('\n');
            if (lblGems.Text != txt) lblGems.Text = txt;
            hdrGems.Text = gemsAll ? "GEMS  ·  tout le build au level " + lvl : "GEMS  ·  à équiper (level " + lvl + ")";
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
            if (!sw.IsRunning) actPart += e == 0 ? "   ⏸ démarre au 1er ▶" : (pausedByClose ? "   ⏸ jeu fermé" : "   ⏸ en pause");
            string logTxt = logPath != null ? "● log" : (settings.logEnabled ? "○ log introuvable" : "○ log off");
            lblActTime.Text = logTxt + "      " + actPart;
            UpdateZoneTime();
        }

        // ---------- Affichage ----------
        static string TypeTag(string type)
        {
            switch (type)
            {
                case "town": return "⌂ VILLE  ";
                case "boss": return "⚔ ";
                case "bonus": return "★ ";
                case "optional": return "(optionnel) ";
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
                it.Checked = k == settings.weapon;
                it.Click += delegate { settings.weapon = k; RefreshView(); SaveAll(); };
                items.Add(it);
            }
        }

        void ShowWeaponMenu(Control anchor, Point p)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            FillWeaponItems(m.Items);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Aide-mémoire : Weapon crafting", null, delegate { ShowHelp("Weapon crafting", guide.weaponGuide); });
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
            tb.Text = (text ?? "(vide dans guide.json)").Replace("\r\n", "\n").Replace("\n", "\r\n");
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
                if (s >= guide.acts[a].steps.Count) { a++; s = 0; if (a >= guide.acts.Count) return "fin du guide"; }
                Step n = guide.acts[a].steps[s];
                if (n.type == "optional") continue;
                return n.zone == st.zone ? "reste dans " + st.zone : st.zone + " → " + n.zone;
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
            if (town || string.IsNullOrEmpty(st.xp))
            {
                lblXp.Text = ""; lblXpWhy.Text = town ? "En ville : rien à tuer." : "";
                lblXpWhy.ForeColor = Dim;
                return;
            }
            int rank = st.xp == "clear" ? 2 : st.xp == "rush" ? 0 : 1;
            string why = null; Color whyCol = Fg;
            if (live)
            {
                int thr = 3 + playerLevel / 16;
                if (inZone && playerLevel > areaLevel + thr)
                { rank = 0; why = "Trop haut level pour la zone : XP à " + Math.Round(mult * 100) + " %."; whyCol = Orange; }
                else if (playerLevel <= rec - 1)
                { rank = Math.Min(2, rank + 1); why = "En retard : level " + playerLevel + ", il faudrait " + Lv(rec) + " en entrant."; whyCol = Orange; }
                else if (playerLevel >= outLv && rank > 0)
                { rank--; why = "Level visé (" + Lv(outLv) + ") déjà atteint : pas besoin de plus d'XP ici."; whyCol = Green; }
            }
            if (why == null)
            {
                why = !string.IsNullOrEmpty(st.xpNote) ? st.xpNote
                    : live ? "Dans les temps : vise level " + Lv(outLv) + " en sortant." : "";
                whyCol = Fg;
            }
            if (rank == 2) { lblXp.Text = "✔ CLEAR : tue tout ce qui est rentable"; lblXp.ForeColor = Green; }
            else if (rank == 1) { lblXp.Text = "➜ CHEMIN : tue seulement ce qui est sur ta route"; lblXp.ForeColor = Gold; }
            else { lblXp.Text = "✘ RUSH : ignore les monstres, fonce à la sortie"; lblXp.ForeColor = Color.FromArgb(175, 175, 170); }
            lblXpWhy.Text = why;
            lblXpWhy.ForeColor = whyCol;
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
            double L = live ? playerLevel : rec;
            bool town = IsTown(st);
            double outLv = NextLevel(state.act, state.step);
            string target = town ? "level visé en sortant : " + Lv(outLv)
                                 : "visé : " + Lv(rec) + " en entrant" + (outLv > rec ? " → " + Lv(outLv) + " en sortant" : "");
            bool inZone = live && areaLevel > 0 && !IsTownCode(areaCode);
            double mult = inZone ? XpMultiplier(playerLevel, areaLevel) : 1;
            if (live)
            {
                lblLevel.Text = "Toi : level " + playerLevel + "   ·   " + target
                    + (inZone ? "   ·   zone " + areaLevel + " (XP " + Math.Round(mult * 100) + " %)" : "");
                lblLevel.ForeColor = Dim;
            }
            else
            {
                lblLevel.Text = "🎯 " + target + "   ·   XP pleine à ±" + (3 + (int)Math.Floor(L / 16.0)) + " levels de la zone";
                lblLevel.ForeColor = Dim;
            }
            UpdateXpAdvice(st, town, live, rec, outLv, inZone, mult);

            List<WeaponBase> list = null;
            if (guide.weapons != null && !string.IsNullOrEmpty(settings.weapon)) guide.weapons.TryGetValue(settings.weapon, out list);
            if (list == null || list.Count == 0)
            {
                lblWeapon.Text = "⚔ Weapon : clic ici (ou ☰) pour choisir ton type de Weapon → rappels de bases au bon level.";
                lblWeapon.ForeColor = Dim;
                return;
            }
            WeaponBase cur = null, next = null;
            foreach (WeaponBase w in list)
            {
                if (w.lvl <= L && (cur == null || w.lvl >= cur.lvl)) cur = w;
                if (w.lvl > L && (next == null || w.lvl < next.lvl)) next = w;
            }
            StringBuilder sb = new StringBuilder("⚔ " + settings.weapon + " : ");
            sb.Append(cur != null ? cur.name + " (" + cur.lvl + ")" : "—");
            if (next != null) sb.Append("   ›  prochaine : " + next.name + " (" + next.lvl + ")" + (next.craft ? " ⚒" : ""));

            bool alert = false;
            if (IsTown(st))
            {
                double prev = live ? state.lastTownLevel : PrevTownLevel(state.act, state.step);
                foreach (WeaponBase w in list)
                {
                    if (w.lvl > prev && w.lvl <= L)
                    {
                        alert = true;
                        sb.Append("\n⚑ Vendor : regarde les " + w.name + " (level " + w.lvl + ")");
                        if (w.craft) sb.Append(" — ⚒ CRAFT À FOND");
                        if (!string.IsNullOrEmpty(w.note)) sb.Append(" — " + w.note);
                    }
                }
            }
            else if (next != null && next.lvl <= L + 1.5)
            {
                sb.Append("\nBientôt level " + next.lvl + " → nouvelle base au prochain passage en ville.");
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
            // Optionnels : une zone annexe va dans SORTIE, le reste (dans la zone) dans OBJECTIFS
            StringBuilder routeSb = new StringBuilder("➜ " + RouteText(state.act, state.step));
            StringBuilder objSb = new StringBuilder(WeaponText(st.text).Replace("\\n", "\n").Trim());
            bool anyObj = objSb.Length > 0;
            if (st.side != null)
                foreach (string sd in st.side)
                {
                    bool zoneDetour = false;
                    foreach (string z in zoneNames) if (sd.StartsWith(z + " ") || sd.StartsWith(z + ":")) { zoneDetour = true; break; }
                    if (zoneDetour) routeSb.Append("\n★ Zone optionnelle : " + sd);
                    else { if (objSb.Length > 0) objSb.Append('\n'); objSb.Append("★ Optionnel : " + sd); }
                }
            if (!anyObj)
            {
                string r = RouteText(state.act, state.step);
                int ix = r.LastIndexOf('→');
                string dest = ix >= 0 ? r.Substring(ix + 1).Trim() : r;
                objSb.Insert(0, "Rien à faire ici : file vers " + dest + "." + (objSb.Length > 0 ? "\n" : ""));
            }
            if (HasFar())
            {
                // Le guide est revenu sur une zone déjà visitée : rappelle où il reprend
                Step fs = guide.acts[state.farAct].steps[state.farStep];
                routeSb.Append("\n↩ Zone revisitée : le guide reprend à " + fs.zone + " (« " + fs.title + " ») quand tu y retournes.");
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
                hdrLayout.Text = "LAYOUT" + (ZoneSlug(lzone) != ZoneSlug(st.zone) ? "  ·  " + lzone : "") + "  ·  clic = agrandir";
            UpdateVendor(st);
            UpdateGems();

            StringBuilder nx = new StringBuilder("Ensuite :\n");
            int a = state.act, s = state.step;
            for (int i = 0; i < 3; i++)
            {
                s++;
                if (s >= guide.acts[a].steps.Count) { a++; s = 0; if (a >= guide.acts.Count) break; }
                Step n = guide.acts[a].steps[s];
                nx.Append("  › ").Append(n.zone).Append(" — ").Append(TypeTag(n.type)).Append(n.title).Append('\n');
            }
            lblNext.Text = nx.ToString();

            StringBuilder b = new StringBuilder("Bonus permanents de l'Act :\n");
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
        static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
