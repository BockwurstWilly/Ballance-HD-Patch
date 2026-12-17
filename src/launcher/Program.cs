using System;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace BallanceHD
{
    static class Program
    {
        /// <summary>
        /// BallanceHDLauncher.exe [/dir=folder] [/lang=de|en] [/play] [/apply] [/snapshot=folder [/scale=2]] [/sounds=folder] [/bench=file]
        ///   /play       start the game right away with the saved settings
        ///   /apply      write the current settings into the game files and exit (setup, tests)
        ///   /snapshot   render every page to PNG and exit (documentation, tests); /scale=2 checks 200 %
        ///   /sounds     write the menu sounds as WAV files and exit
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            // without this Windows renders at 96 dpi and stretches the bitmap (blurry at 150 / 200 %)
            BladeDpi.Enable();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            foreach (var a in args)
                if (a.StartsWith("/sounds=", StringComparison.OrdinalIgnoreCase))
                {
                    MenuSounds.Export(a.Substring(8).Trim('"'));
                    return 0;
                }

            string explicitDir = null;
            foreach (var a in args)
                if (a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase))
                    explicitDir = a.Substring(5).Trim('"');
            var dir = Game.FindInstallDir(explicitDir);
            if (dir == null)
            {
                MessageBox.Show(T.Get("err_nogame"), "Ballance - HD Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            var settings = HdSettings.Load(dir);
            T.SetLanguage(settings.UiLanguage);
            foreach (var a in args)
                if (a.StartsWith("/lang=", StringComparison.OrdinalIgnoreCase))
                    T.SetLanguage(a.Substring(6));
            bool snapshot = false;
            foreach (var a in args)
                snapshot |= a.StartsWith("/snapshot=", StringComparison.OrdinalIgnoreCase) || a.StartsWith("/bench=", StringComparison.OrdinalIgnoreCase);
            if (!snapshot && !File.Exists(Path.Combine(dir, Game.PluginDll)))
            {
                MessageBox.Show(T.Get("err_notinstalled"), "Ballance - HD Launcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
            foreach (var a in args)
            {
                if (string.Equals(a, "/apply", StringComparison.OrdinalIgnoreCase))
                {
                    settings.Save(dir);
                    settings.Apply(dir);
                    return 0;
                }
            }
            var form = new LauncherForm(dir);
            foreach (var a in args)
            {
                // /play: start right away with the saved settings (direct shortcut for the TV, tests)
                if (string.Equals(a, "/play", StringComparison.OrdinalIgnoreCase))
                {
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;
                    form.Shown += (o, e) => form.BeginInvoke(new Action(form.PlayNow));
                }
                float sc;
                if (a.StartsWith("/scale=", StringComparison.OrdinalIgnoreCase) &&
                    float.TryParse(a.Substring(7), NumberStyles.Float, CultureInfo.InvariantCulture, out sc))
                    form.SnapshotScale = Math.Max(0.5f, Math.Min(4f, sc));
                if (a.StartsWith("/bench=", StringComparison.OrdinalIgnoreCase))
                {
                    // test switch: time per frame while the blades slide, written to the given file
                    var file = a.Substring(7).Trim('"');
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;
                    form.Shown += (o, e) => form.BeginInvoke(new Action(() =>
                    {
                        float s2 = form.SnapshotScale > 1 ? form.SnapshotScale : 2f;
                        File.WriteAllText(file, form.Bench(1f, false) + Environment.NewLine + form.Bench(1f, true) + Environment.NewLine
                            + form.Bench(s2, false) + Environment.NewLine + form.Bench(s2, true) + Environment.NewLine);
                        form.Close();
                    }));
                }
                if (a.StartsWith("/snapshot=", StringComparison.OrdinalIgnoreCase))
                {
                    var folder = a.Substring(10).Trim('"');
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;
                    form.Shown += (o, e) => form.BeginInvoke(new Action(() => form.Snapshot(folder)));
                }
            }
            Application.Run(form);
            return 0;
        }
    }
}
