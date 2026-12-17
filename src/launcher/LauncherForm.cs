using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace BallanceHD
{
    /// <summary>One settings line. Values live in HdSettings / PadConfig, so the Start page and the detail pages share them.</summary>
    sealed class Row
    {
        public string Label;
        public RowKind Kind;
        public Func<string> Value;
        public Func<bool> IsOn;
        public Action<int> Change;
        public Action Activate;
    }

    sealed class Page
    {
        public string Title, Name;
        public Color C0, C1, C2;               // blade colour: centre, middle, rim
        public readonly List<Row> Rows = new List<Row>();
        public string Side;                    // "start" | "info" | null
        public Func<string> Note;              // small text above the footer
        public int Scroll;
    }

    /// <summary>
    /// HD launcher in the "blades" style: every page is a curved blade, the others are stacked as silver strips
    /// with a tab at the window edges, LB/RB slide them. Everything is drawn here (no child controls), so the
    /// curves, the sliding and the scaling stay exact. Layout exactly as Martian Gothic HD 1.3.1; colours of the game's
    /// dusk (design B chosen by the user), on Start the player's own splash picture softly behind PLAY.
    /// </summary>
    sealed class LauncherForm : Form
    {
        // Layout (unscaled, 16:9)
        const int W = 1024, H = 576, S = 36, C = 11, TB = 11, TabTop = 80, TabBot = 400;
        const int HeadH = 72, FootH = 74, RowsTop = 92, RowH = 40, RowGap = 6, SideGap = 20, SideRows = 420;
        readonly BladeCanvas canvas = new BladeCanvas
        {
            W = W, H = H, S = S, C = C, TB = TB, TabTop = TabTop, TabBot = TabBot, HeadH = HeadH, FootH = FootH,
            Logo2b = "HD EDITION  ·  v" + Version.Text,
        };

        readonly string gameDir;
        readonly HdSettings settings;
        readonly PadConfig padCfg;
        readonly List<DisplayInfo> displays = Displays.All();
        readonly Pads pads = new Pads();
        readonly MenuSounds sounds = new MenuSounds();
        readonly System.Windows.Forms.Timer padTimer = new System.Windows.Forms.Timer { Interval = 50 };
        readonly System.Windows.Forms.Timer animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        readonly ToolTip tip = new ToolTip { InitialDelay = 300, ReshowDelay = 100 };
        readonly List<Page> pages = new List<Page>();
        readonly string uninstSetup;
        Image labsLogo;
        Bitmap scene, scenePrepared;            // the player's splash picture, and the faded copy for the Start blade
        float scale = 1f;          // window DPI / 96
        float renderScale = 1f;    // scale of the surface currently drawn on (window or /snapshot bitmap)

        int cur, focus;
        float[] edgeX;                         // animated left-edge x of the active / right-hand blades
        PadKind activePadKind = PadKind.None;
        bool snapshotMode, starting;
        string statusMessage;
        DateTime statusUntil = DateTime.MinValue;
        ushort prevButtons;
        int prevAxisY, prevAxisX;
        DateTime nextRepeat = DateTime.MinValue;

        UpdateInfo pendingUpdate;
        string updateText;
        bool updateBusy, updateChecked;

        sealed class Hit { public RectangleF R; public Action OnClick; public Action<MouseEventArgs> OnPoint; public string Tip; public bool Hand = true; }
        readonly List<Hit> hits = new List<Hit>();
        string shownTip;

        public LauncherForm(string gameDir)
        {
            this.gameDir = gameDir;
            settings = HdSettings.Load(gameDir);
            padCfg = PadConfig.Load(gameDir);
            sounds.Enabled = settings.Sounds;
            uninstSetup = Path.Combine(gameDir, Game.PatchDir, Updater.SetupAsset);
            updateText = settings.UpdateCheck ? T.Get("i_upd_checking") : T.Get("btn_check_upd");
            scene = Banner.Load(gameDir);

            Text = T.Get("title");
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = BladeCanvas.BgSilver;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            scale = BladeDpi.WindowDpi(this) / 96f;
            ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));

            var appIcon = BladeDpi.AppIcon(Path.Combine(gameDir, Game.PatchDir, IconArt.IconFile));
            if (appIcon != null) Icon = appIcon;
            try
            {
                var s = typeof(LauncherForm).Assembly.GetManifestResourceStream("labs.png");
                if (s != null) labsLogo = Image.FromStream(s);
            }
            catch (Exception) { }

            BuildPages();
            edgeX = new float[pages.Count];
            for (int i = 0; i < pages.Count; i++) edgeX[i] = TargetEdge(i);

            padTimer.Tick += OnPadTick;
            padTimer.Start();
            animTimer.Tick += OnAnimTick;
            Shown += (o, e) => MaybeAutoCheckUpdate();

        }

        // ------------------------------------------------------------------ DPI

        /// <summary>
        /// The handle already exists (DPI query in the constructor), so CenterScreen was applied at the initial size;
        /// centre again now that the final size is known.
        /// </summary>
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CenterToScreen();
        }

        protected override void WndProc(ref Message m)
        {
            // moved to a monitor with another scale: redraw sharp at the new size Windows suggests
            float s = BladeDpi.HandleDpiChanged(this, ref m);
            if (s > 0)
            {
                scale = s;
                ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));
                Invalidate();
                return;
            }
            base.WndProc(ref m);
        }

        // ------------------------------------------------------------------ pages

        Row Toggle(string key, Func<bool> get, Action<bool> set)
        {
            return new Row
            {
                Label = T.Get(key), Kind = RowKind.Toggle, IsOn = get,
                Value = () => get() ? T.Get("on") : T.Get("off"),
                Change = d => set(!get()),
            };
        }

        Row Choice(string label, Func<string[]> items, Func<int> get, Action<int> set)
        {
            return new Row
            {
                Label = label, Kind = RowKind.Choice,
                Value = () => { var it = items(); return it[Math.Max(0, Math.Min(it.Length - 1, get()))]; },
                Change = d => { int n = items().Length; set(((get() + d) % n + n) % n); },
            };
        }

        Row Number(string key, int min, int max, int step, Func<int> get, Action<int> set)
        {
            return new Row
            {
                Label = T.Get(key), Kind = RowKind.Number,
                Value = () => get() + " %",
                Change = d => set(Math.Max(min, Math.Min(max, get() + d * step))),
            };
        }

        Row Act(string key, Func<string> value, Action act)
        {
            return new Row { Label = T.Get(key), Kind = RowKind.Action, Value = value, Activate = act };
        }

        Row Info(string label, Func<string> value)
        {
            return new Row { Label = label, Kind = RowKind.Info, Value = value };
        }

        Page NewPage(string key, string name, int c0, int c1, int c2)
        {
            var p = new Page { Title = T.Get(key), Name = name, C0 = BladeCanvas.Rgb(c0), C1 = BladeCanvas.Rgb(c1), C2 = BladeCanvas.Rgb(c2) };
            pages.Add(p);
            return p;
        }

        static readonly string[] ModeKeys = { "borderless", "fullscreen", "window" };
        static readonly int[] FpsValues = { -1, 30, 60, 75, 120, 144, 165, 240, 0 };
        static readonly int[] AaValues = { 0, 2, 4, 8 };
        static readonly string[] GameLanguages = { "Deutsch", "English", "Español", "Italiano", "Français" };

        DisplayInfo CurrentDisplay() { return Displays.Pick(displays, settings.Display); }

        /// <summary>Resolutions for the chosen display and mode; entry 0 is native (fullscreen) / automatic (window).</summary>
        List<Size2> ResModes()
        {
            var d = CurrentDisplay();
            var modes = Displays.Modes(d.Device);
            if (settings.Mode == "window")
                modes = modes.Where(m => m.W < d.Width && m.H < d.Height).ToList();
            return modes;
        }

        string[] ResNames()
        {
            var d = CurrentDisplay();
            var list = new List<string>();
            if (settings.Mode == "window")
            {
                var auto = settings.Resolution(d);
                list.Add(string.Format("Auto ({0} × {1})", auto.W, auto.H));
            }
            else list.Add(T.Get("gfx_res_native", d.Width, d.Height));
            list.AddRange(ResModes().Select(m => m.ToString()));
            return list.ToArray();
        }

        int GetRes()
        {
            if (settings.Mode == "borderless") return 0;
            int i = ResModes().FindIndex(m => m.W == settings.Width && m.H == settings.Height);
            return i >= 0 ? i + 1 : 0;
        }

        void SetRes(int v)
        {
            var modes = ResModes();
            if (v <= 0 || v > modes.Count) { settings.Width = settings.Height = 0; return; }
            settings.Width = modes[v - 1].W;
            settings.Height = modes[v - 1].H;
        }

        Row ModeRow()
        {
            return Choice(T.Get("gfx_mode"), () => new[] { T.Get("gfx_mode_bl"), T.Get("gfx_mode_fs"), T.Get("gfx_mode_win") },
                () => Math.Max(0, Array.IndexOf(ModeKeys, settings.Mode)),
                v => { settings.Mode = ModeKeys[v]; if (GetRes() == 0) settings.Width = settings.Height = 0; });
        }

        Row GameLangRow()
        {
            return Choice(T.Get("game_lang"), () => GameLanguages, () => settings.GameLanguage, v => settings.GameLanguage = v);
        }

        /// <summary>Button names as stored in the file ("A / Cross") in the launcher's language.</summary>
        static string ButtonName(string stored)
        {
            switch (stored)
            {
                case "A / Cross": return T.Get("pad_a");
                case "B / Circle": return T.Get("pad_b");
                case "X / Square": return T.Get("pad_x");
                case "Y / Triangle": return T.Get("pad_y");
                case "Start / Options": return T.Get("pad_start");
                case "Back / Share": return T.Get("pad_back");
                case "-": return "–";
                default: return stored;
            }
        }

        void BuildPages()
        {
            var s = settings;

            // design B chosen by the user: the dusk over the floating levels - amber, copper, rose, violet, night blue; Info the calmest
            var start = NewPage("nav_start", "start", 0xc47a3a, 0x7a3d17, 0x3a1c0b);
            start.Side = "start";
            start.Rows.Add(ModeRow());
            start.Rows.Add(Toggle("gfx_wide", () => s.Widescreen, v => s.Widescreen = v));
            start.Rows.Add(Toggle("pad_use", () => s.Pad, v => s.Pad = v));
            start.Rows.Add(Toggle("pad_prompts", () => s.Prompts, v => s.Prompts = v));
            start.Rows.Add(GameLangRow());
            start.Rows.Add(Toggle("game_skip", () => s.SkipIntro, v => s.SkipIntro = v));

            var gfx = NewPage("nav_gfx", "graphics", 0xb35b40, 0x6b2c1f, 0x36150f);
            // display row only with a second screen (monitor + TV)
            if (displays.Count > 1)
                gfx.Rows.Add(Choice(T.Get("gfx_display"),
                    () => displays.Select(d => string.Format("{0}: {1} × {2}{3}", d.Number, d.Width, d.Height, d.Primary ? T.Get("gfx_primary") : "")).ToArray(),
                    () => Math.Max(0, displays.IndexOf(CurrentDisplay())),
                    v => { var d = displays[v]; s.Display = d.Primary ? "" : d.Device; SetRes(GetRes()); }));
            gfx.Rows.Add(ModeRow());
            gfx.Rows.Add(Choice(T.Get("gfx_res"), ResNames, GetRes, SetRes));
            gfx.Rows.Add(Choice(T.Get("gfx_fps"),
                () => FpsValues.Select(v => v < 0 ? T.Get("gfx_fps_auto", CurrentDisplay().Hz) : v == 0 ? T.Get("gfx_fps_off") : T.Get("gfx_fps_n", v)).ToArray(),
                () => Math.Max(0, Array.IndexOf(FpsValues, s.Fps)), v => s.Fps = FpsValues[v]));
            gfx.Rows.Add(Choice(T.Get("gfx_aa"), () => new[] { T.Get("gfx_off"), "2× MSAA", "4× MSAA", "8× MSAA" },
                () => Math.Max(0, Array.IndexOf(AaValues, s.Msaa)), v => s.Msaa = AaValues[v]));
            gfx.Rows.Add(Toggle("gfx_wide", () => s.Widescreen, v => s.Widescreen = v));

            var pad = NewPage("nav_pad", "controller", 0x965069, 0x59283c, 0x2e131f);
            pad.Rows.Add(Toggle("pad_use", () => s.Pad, v => s.Pad = v));
            pad.Rows.Add(Number("pad_dead", 10, 80, 5, () => s.Deadzone, v => s.Deadzone = v));
            pad.Rows.Add(Toggle("pad_analog", () => padCfg.AnalogRoll, v => padCfg.AnalogRoll = v));
            pad.Rows.Add(Toggle("pad_freecam", () => padCfg.FreeCamera, v => padCfg.FreeCamera = v));
            pad.Rows.Add(Toggle("pad_invert", () => padCfg.InvertY, v => padCfg.InvertY = v));
            pad.Rows.Add(Number("pad_camspeed", 25, 300, 5, () => padCfg.CameraSpeed, v => padCfg.CameraSpeed = v));
            pad.Rows.Add(Toggle("pad_prompts", () => s.Prompts, v => s.Prompts = v));

            var map = NewPage("nav_map", "layout", 0x6e4f88, 0x402a53, 0x22162d);
            map.Rows.Add(Info(T.Get("act_roll"), () => T.Get("pad_l_stick")));
            map.Rows.Add(Info(T.Get("act_freecam"), () => T.Get("pad_r_stick")));
            foreach (var a in PadConfig.Actions)
            {
                var act = a;
                map.Rows.Add(Choice(act.Label, () => PadConfig.Buttons.Select(ButtonName).ToArray(),
                    () => Math.Max(0, Array.IndexOf(PadConfig.Buttons, padCfg.Map[act.Key])),
                    v => padCfg.Map[act.Key] = PadConfig.Buttons[v]));
            }
            map.Rows.Add(Act("map_reset", () => T.Get("map_reset_act"), () =>
            {
                foreach (var a in PadConfig.Actions)
                    padCfg.Map[a.Key] = a.Default;
            }));

            var game = NewPage("nav_game", "game", 0x46508c, 0x262b57, 0x131630);
            game.Rows.Add(GameLangRow());
            game.Rows.Add(Toggle("game_skip", () => s.SkipIntro, v => s.SkipIntro = v));
            game.Rows.Add(Toggle("game_fps", () => s.ShowFps, v => s.ShowFps = v));
            game.Rows.Add(Choice(T.Get("game_ui_lang"), () => new[] { T.Get("lang_auto"), "Deutsch", "English" },
                () => s.UiLanguage == "de" ? 1 : s.UiLanguage == "en" ? 2 : 0, v => s.UiLanguage = v == 1 ? "de" : v == 2 ? "en" : "auto"));

            var info = NewPage("nav_info", "about", 0x54566a, 0x30323f, 0x1a1b22);
            info.Side = "info";
            info.Rows.Add(Toggle("i_upd_auto", () => s.UpdateCheck, v => s.UpdateCheck = v));
            info.Rows.Add(Act("i_upd_row", () => updateText, OnUpdateAction));
            info.Rows.Add(Toggle("s_sounds", () => s.Sounds, v => { s.Sounds = v; sounds.Enabled = v; }));
            info.Rows.Add(Act("info_folder", () => T.Get("act_open"), () =>
            {
                try { Process.Start(new ProcessStartInfo(gameDir) { UseShellExecute = true }); } catch (Exception) { }
            }));
            if (File.Exists(uninstSetup))
                info.Rows.Add(Act("info_uninstall", () => T.Get("act_uninstall"), () =>
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(uninstSetup, "/uninstall /dir=\"" + gameDir + "\"") { WorkingDirectory = gameDir, UseShellExecute = false });
                        Close();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }));
            info.Note = () => T.Get("i_patch") + "\n" + T.Get("i_thirdparty");
        }

        // ------------------------------------------------------------------ blade layout

        float TargetEdge(int i)
        {
            int n = pages.Count;
            return i == cur ? cur * S - 3 : i > cur ? W - (n - i) * S : (i + 1) * S;
        }

        // ------------------------------------------------------------------ painting

        protected override void OnPaint(PaintEventArgs e)
        {
            hits.Clear();
            renderScale = scale;
            BladeDpi.Paint(e, this, scale, ref backBuffer, Render);
        }

        Bitmap backBuffer;

        void Render(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var bg = new SolidBrush(BladeCanvas.BgSilver)) g.FillRectangle(bg, 0, 0, W, H);

            DrawActive(g);
            for (int i = cur - 1; i >= 0; i--) DrawStrip(g, i, true);
            for (int i = cur + 1; i < pages.Count; i++) DrawStrip(g, i, false);
        }

        void DrawStrip(Graphics g, int i, bool left)
        {
            float edge = left ? (i + 1) * S : edgeX[i];
            int idx = i;
            RectangleF r;
            if (sliding && !snapshotMode && !slideCacheOff) r = DrawStripCached(g, i, left, edge);
            else r = canvas.DrawStrip(g, pages[i].Title, left, edge, i);
            hits.Add(new Hit { R = r, OnClick = () => SelectPage(idx) });
        }

        // While sliding the strips are drawn from prepared pictures too: a strip only shifts sideways with its edge, so one
        // picture of its visible band per strip and side is enough (gradients and rotated text cost ~7 ms per frame at 200 %).
        readonly Dictionary<int, Bitmap> stripCache = new Dictionary<int, Bitmap>();
        float stripScale;

        /// <summary>Quiet time: prepare one missing strip picture (all strips, both sides), so no slide starts with a hitch.</summary>
        void PrepareOneStrip()
        {
            for (int i = 0; i < pages.Count; i++)
                foreach (var left in new[] { true, false })
                    if (!stripCache.ContainsKey(i * 2 + (left ? 1 : 0))) { StripPicture(i, left); return; }
        }

        RectangleF DrawStripCached(Graphics g, int i, bool left, float edge)
        {
            float m = C + TB + 6;
            float e0 = left ? S + m : m;   // the edge inside the picture; the band starts at 0
            var bmp = StripPicture(i, left);
            int pw = bmp.Width, ph = bmp.Height;
            // whole device pixels, so the strip stays sharp while it moves
            float x = (float)Math.Round((edge - e0) * renderScale) / renderScale;
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.DrawImage(bmp, new RectangleF(x, 0, pw / renderScale, H), new RectangleF(0, 0, pw, ph), GraphicsUnit.Pixel);
            g.Restore(st);
            return left ? new RectangleF(i * S, 0, S + TB, H) : new RectangleF(edge - TB, 0, S + TB, H);
        }

        Bitmap StripPicture(int i, bool left)
        {
            float m = C + TB + 6, bandW = S + 2 * m;
            float e0 = left ? S + m : m;
            int pw = (int)Math.Ceiling(bandW * renderScale), ph = (int)Math.Round(H * renderScale);
            if (stripScale != renderScale)
            {
                foreach (var b in stripCache.Values) b.Dispose();
                stripCache.Clear();
                stripScale = renderScale;
            }
            int key = i * 2 + (left ? 1 : 0);
            Bitmap bmp;
            if (!stripCache.TryGetValue(key, out bmp))
            {
                bmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
                bmp.SetResolution(96, 96);
                using (var sg = Graphics.FromImage(bmp))
                {
                    sg.SmoothingMode = SmoothingMode.AntiAlias;
                    sg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    sg.ScaleTransform(renderScale, renderScale);
                    canvas.DrawStrip(sg, pages[i].Title, left, e0, i);
                }
                stripCache[key] = bmp;
            }
            return bmp;
        }

        // While a blade slides its content does not change, it only moves: it is drawn once into this bitmap (at its
        // final place, real pixel size) and then just shifted. A full render at 200 % takes ~80 ms - far more than the
        // 15 ms animation step, which made the sliding stutter. After the slide the blade is drawn normally again.
        // The neighbours' pictures are prepared ahead in idle time, so the first frame of a slide has no hitch either.
        bool sliding;
        bool slideCacheOff;   // /bench only: measure the old full render per frame
        readonly Dictionary<int, Bitmap> slideCache = new Dictionary<int, Bitmap>();
        float slideScale;
        DateTime lastChange = DateTime.UtcNow;

        /// <summary>Something on the pages changed (value, focus, status, controller): prepared pictures are outdated.</summary>
        void DropSlideCache()
        {
            lastChange = DateTime.UtcNow;
            foreach (var b in slideCache.Values) b.Dispose();
            slideCache.Clear();
        }

        /// <summary>Draws page i (focus on its first row, as after LB/RB) at its final place into a bitmap at real pixel size.</summary>
        Bitmap BuildSlideCache(int i)
        {
            int pw = (int)Math.Round(W * renderScale), ph = (int)Math.Round(H * renderScale);
            int keepCur = cur, keepFocus = focus;
            var keepHits = new List<Hit>(hits);
            var bmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
            bmp.SetResolution(96, 96);
            try
            {
                cur = i;
                if (i != keepCur) focus = 0;
                using (var cg = Graphics.FromImage(bmp))
                {
                    cg.SmoothingMode = SmoothingMode.AntiAlias;
                    cg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    cg.ScaleTransform(renderScale, renderScale);
                    DrawActiveAt(cg, TargetEdge(i));
                }
            }
            finally
            {
                cur = keepCur;
                focus = keepFocus;
                hits.Clear();
                hits.AddRange(keepHits);
            }
            return bmp;
        }

        /// <summary>Quiet time (0.4 s without changes): prepare the pictures of the pages next to the current one.</summary>
        void PrepareNeighbours()
        {
            if (sliding || snapshotMode || IsDisposed || !Visible || Opacity == 0 || Form.ActiveForm != this) return;
            if ((DateTime.UtcNow - lastChange).TotalMilliseconds < 400) return;
            if (slideScale != scale) { DropSlideCache(); slideScale = scale; }
            float keep = renderScale;
            renderScale = scale;
            foreach (var i in new[] { cur + 1, cur - 1 })
            {
                if (i < 0 || i >= pages.Count || slideCache.ContainsKey(i)) continue;
                slideCache[i] = BuildSlideCache(i);
                renderScale = keep;
                return;   // one per call, the window stays responsive
            }
            PrepareOneStrip();
            renderScale = keep;
        }

        void DrawActive(Graphics g)
        {
            float target = TargetEdge(cur);
            if (sliding && !snapshotMode && !slideCacheOff && edgeX[cur] >= target)
            {
                int pw = (int)Math.Round(W * renderScale), ph = (int)Math.Round(H * renderScale);
                if (slideScale != renderScale) { DropSlideCache(); slideScale = renderScale; }
                Bitmap cache;
                if (!slideCache.TryGetValue(cur, out cache) || cache.Width != pw || cache.Height != ph)
                    slideCache[cur] = cache = BuildSlideCache(cur);
                // whole device pixels, so the picture stays sharp while it moves. No clip path needed: the picture already
                // has the blade's shape (transparent outside), shifted by dx it matches the shape at the current edge.
                float dx = (float)Math.Round((edgeX[cur] - target) * renderScale) / renderScale;
                var st = g.Save();
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.CompositingQuality = CompositingQuality.HighSpeed;
                // only the blade's part of the picture (left of it everything is transparent)
                int sx = Math.Max(0, (int)Math.Floor((target - C - TB - 2) * renderScale));
                float lx = sx / renderScale;
                g.DrawImage(cache, new RectangleF(lx + dx, 0, W - lx, H), new RectangleF(sx, 0, pw - sx, ph), GraphicsUnit.Pixel);
                g.Restore(st);
                return;
            }
            DrawActiveAt(g, edgeX[cur]);
        }

        void DrawActiveAt(Graphics g, float edge)
        {
            var p = pages[cur];
            using (var shape = canvas.RightShape(edge))
            {
                var saved = g.Save();
                g.SetClip(shape);
                canvas.FillBlade(g, edge, p.C0, p.C1, p.C2, 340, 620, 420);
                if (p.Side == "start") DrawScene(g, edge);

                float cl = edge + 3 + TB + 28;
                float cw = (W - (pages.Count - 1 - cur) * S - TB - 26) - (cur * S + TB + 28);
                bool status = !string.IsNullOrEmpty(statusMessage);
                var hints = new List<BladeHint>
                {
                    new BladeHint { Glyphs = new[] { "lb", "rb" }, Text = T.Get("pad_page"), Act = () => SelectPage(cur < pages.Count - 1 ? cur + 1 : 0) },
                    new BladeHint { Glyphs = new[] { "y" }, Text = T.Get("pad_apply"), Act = SaveAndApply },
                    new BladeHint { Glyphs = new[] { "b" }, Text = T.Get("pad_close"), Act = CloseWithSound },
                    new BladeHint { Glyphs = new[] { "a" }, Text = T.Get("pad_select"), Act = () => ActivateFocused() },
                };
                canvas.DrawHeadAndFoot(g, edge, cl, cw, p.Title, status ? statusMessage : T.Get("motto"), status, hints, GlyphKind(),
                    (r, act) => hits.Add(new Hit { R = r, OnClick = act }));
                DrawRows(g, p, cl, cw);
                if (p.Side == "start") DrawStartSide(g, cl + SideRows + SideGap, cl + cw);
                if (p.Side == "info") DrawInfoSide(g, cl + SideRows + SideGap, cl + cw);
                g.Restore(saved);
            }
        }

        /// <summary>The player's own splash picture behind the PLAY button, faded softly into the blade (design B).</summary>
        void DrawScene(Graphics g, float edge)
        {
            if (scene == null) return;
            const int PhotoX = 300, PhotoH = 340;
            float x = edge + 3 + PhotoX, w = W - (pages.Count - 1 - cur) * S - (cur * S + PhotoX);
            var area = new RectangleF(x, HeadH + 1, w, PhotoH);
            // the size does not depend on the edge, so the prepared picture is reused while the blade slides
            int pw = (int)Math.Round(area.Width * renderScale), ph = (int)Math.Round(area.Height * renderScale);
            if (pw < 8 || ph < 8) return;
            if (scenePrepared == null || scenePrepared.Width != pw || scenePrepared.Height != ph)
            {
                if (scenePrepared != null) scenePrepared.Dispose();
                scenePrepared = Banner.FadedPhoto(scene, pw, ph);
            }
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(scenePrepared, area, new RectangleF(0, 0, pw, ph), GraphicsUnit.Pixel);
            g.Restore(st);
        }

        void DrawRows(Graphics g, Page p, float cl, float cw)
        {
            float listW = p.Side != null ? SideRows : cw;
            // bottom limit: above the start status / note / footer
            float limit = H - FootH - 12;
            if (p.Side == "start") limit = H - 84 - 16 - 12;
            float noteTop = NoteTop(g, p, cw);
            if (noteTop > 0) limit = Math.Min(limit, noteTop - 12);
            float avail = limit - RowsTop;
            int n = p.Rows.Count;
            float total = n * (RowH + RowGap) - RowGap;
            bool scroll = total > avail;
            if (!scroll) p.Scroll = 0;
            float rowW = scroll ? listW - 12 : listW;

            wheelPage = null;
            if (!scroll)
            {
                for (int i = 0; i < n; i++)
                {
                    var r = new RectangleF(cl, RowsTop + i * (RowH + RowGap), rowW, RowH);
                    var pill = DrawRow(g, p, i, r);
                    AddRowHits(p, i, r, pill);
                }
            }
            else
            {
                // keep the focused row out of the fade zone
                const int M = 26;
                float fTop = focus * (RowH + RowGap), fBot = fTop + RowH;
                if (fTop - M < p.Scroll) p.Scroll = (int)Math.Max(0, fTop - M);
                if (fBot + M > p.Scroll + avail) p.Scroll = (int)(fBot + M - avail);
                p.Scroll = (int)Math.Max(0, Math.Min(total - avail, p.Scroll));

                int pad = 4;
                var pills = new RectangleF[n];
                // the list is drawn into a bitmap at the real screen resolution (stays sharp at 150 / 200 %)
                float rs = renderScale;
                float bw = rowW + pad * 2, bh = avail + pad * 2;
                using (var bmp = new Bitmap((int)Math.Ceiling(bw * rs), (int)Math.Ceiling(bh * rs), PixelFormat.Format32bppPArgb))
                {
                    bmp.SetResolution(96, 96);
                    using (var bg = Graphics.FromImage(bmp))
                    {
                        bg.SmoothingMode = SmoothingMode.AntiAlias;
                        bg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        bg.ScaleTransform(rs, rs);
                        bg.TranslateTransform(pad, pad - p.Scroll);
                        for (int i = 0; i < n; i++)
                            pills[i] = DrawRow(bg, p, i, new RectangleF(0, i * (RowH + RowGap), rowW, RowH));
                    }
                    BladeCanvas.FadeEdges(bmp, rs, pad, p.Scroll > 1, p.Scroll + avail < total - 1);
                    g.DrawImage(bmp, new RectangleF(cl - pad, RowsTop - pad, bw, bh));
                }
                // hit areas for the visible part of each row (list coordinates -> window)
                for (int i = 0; i < n; i++)
                {
                    float y = RowsTop + i * (RowH + RowGap) - p.Scroll;
                    float top = Math.Max(RowsTop, y), bot = Math.Min(y + RowH, RowsTop + avail);
                    if (bot - top < 4) continue;
                    var pill = pills[i];
                    pill.Offset(cl, RowsTop - p.Scroll);
                    AddRowHits(p, i, new RectangleF(cl, top, rowW, bot - top), pill);
                }
                // scrollbar
                float tx = cl + listW - 6;
                using (var track = new SolidBrush(Color.FromArgb(46, 0, 0, 0)))
                using (var thumb = new SolidBrush(Color.FromArgb(115, 255, 255, 255)))
                {
                    BladeCanvas.FillRound(g, track, new RectangleF(tx, RowsTop, 6, avail), 3);
                    float th = Math.Max(30, avail * avail / total);
                    float ty = RowsTop + (avail - th) * p.Scroll / (total - avail);
                    BladeCanvas.FillRound(g, thumb, new RectangleF(tx, ty, 6, th), 3);
                }
                wheelPage = p;
            }

            // note (Info)
            if (noteTop > 0)
            {
                using (var line = new Pen(Color.FromArgb(41, 255, 255, 255)))
                    g.DrawLine(line, cl, noteTop, cl + cw, noteTop);
                var nf = Theme.Display(9f, FontStyle.Regular);
                using (var nb = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                    g.DrawString(p.Note(), nf, nb, new RectangleF(cl, noteTop + 7, cw, H - FootH - noteTop));
            }

            if (p.Side == "start") DrawStatusLine(g, cl, cw);
        }

        Page wheelPage;

        float NoteTop(Graphics g, Page p, float cw)
        {
            if (p.Note == null) return 0;
            var text = p.Note();
            if (string.IsNullOrEmpty(text)) return 0;
            var sz = g.MeasureString(text, Theme.Display(9f, FontStyle.Regular), (int)cw);
            return H - FootH - 14 - sz.Height - 8;
        }

        /// <summary>Draws one row and returns the value pill's rectangle (same coordinates as r).</summary>
        RectangleF DrawRow(Graphics g, Page p, int i, RectangleF r)
        {
            var row = p.Rows[i];
            return BladeCanvas.DrawRow(g, r, row.Label, row.Value != null ? row.Value() : "", row.Kind,
                row.Kind == RowKind.Toggle && row.IsOn(), i == focus);
        }

        /// <summary>Click on a row: focus it and act; on the left half of a value pill step back instead.</summary>
        void AddRowHits(Page p, int i, RectangleF r, RectangleF pill)
        {
            int idx = i;
            var row = p.Rows[idx];
            hits.Add(new Hit
            {
                R = r,
                Hand = row.Kind != RowKind.Info,
                OnPoint = ev =>
                {
                    if (focus != idx) { focus = idx; sounds.Play("move"); }
                    float px = ev.X / scale, py = ev.Y / scale;
                    bool stepper = row.Kind == RowKind.Choice || row.Kind == RowKind.Number;
                    if (stepper && pill.Contains(px, py) && px < pill.Left + pill.Width / 2) ChangeFocused(-1);
                    else if (row.Kind != RowKind.Info) ActivateFocused();
                    Invalidate();
                },
            });
        }

        void DrawStatusLine(Graphics g, float cl, float cw)
        {
            var f = Theme.Display(9f, FontStyle.Regular);
            float y = H - 84 - 16;
            var dim = Color.FromArgb(168, 255, 255, 255);
            var dot = Color.FromArgb(204, 140, 210, 110);
            var off = Color.FromArgb(120, 255, 255, 255);

            string pad = activePadKind == PadKind.Xbox ? T.Get("pad_xbox") : activePadKind == PadKind.PlayStation ? T.Get("pad_sony") : T.Get("pad_none");
            pad = pad.TrimEnd('.');
            string ver = pendingUpdate != null ? T.Get("i_upd_avail", pendingUpdate.Version)
                : updateChecked ? T.Get("st_latest") : T.Get("i_upd_idle");
            string found = T.Get("st_found");

            float wFound = g.MeasureString(found + " ", f).Width;
            float wPad = 13 + g.MeasureString(pad, f).Width;
            float wVer = 13 + g.MeasureString(ver, f).Width;
            float gap = 22;
            float pathW = cw - (13 + wFound) - wPad - wVer - gap * 2;

            float x = cl;
            BladeCanvas.DrawDot(g, x, y, dot);
            using (var b = new SolidBrush(dim)) g.DrawString(found, f, b, x + 13, y);
            x += 13 + wFound;
            // game folder: shortened in the middle (drive\first\…\last), full path as tooltip
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisPath })
            {
                var used = g.MeasureString(gameDir, f, new SizeF(Math.Max(20, pathW), 18), fmt);
                var rect = new RectangleF(x, y, Math.Max(20, Math.Min(pathW, used.Width + 2)), 18);
                using (var pb = new SolidBrush(Color.FromArgb(115, 255, 255, 255)))
                    g.DrawString(gameDir, f, pb, rect, fmt);
                hits.Add(new Hit { R = rect, Hand = false, Tip = T.Get("st_folder") + " " + gameDir });
                x += rect.Width + gap;
            }

            BladeCanvas.DrawDot(g, x, y, activePadKind == PadKind.None ? off : dot);
            using (var b = new SolidBrush(dim)) g.DrawString(pad, f, b, x + 13, y);
            x += wPad + gap;
            BladeCanvas.DrawDot(g, x, y, pendingUpdate != null ? Color.FromArgb(220, BladeCanvas.Accent) : dot);
            using (var b = new SolidBrush(dim)) g.DrawString(ver, f, b, x + 13, y);
            if (pendingUpdate != null)
                hits.Add(new Hit { R = new RectangleF(x, y - 2, wVer, 20), OnClick = () => SelectPage(pages.Count - 1) });
        }

        void DrawStartSide(Graphics g, float x, float right)
        {
            var r = new RectangleF(x, RowsTop, right - x, 52);
            BladeCanvas.DrawBigButton(g, r, "start", T.Get("btn_play"), GlyphKind());
            hits.Add(new Hit { R = r, OnClick = PlayNow });
        }

        void DrawInfoSide(Graphics g, float x, float right)
        {
            var r = new RectangleF(x, RowsTop, right - x, 66);
            BladeCanvas.DrawGlass(g, r, 10);
            var logo = new RectangleF(r.Left + 9, r.Top + 9, 48, 48);
            if (labsLogo != null)
            {
                using (var clip = new GraphicsPath())
                {
                    clip.AddEllipse(logo);
                    var st = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(labsLogo, logo);
                    g.Restore(st);
                }
            }
            var tr = new RectangleF(logo.Right + 8, r.Top + 13, r.Right - logo.Right - 16, 20);
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                using (var b = new SolidBrush(Color.White)) g.DrawString("BockwurstWilly Labs", Theme.Display(10.5f, FontStyle.Regular), b, tr, fmt);
                using (var b = new SolidBrush(Color.FromArgb(200, 255, 255, 255))) g.DrawString("bockwurstwilly.github.io", Theme.Display(9f, FontStyle.Regular), b,
                    new RectangleF(tr.X, tr.Y + 21, tr.Width, 18), fmt);
            }
            hits.Add(new Hit { R = r, OnClick = () => Updater.OpenPage("https://bockwurstwilly.github.io/"), Tip = "https://bockwurstwilly.github.io/" });
        }

        // ------------------------------------------------------------------ navigation

        void SelectPage(int idx)
        {
            idx = Math.Max(0, Math.Min(pages.Count - 1, idx));
            if (idx == cur) return;
            int old = cur;
            Bitmap leaving;
            if (slideCache.TryGetValue(old, out leaving)) { leaving.Dispose(); slideCache.Remove(old); }   // its focus row is reset
            cur = idx;
            focus = 0;
            // blades that change sides jump, the one sliding in or out animates
            for (int i = 0; i < pages.Count; i++)
            {
                if (i < cur) edgeX[i] = TargetEdge(i);
                else if (i == cur && old > cur) edgeX[i] = TargetEdge(i);
            }
            sounds.Play("page");
            lastChange = DateTime.UtcNow;
            if (snapshotMode) { for (int i = 0; i < pages.Count; i++) edgeX[i] = TargetEdge(i); }
            else { sliding = true; animTimer.Start(); }
            Invalidate();
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            bool moving = false;
            for (int i = 0; i < pages.Count; i++)
            {
                float t = TargetEdge(i);
                float d = t - edgeX[i];
                if (Math.Abs(d) < 0.6f) edgeX[i] = t;
                else { edgeX[i] += d * 0.3f; moving = true; }
            }
            if (!moving) { animTimer.Stop(); sliding = false; }
            Invalidate();
        }

        void MoveFocus(int d)
        {
            int n = pages[cur].Rows.Count;
            if (n == 0) return;
            int nf = Math.Max(0, Math.Min(n - 1, focus + d));
            if (nf != focus) { focus = nf; sounds.Play("move"); Invalidate(); }
        }

        void ChangeFocused(int d)
        {
            DropSlideCache();
            var rows = pages[cur].Rows;
            if (focus >= rows.Count) return;
            var row = rows[focus];
            if (row.Change == null) return;
            row.Change(d);
            sounds.Play(row.Kind == RowKind.Toggle ? "toggle" : "value");
            Invalidate();
        }

        void ActivateFocused()
        {
            DropSlideCache();
            var rows = pages[cur].Rows;
            if (focus >= rows.Count) return;
            var row = rows[focus];
            if (row.Activate != null) { sounds.Play("select"); row.Activate(); }
            else ChangeFocused(+1);
            Invalidate();
        }

        void CloseWithSound()
        {
            sounds.Play("back");
            Thread.Sleep(120);
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            lastChange = DateTime.UtcNow;
            switch (keyData)
            {
                case Keys.Up: MoveFocus(-1); return true;
                case Keys.Down: MoveFocus(+1); return true;
                case Keys.Left: ChangeFocused(-1); return true;
                case Keys.Right: ChangeFocused(+1); return true;
                case Keys.Enter:
                case Keys.Space: ActivateFocused(); return true;
                case Keys.PageUp:
                case Keys.Q: SelectPage(cur - 1); return true;
                case Keys.PageDown:
                case Keys.E: SelectPage(cur + 1); return true;
                case Keys.Escape: CloseWithSound(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        Hit HitAt(Point pt)
        {
            var p = new PointF(pt.X / scale, pt.Y / scale);
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].R.Contains(p) && (hits[i].OnClick != null || hits[i].OnPoint != null || hits[i].Tip != null))
                    return hits[i];
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var h = HitAt(e.Location);
            if (h == null) return;
            if (h.OnPoint != null) h.OnPoint(e);
            else if (h.OnClick != null) h.OnClick();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = HitAt(e.Location);
            Cursor = h != null && h.Hand && (h.OnClick != null || h.OnPoint != null) ? Cursors.Hand : Cursors.Default;
            string t = h != null ? h.Tip : null;
            if (t != shownTip)
            {
                shownTip = t;
                if (t == null) tip.Hide(this);
                else tip.Show(t, this, e.X + 12, e.Y + 22, 6000);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (wheelPage == null || wheelPage != pages[cur]) return;
            // the wheel moves the focus, so the list follows it exactly like with the controller
            MoveFocus(e.Delta > 0 ? -1 : 1);
        }

        // ------------------------------------------------------------------ controller

        void OnPadTick(object sender, EventArgs e)
        {
            if (starting) return;
            if (statusMessage != null && DateTime.UtcNow >= statusUntil)
            {
                statusMessage = null;
                DropSlideCache();
                Invalidate();
            }

            var s = pads.Poll();
            if (pads.Kind != activePadKind)
            {
                activePadKind = pads.Kind;
                DropSlideCache();
                Invalidate();
            }
            if (Form.ActiveForm != this)
            {
                prevButtons = s.Buttons;
                return;
            }

            ushort pressed = (ushort)(s.Buttons & ~prevButtons);
            prevButtons = s.Buttons;

            int ay = s.Has(Pads.DPadUp) || s.LY > 16000 ? -1 : (s.Has(Pads.DPadDown) || s.LY < -16000 ? 1 : 0);
            int ax = s.Has(Pads.DPadLeft) || s.LX < -16000 ? -1 : (s.Has(Pads.DPadRight) || s.LX > 16000 ? 1 : 0);
            bool moveY = (ay != 0 && ay != prevAxisY) || (ay != 0 && DateTime.UtcNow >= nextRepeat);
            bool moveX = (ax != 0 && ax != prevAxisX) || (ax != 0 && DateTime.UtcNow >= nextRepeat);
            if (ay != prevAxisY || ax != prevAxisX) nextRepeat = DateTime.UtcNow.AddMilliseconds(400);
            else if (moveY || moveX) nextRepeat = DateTime.UtcNow.AddMilliseconds(110);
            prevAxisY = ay;
            prevAxisX = ax;

            if ((pressed & Pads.LB) != 0) SelectPage(cur - 1);
            if ((pressed & Pads.RB) != 0) SelectPage(cur + 1);
            if ((pressed & Pads.Y) != 0) SaveAndApply();
            if ((pressed & Pads.B) != 0) { CloseWithSound(); return; }
            if ((pressed & Pads.Start) != 0) { PlayNow(); return; }
            if (moveY) MoveFocus(ay);
            if (moveX) ChangeFocused(ax);
            if ((pressed & Pads.A) != 0) ActivateFocused();
            if (pressed != 0 || moveX || moveY) lastChange = DateTime.UtcNow;
            PrepareNeighbours();
        }

        PadKind GlyphKind()
        {
            return activePadKind != PadKind.None ? activePadKind : PadKind.Xbox;
        }

        // ------------------------------------------------------------------ actions

        void ShowStatus(string msg)
        {
            DropSlideCache();
            statusMessage = msg;
            statusUntil = DateTime.UtcNow.AddSeconds(4);
            Invalidate();
        }

        /// <summary>Writes the launcher choices and the game's files; refused while the game runs.</summary>
        bool SaveAll()
        {
            try
            {
                if (Game.IsRunning(gameDir))
                {
                    ShowStatus(T.Get("st_running"));
                    return false;
                }
                settings.Save(gameDir);
                settings.Apply(gameDir);
                padCfg.Save(gameDir);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        void SaveAndApply()
        {
            if (!SaveAll()) { sounds.Play("back"); return; }
            sounds.Play("apply");
            ShowStatus(T.Get("st_saved"));
        }

        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int dwProcessId);

        public void PlayNow()
        {
            if (starting) return;
            if (!SaveAll())
            {
                // /play: nothing started (game already running, error) - don't leave an invisible window behind
                if (Opacity == 0) Close();
                return;
            }
            try
            {
                if (Opacity > 0) { sounds.Play("play"); Thread.Sleep(350); }
                starting = true;
                padTimer.Stop();
                Hide();
                var proc = Process.Start(new ProcessStartInfo(Path.Combine(gameDir, Game.PlayerExe))
                {
                    WorkingDirectory = Path.Combine(gameDir, Game.BinDir),
                    UseShellExecute = false,
                });
                if (proc != null)
                {
                    AllowSetForegroundWindow(proc.Id);
                    try { proc.WaitForInputIdle(3000); } catch (Exception) { }
                }
                // the controller is handled in the game itself (plugin): the launcher's work is done
                Close();
            }
            catch (Exception ex)
            {
                starting = false;
                padTimer.Start();
                if (Opacity > 0) Show();
                MessageBox.Show(T.Get("err_start", ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                if (Opacity == 0) Close();
            }
        }

        /// <summary>Look for updates each time the launcher starts (if enabled), never in /play or /snapshot.</summary>
        void MaybeAutoCheckUpdate()
        {
            if (!settings.UpdateCheck || snapshotMode || Opacity == 0) return;
            CheckUpdatesAsync(true);
        }

        void OnUpdateAction()
        {
            if (updateBusy) return;
            if (pendingUpdate != null)
            {
                if (!Updater.CanInstall(gameDir))
                {
                    Updater.OpenPage(pendingUpdate.PageUrl);
                    return;
                }
                if (Game.IsRunning(gameDir))
                {
                    ShowStatus(T.Get("st_running"));
                    return;
                }
                if (MessageBox.Show(this, T.Get("upd_confirm", pendingUpdate.Version), Text,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                var info = pendingUpdate;
                updateBusy = true;
                DropSlideCache();
                updateText = T.Get("i_upd_downloading");
                Invalidate();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        var setup = Updater.Download(info);
                        RunOnUi(() =>
                        {
                            Updater.StartSetup(setup, gameDir, settings.UiLanguage);
                            Close();
                        });
                    }
                    catch (Exception ex)
                    {
                        RunOnUi(() =>
                        {
                            updateBusy = false;
                            updateText = T.Get("i_upd_err");
                            Invalidate();
                            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                    }
                });
                return;
            }
            CheckUpdatesAsync(false);
        }

        void RunOnUi(Action a)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(a);
            }
            catch (InvalidOperationException) { }
        }

        void CheckUpdatesAsync(bool silent)
        {
            updateBusy = true;
            DropSlideCache();
            updateText = T.Get("i_upd_checking");
            Invalidate();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var info = Updater.Check();
                    RunOnUi(() =>
                    {
                        DropSlideCache();
                        updateBusy = false;
                        updateChecked = true;
                        pendingUpdate = info;
                        if (info != null)
                        {
                            updateText = Updater.CanInstall(gameDir) ? T.Get("btn_install_upd", info.Version) : T.Get("btn_open_rel");
                            ShowStatus(T.Get("i_upd_avail", info.Version));
                        }
                        else updateText = T.Get("i_upd_latest");
                        Invalidate();
                    });
                }
                catch (Exception)
                {
                    RunOnUi(() =>
                    {
                        updateBusy = false;
                        updateText = silent ? T.Get("btn_check_upd") : T.Get("i_upd_err");
                        Invalidate();
                    });
                }
            });
        }

        // ------------------------------------------------------------------ /bench

        /// <summary>
        /// Test switch: slides through every page like LB/RB and back, renders each animation frame off screen at the
        /// given scale (as the window would) and returns the time per frame. The window timer steps every 15 ms.
        /// cached = false measures the old way (full render per frame) for comparison.
        /// </summary>
        public string Bench(float s, bool cached)
        {
            renderScale = s;
            sounds.Enabled = false;
            padTimer.Stop();
            slideCacheOff = !cached;
            DropSlideCache();
            var times = new List<double>();
            var sw = new Stopwatch();
            int start = cur;
            using (var bmp = new Bitmap((int)Math.Round(W * s), (int)Math.Round(H * s), PixelFormat.Format32bppPArgb))
            {
                bmp.SetResolution(96, 96);
                var order = Enumerable.Range(1, pages.Count - 1).Concat(Enumerable.Range(0, pages.Count - 1).Reverse()).ToList();
                foreach (var target in order)
                {
                    int old = cur;
                    if (cached)
                    {
                        // what the quiet-time handler does while the user looks at a page (not timed)
                        if (slideScale != renderScale) { DropSlideCache(); slideScale = renderScale; }
                        foreach (var i in new[] { old + 1, old - 1 })
                            if (i >= 0 && i < pages.Count && !slideCache.ContainsKey(i)) slideCache[i] = BuildSlideCache(i);
                        for (int k = 0; k < pages.Count * 2; k++) PrepareOneStrip();
                    }
                    Bitmap leaving;
                    if (slideCache.TryGetValue(old, out leaving)) { leaving.Dispose(); slideCache.Remove(old); }
                    cur = target;
                    focus = 0;
                    for (int i = 0; i < pages.Count; i++)
                        if (i < cur || (i == cur && old > cur)) edgeX[i] = TargetEdge(i);
                    sliding = true;
                    for (int frame = 0; frame < 60; frame++)
                    {
                        bool moving = false;
                        for (int i = 0; i < pages.Count; i++)
                        {
                            float d = TargetEdge(i) - edgeX[i];
                            if (Math.Abs(d) < 0.6f) edgeX[i] = TargetEdge(i); else { edgeX[i] += d * 0.3f; moving = true; }
                        }
                        sw.Restart();
                        using (var g = Graphics.FromImage(bmp))
                        {
                            hits.Clear();
                            g.ScaleTransform(s, s);
                            Render(g);
                        }
                        sw.Stop();
                        times.Add(sw.Elapsed.TotalMilliseconds);
                        if (!moving) { sliding = false; break; }
                    }
                }
            }
            slideCacheOff = false;
            DropSlideCache();
            cur = start;
            times.Sort();
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "scale {0}, {1}: {2} frames, median {3:0.0} ms, 90 % {4:0.0} ms, max {5:0.0} ms (timer 15 ms)",
                s, cached ? "prepared pictures" : "full render", times.Count, times[times.Count / 2], times[times.Count * 9 / 10], times[times.Count - 1]);
        }

        // ------------------------------------------------------------------ /snapshot

        /// <summary>Scale for /snapshot (1 = 100 %, 2 = 200 %); set by /scale=.</summary>
        public float SnapshotScale = 1f;

        /// <summary>Renders every page as PNG (window content only, no Windows frame) in controller view.</summary>
        public void Snapshot(string folder)
        {
            renderScale = SnapshotScale;
            Directory.CreateDirectory(folder);
            snapshotMode = true;
            sounds.Enabled = false;
            padTimer.Stop();
            activePadKind = PadKind.Xbox;
            updateChecked = true;
            updateText = T.Get("i_upd_latest");
            for (int i = 0; i < pages.Count; i++)
            {
                cur = i;
                for (int k = 0; k < pages.Count; k++) edgeX[k] = TargetEdge(k);
                focus = pages[i].Rows.Count > 1 ? 1 : 0;
                using (var bmp = new Bitmap((int)Math.Round(W * renderScale), (int)Math.Round(H * renderScale), PixelFormat.Format32bppArgb))
                {
                    bmp.SetResolution(96, 96);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        hits.Clear();
                        g.ScaleTransform(renderScale, renderScale);
                        Render(g);
                    }
                    bmp.Save(Path.Combine(folder, "launcher_" + pages[i].Name + ".png"), ImageFormat.Png);
                }
            }
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                padTimer.Stop(); padTimer.Dispose();
                animTimer.Stop(); animTimer.Dispose();
                pads.Dispose();
                sounds.Dispose();
                tip.Dispose();
                if (labsLogo != null) labsLogo.Dispose();
                if (scene != null) scene.Dispose();
                if (scenePrepared != null) scenePrepared.Dispose();
                DropSlideCache();
                foreach (var b in stripCache.Values) b.Dispose();
                stripCache.Clear();
                if (backBuffer != null) backBuffer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
