using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace BallanceHD
{
    /// <summary>
    /// The HD icon, close to the game's own artwork: a ball rendered as a lit sphere with the game's ball texture
    /// against one of its cloud skies, the "Ballance" lettering in light thin capitals-and-lowercase like the title
    /// screen, and a small superscript "HD". Built by the setup at install time from the player's own game
    /// (Textures\Ball_*.bmp, Textures\sky\Sky_*_Front.bmp), so no game artwork is part of this project; the
    /// lettering is drawn here. Below <see cref="TextFrom"/> px the icon shows the ball alone.
    /// </summary>
    static class IconArt
    {
        public const int TextFrom = 96;
        public const string IconFile = "ballance-hd.ico";
        public const string Ball = "Ball_Wood.bmp", Sky = "Sky_L_Front.bmp";   // chosen by the user (draft D)
        static readonly int[] Sizes = { 16, 24, 32, 48, 64, 96, 128, 256 };

        /// <summary>Writes the .ico from the game's textures. False if they are missing.</summary>
        public static bool CreateFromGame(string gameDir, string icoPath)
        {
            return CreateFromGame(gameDir, icoPath, Ball, Sky);
        }

        public static bool CreateFromGame(string gameDir, string icoPath, string ball, string sky)
        {
            var ballPath = Path.Combine(gameDir, @"Textures\" + ball);
            var skyPath = Path.Combine(gameDir, @"Textures\sky\" + sky);
            if (!File.Exists(ballPath) || !File.Exists(skyPath)) return false;
            using (var tex = new Bitmap(ballPath))
            using (var bg = new Bitmap(skyPath))
            {
                const int n = 768;
                using (var logo = Compose(tex, bg, n, true))
                using (var alone = Compose(tex, bg, n, false))
                {
                    var frames = new Bitmap[Sizes.Length];
                    try
                    {
                        for (int i = 0; i < Sizes.Length; i++)
                            frames[i] = Scale(Sizes[i] >= TextFrom ? logo : alone, Sizes[i]);
                        Directory.CreateDirectory(Path.GetDirectoryName(icoPath));
                        WriteIco(icoPath, frames);
                    }
                    finally
                    {
                        foreach (var f in frames) if (f != null) f.Dispose();
                    }
                }
            }
            return true;
        }

        /// <summary>n × n: with text the ball is large and cut by the bottom edge under the lettering, alone it is centred.</summary>
        public static Bitmap Compose(Bitmap ballTex, Bitmap sky, int n, bool withText)
        {
            var bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // sky: the lower half of the texture, where the clouds are
                g.DrawImage(sky, new Rectangle(0, 0, n, n), 0, sky.Height * 0.30f, sky.Width, sky.Height * 0.70f, GraphicsUnit.Pixel);
                using (var shade = new LinearGradientBrush(new Point(0, -1), new Point(0, n + 1), Color.FromArgb(90, 0, 10, 30), Color.FromArgb(0, 0, 10, 30)))
                    g.FillRectangle(shade, 0, 0, n, n);
                float d = withText ? n * 0.78f : n * 0.90f;
                float cx = n / 2f, cy = withText ? n * 0.36f + d / 2f : n / 2f;
                // soft shadow under the ball
                using (var sh = new GraphicsPath())
                {
                    sh.AddEllipse(cx - d * 0.52f, cy - d * 0.46f, d * 1.04f, d * 1.04f);
                    using (var pg = new PathGradientBrush(sh) { CenterColor = Color.FromArgb(120, 0, 0, 0), SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) } })
                        g.FillPath(pg, sh);
                }
                using (var ball = Sphere(ballTex, (int)Math.Round(d)))
                    g.DrawImage(ball, cx - d / 2f, cy - d / 2f, d, d);
                if (withText) DrawLogo(g, n);
            }
            return bmp;
        }

        /// <summary>The ball as a lit sphere: texture wrapped around it, light from the upper left, a glossy highlight.</summary>
        static Bitmap Sphere(Bitmap tex, int size)
        {
            const int ss = 3;   // supersampling for a clean rim
            int big = size * ss;
            var tw = tex.Width; var th = tex.Height;
            var src = tex.LockBits(new Rectangle(0, 0, tw, th), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var texPx = new int[tw * th];
            System.Runtime.InteropServices.Marshal.Copy(src.Scan0, texPx, 0, texPx.Length);
            tex.UnlockBits(src);
            var outPx = new int[size * size];
            double lx = -0.45, ly = -0.62, lz = 0.64, ll = Math.Sqrt(lx * lx + ly * ly + lz * lz);
            lx /= ll; ly /= ll; lz /= ll;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    double ar = 0, ag = 0, ab = 0, aa = 0;
                    for (int sy = 0; sy < ss; sy++)
                        for (int sx = 0; sx < ss; sx++)
                        {
                            double nx = ((x * ss + sx + 0.5) / big) * 2 - 1, ny = ((y * ss + sy + 0.5) / big) * 2 - 1;
                            double r2 = nx * nx + ny * ny;
                            if (r2 > 1) continue;
                            double nz = Math.Sqrt(1 - r2);
                            // texture: longitude / latitude, turned a little so the seams do not face the viewer
                            double lon = Math.Atan2(nx, nz) + 0.35, lat = Math.Asin(ny);
                            double u = (lon / Math.PI + 1) * 0.5 * 2, v = lat / Math.PI + 0.5;
                            int tx = ((int)(u * tw) % tw + tw) % tw, ty = Math.Min(th - 1, Math.Max(0, (int)(v * th)));
                            int c = texPx[ty * tw + tx];
                            double dif = Math.Max(0, nx * lx + ny * ly + nz * lz);
                            double light = 0.16 + 1.0 * dif;
                            double hz = 2 * dif * nz - lz;   // reflection towards the viewer
                            double spec = Math.Pow(Math.Max(0, hz), 28) * 0.55;
                            double rim = Math.Pow(1 - nz, 3) * 0.12;   // a little sky light on the rim
                            ar += Math.Min(255, ((c >> 16) & 255) * light + 255 * spec + 120 * rim);
                            ag += Math.Min(255, ((c >> 8) & 255) * light + 255 * spec + 160 * rim);
                            ab += Math.Min(255, (c & 255) * light + 255 * spec + 220 * rim);
                            aa += 255;
                        }
                    int k = ss * ss;
                    if (aa == 0) continue;
                    double a = aa / k;
                    int ri = (int)(ar / (aa / 255)), gi = (int)(ag / (aa / 255)), bi = (int)(ab / (aa / 255));
                    outPx[y * size + x] = ((int)a << 24) | (ri << 16) | (gi << 8) | bi;
                }
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            var dst = bmp.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            System.Runtime.InteropServices.Marshal.Copy(outPx, 0, dst.Scan0, outPx.Length);
            bmp.UnlockBits(dst);
            return bmp;
        }

        /// <summary>"Ballance" in light thin letters across the top, a small superscript "HD".</summary>
        public static void DrawLogo(Graphics g, int n)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            FontFamily fam;
            try { fam = new FontFamily("Segoe UI Light"); }
            catch (ArgumentException) { fam = new FontFamily("Segoe UI"); }
            using (fam)
            using (var title = Line(fam, "Ballance", 100f, 1f, false))
            using (var hd = Line(new FontFamily("Segoe UI"), "HD", 100f, 2f, true))
            {
                float margin = n * 0.04f, usable = n - 2 * margin;
                var bt = title.GetBounds(); var bh = hd.GetBounds();
                float hdScale = 0.36f, hdGap = 0.05f * bt.Height;
                float k = usable / (bt.Width + hdGap + bh.Width * hdScale);
                Fit(title, k, margin - bt.X * k, n * 0.05f - bt.Y * k);
                bt = title.GetBounds();
                Fit(hd, k * hdScale, 0, 0);
                bh = hd.GetBounds();
                Fit(hd, 1, bt.Right + hdGap * k - bh.X, bt.Top - bh.Y);
                foreach (var p in new[] { title, hd }) Shadow(g, p, n);
                using (var br = new LinearGradientBrush(new PointF(0, bt.Top - 1), new PointF(0, bt.Bottom + 1), Color.White, Color.FromArgb(226, 232, 240)))
                    g.FillPath(br, title);
                var r = hd.GetBounds();
                using (var br = new LinearGradientBrush(new PointF(0, r.Top - 1), new PointF(0, r.Bottom + 1), Color.FromArgb(255, 236, 206), Color.FromArgb(255, 186, 110)))
                    g.FillPath(br, hd);
            }
        }

        static GraphicsPath Line(FontFamily fam, string text, float em, float tracking, bool bold)
        {
            var path = new GraphicsPath();
            float x = 0;
            using (var fmt = StringFormat.GenericTypographic)
                foreach (char ch in text)
                {
                    using (var gp = new GraphicsPath())
                    {
                        gp.AddString(ch.ToString(), fam, (int)(bold ? FontStyle.Bold : FontStyle.Regular), em, new PointF(0, 0), fmt);
                        var b = gp.GetBounds();
                        using (var m = new Matrix(1, 0, 0, 1, x - b.X, 0)) gp.Transform(m);
                        path.AddPath(gp, false);
                        x += b.Width + tracking + em * 0.04f;
                    }
                }
            return path;
        }

        static void Fit(GraphicsPath p, float k, float dx, float dy)
        {
            using (var m = new Matrix(k, 0, 0, k, dx, dy)) p.Transform(m);
        }

        static void Shadow(Graphics g, GraphicsPath p, int n)
        {
            using (var sp = (GraphicsPath)p.Clone())
            {
                using (var m = new Matrix(1, 0, 0, 1, n * 0.004f, n * 0.006f)) sp.Transform(m);
                for (int i = 5; i >= 1; i--)
                    using (var pen = new Pen(Color.FromArgb(30, 0, 10, 30), n * 0.007f * i) { LineJoin = LineJoin.Round })
                        g.DrawPath(pen, sp);
                using (var br = new SolidBrush(Color.FromArgb(110, 0, 10, 30))) g.FillPath(br, sp);
            }
        }

        public static Bitmap Scale(Bitmap src, int size)
        {
            var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dst))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(src, new Rectangle(0, 0, size, size), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                }
            }
            return dst;
        }

        /// <summary>ICO with 32-bit BMP entries, 256 px as PNG (as Windows expects).</summary>
        public static void WriteIco(string path, Bitmap[] imgs)
        {
            var blobs = new byte[imgs.Length][];
            for (int i = 0; i < imgs.Length; i++)
                blobs[i] = imgs[i].Width >= 256 ? Png(imgs[i]) : Dib(imgs[i]);
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, true))
                {
                    w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)imgs.Length);
                    int off = 6 + 16 * imgs.Length;
                    for (int i = 0; i < imgs.Length; i++)
                    {
                        int s = imgs[i].Width;
                        w.Write((byte)(s >= 256 ? 0 : s)); w.Write((byte)(s >= 256 ? 0 : s));
                        w.Write((byte)0); w.Write((byte)0);
                        w.Write((ushort)1); w.Write((ushort)32);
                        w.Write(blobs[i].Length); w.Write(off);
                        off += blobs[i].Length;
                    }
                    foreach (var b in blobs) w.Write(b);
                }
                File.WriteAllBytes(path, ms.ToArray());
            }
        }

        static byte[] Png(Bitmap b) { using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); } }

        static byte[] Dib(Bitmap b)
        {
            int s = b.Width;
            int maskRow = ((s + 31) / 32) * 4;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(40); w.Write(s); w.Write(s * 2); w.Write((ushort)1); w.Write((ushort)32);
                w.Write(0); w.Write(s * s * 4 + maskRow * s); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
                for (int y = s - 1; y >= 0; y--)
                    for (int x = 0; x < s; x++)
                    {
                        var c = b.GetPixel(x, y);
                        w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A);
                    }
                for (int y = s - 1; y >= 0; y--)
                {
                    var row = new byte[maskRow];
                    for (int x = 0; x < s; x++)
                        if (b.GetPixel(x, y).A == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
                    w.Write(row);
                }
                return ms.ToArray();
            }
        }
    }
}
