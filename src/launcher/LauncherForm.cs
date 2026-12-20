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
        public readonly List<Row> Rows = new List<Row>();
    }

    sealed partial class LauncherForm : Form
    {
        const int W = 1060, H = 660;
        readonly string gameDir;
        readonly HdSettings settings;
        readonly PadConfig padCfg;
        readonly List<DisplayInfo> displays = Displays.All();
        readonly Pads pads = new Pads();
        readonly MenuSounds sounds = new MenuSounds();
        readonly System.Windows.Forms.Timer padTimer = new System.Windows.Forms.Timer { Interval = 50 };
        readonly ToolTip tip = new ToolTip { InitialDelay = 300, ReshowDelay = 100 };
        readonly List<Page> pages = new List<Page>();
        readonly string uninstSetup;
        Image labsLogo;
        float scale = 1f;          // window DPI / 96
        float renderScale = 1f;    // scale of the surface currently drawn on (window or /snapshot bitmap)

        int cur = 1, focus;
        PadKind activePadKind = PadKind.None;
        bool starting;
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


            Text = T.Get("title");
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(41,36,49);
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            scale = Fit(BladeDpi.WindowDpi(this) / 96f);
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
            padTimer.Tick += OnPadTick;
            padTimer.Start();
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
                scale = Fit(s);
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

        Page NewPage(string key, string name)
        {
            var p = new Page { Title = T.Get(key), Name = name };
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
            if (settings.Mode == "borderless") return new[] { T.Get("gfx_res_native", d.Width, d.Height) };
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
            if (settings.Mode == "borderless") return;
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

            var start = NewPage("nav_start", "start");
            start.Rows.Add(ModeRow());
            start.Rows.Add(Toggle("gfx_wide", () => s.Widescreen, v => s.Widescreen = v));
            start.Rows.Add(Toggle("pad_use", () => s.Pad, v => s.Pad = v));
            start.Rows.Add(Toggle("pad_prompts", () => s.Prompts, v => s.Prompts = v));
            start.Rows.Add(GameLangRow());
            start.Rows.Add(Toggle("game_skip", () => s.SkipIntro, v => s.SkipIntro = v));

            var gfx = NewPage("nav_gfx", "graphics");
            // display row only with a second screen (monitor + TV)
            if (displays.Count > 1)
                gfx.Rows.Add(Choice(T.Get("gfx_display"),
                    () => displays.Select(d => string.Format("{0}: {1} × {2}{3}", d.Number, d.Width, d.Height, d.Primary ? T.Get("gfx_primary") : "")).ToArray(),
                    () => Math.Max(0, displays.IndexOf(CurrentDisplay())),
                    v => { var d = displays[v]; s.Display = d.Primary ? "" : d.Device; SetRes(GetRes()); }));
            gfx.Rows.Add(ModeRow());
            gfx.Rows.Add(Choice(T.Get("gfx_res"), ResNames, GetRes, SetRes));
            gfx.Rows.Add(Choice(T.Get("gfx_fps"),
                () => FpsValues.Select(v => v < 0 ? T.Get(s.UsesVSync ? "gfx_fps_auto" : "gfx_fps_limit", CurrentDisplay().Hz) : v == 0 ? T.Get("gfx_fps_off") : T.Get("gfx_fps_n", v)).ToArray(),
                () => Math.Max(0, Array.IndexOf(FpsValues, s.Fps)), v => s.Fps = FpsValues[v]));
            gfx.Rows.Add(Choice(T.Get("gfx_aa"), () => new[] { T.Get("gfx_off"), "2× MSAA", "4× MSAA", "8× MSAA" },
                () => Math.Max(0, Array.IndexOf(AaValues, s.Msaa)), v => s.Msaa = AaValues[v]));
            gfx.Rows.Add(Toggle("gfx_wide", () => s.Widescreen, v => s.Widescreen = v));

            var pad = NewPage("nav_pad", "controller");
            pad.Rows.Add(Toggle("pad_use", () => s.Pad, v => s.Pad = v));
            pad.Rows.Add(Number("pad_dead", 10, 80, 5, () => s.Deadzone, v => s.Deadzone = v));
            pad.Rows.Add(Toggle("pad_analog", () => padCfg.AnalogRoll, v => padCfg.AnalogRoll = v));
            pad.Rows.Add(Toggle("pad_freecam", () => padCfg.FreeCamera, v => padCfg.FreeCamera = v));
            pad.Rows.Add(Toggle("pad_invert", () => padCfg.InvertY, v => padCfg.InvertY = v));
            pad.Rows.Add(Number("pad_camspeed", 25, 300, 5, () => padCfg.CameraSpeed, v => padCfg.CameraSpeed = v));
            pad.Rows.Add(Toggle("pad_prompts", () => s.Prompts, v => s.Prompts = v));

            var map = NewPage("nav_map", "layout");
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

            var game = NewPage("nav_game", "game");
            game.Rows.Add(GameLangRow());
            game.Rows.Add(Toggle("game_skip", () => s.SkipIntro, v => s.SkipIntro = v));
            game.Rows.Add(Toggle("game_fps", () => s.ShowFps, v => s.ShowFps = v));
            game.Rows.Add(Choice(T.Get("game_ui_lang"), () => new[] { T.Get("lang_auto"), "Deutsch", "English" },
                () => s.UiLanguage == "de" ? 1 : s.UiLanguage == "en" ? 2 : 0, v => s.UiLanguage = v == 1 ? "de" : v == 2 ? "en" : "auto"));

            var info = NewPage("nav_info", "about");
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
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            hits.Clear();
            renderScale = scale;
            BladeDpi.Paint(e, this, scale, ref backBuffer, Render);
        }

        Bitmap backBuffer;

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
                    if (pages[cur] != p) return;
                    if (focus != idx) { focus = idx; sounds.Play("move"); }
                    float px = ev.X / scale, py = ev.Y / scale;
                    bool stepper = row.Kind == RowKind.Choice || row.Kind == RowKind.Number;
                    if (stepper && pill.Contains(px, py) && px < pill.Left + pill.Width / 2) ChangeFocused(-1);
                    else if (row.Kind != RowKind.Info) ActivateFocused();
                    Invalidate();
                },
            });
        }

        void SelectPage(int idx)
        {
            idx = Math.Max(0, Math.Min(pages.Count - 1, idx));
            if (idx == cur) return;
            cur = idx;
            focus = 0;
            hits.Clear();
            sounds.Play("page");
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
            keyboardFocus = true;
            Invalidate();
            switch (keyData)
            {
                case Keys.Home: SelectPage(0); return true;
                case Keys.F1: SelectPage(5); return true;
                case Keys.F5: SaveAndApply(); return true;
                case Keys.Control | Keys.Enter: PlayNow(); return true;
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
            if (h == null)
            {
                if (e.Y < 41 * scale) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
                return;
            }
            keyboardFocus = false;
            if (h.OnPoint != null) h.OnPoint(e);
            else if (h.OnClick != null) h.OnClick();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = HitAt(e.Location);
            var next = h == null || !h.Hand ? RectangleF.Empty : h.R;
            if (next != hovered) { hovered=next; Invalidate(); }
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
            keyboardFocus = true;
            MoveFocus(e.Delta > 0 ? -1 : 1);
        }

        // ------------------------------------------------------------------ controller

        void OnPadTick(object sender, EventArgs e)
        {
            if (starting) return;
            if (statusMessage != null && DateTime.UtcNow >= statusUntil)
            {
                statusMessage = null;
                Invalidate();
            }

            var s = pads.Poll();
            if (pads.Kind != activePadKind)
            {
                activePadKind = pads.Kind;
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

            if (pressed != 0 || moveX || moveY) { keyboardFocus = true; Invalidate(); }
            if ((pressed & Pads.LB) != 0) SelectPage(cur - 1);
            if ((pressed & Pads.RB) != 0) SelectPage(cur + 1);
            if ((pressed & Pads.Y) != 0) SaveAndApply();
            if ((pressed & Pads.B) != 0) { CloseWithSound(); return; }
            if ((pressed & Pads.Start) != 0) { PlayNow(); return; }
            if (moveY) MoveFocus(ay);
            if (moveX) ChangeFocused(ax);
            if ((pressed & Pads.A) != 0) ActivateFocused();
        }


        // ------------------------------------------------------------------ actions

        void ShowStatus(string msg)
        {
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
            if (!settings.UpdateCheck || Opacity == 0) return;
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
                updateText = T.Get("i_upd_downloading");
                Invalidate();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        var setup = Updater.Download(info);
                        RunOnUi(() =>
                        {
                            try
                            {
                                Updater.StartSetup(setup, gameDir, settings.UiLanguage);
                                Close();
                            }
                            catch (Exception ex)
                            {
                                updateBusy = false;
                                updateText = T.Get("btn_install_upd", info.Version);
                                Invalidate();
                                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        RunOnUi(() =>
                        {
                            updateBusy = false;
                            updateText = T.Get("btn_install_upd", info.Version);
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
            updateText = T.Get("i_upd_checking");
            Invalidate();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var info = Updater.Check();
                    RunOnUi(() =>
                    {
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

        public string Bench(float s, bool cached)
        {
            renderScale = s;
            using (var b = new Bitmap((int)(W*s), (int)(H*s)))
            using (var g = Graphics.FromImage(b))
            {
                g.ScaleTransform(s,s);
                var sw = Stopwatch.StartNew();
                for (int i=0; i<pages.Count; ++i)
                {
                    if (!cached) ClearBackdrop();
                    cur=i;
                    Render(g);
                }
                return string.Format("Scale {0}, cached {1}: {2:F2} ms/page",s,cached,sw.Elapsed.TotalMilliseconds/pages.Count);
            }
        }

        public float SnapshotScale = 1f;

        /// <summary>Renders every page as PNG (window content only, no Windows frame) in controller view.</summary>
        public void Snapshot(string folder)
        {
            renderScale = SnapshotScale;
            Directory.CreateDirectory(folder);
            sounds.Enabled = false;
            padTimer.Stop();
            activePadKind = PadKind.None;
            updateChecked = true;
            updateText = T.Get("i_upd_latest");
            for (int i = 0; i < pages.Count; i++)
            {
                cur = i;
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
                pads.Dispose();
                sounds.Dispose();
                tip.Dispose();
                if (labsLogo != null) labsLogo.Dispose();
                ClearBackdrop();
                if (backBuffer != null) backBuffer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
