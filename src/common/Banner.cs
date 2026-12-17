using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace BallanceHD
{
    /// <summary>The picture on the Start blade: taken at run time from the player's own game (the package carries no game artwork).</summary>
    static class Banner
    {
        /// <summary>The scene from Bin\splash.bmp of the installed game, without the lettering; null if none.</summary>
        public static Bitmap Load(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir))
                    return null;
                var path = Path.Combine(dir, @"Bin\splash.bmp");
                if (!File.Exists(path))
                    return null;
                using (var img = Image.FromFile(path))
                {
                    // the lower part shows the scene; the upper part carries the "Ballance" lettering
                    // (and the version number in the bottom right corner is cut off as well)
                    int top = img.Height * 30 / 100, bottom = img.Height * 88 / 100, right = img.Width * 93 / 100;
                    var bmp = new Bitmap(right, bottom - top);
                    using (var g = Graphics.FromImage(bmp))
                        g.DrawImage(img, new Rectangle(0, 0, bmp.Width, bmp.Height), new Rectangle(0, top, right, bottom - top), GraphicsUnit.Pixel);
                    return bmp;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// The player's own game picture prepared for a blade: scaled to cover w x h (pixels) and faded out with a soft
        /// elliptical edge, so it melts into the blade colour. Built once; drawn with DrawImage into the unscaled area.
        /// </summary>
        public static Bitmap FadedPhoto(Image photo, int w, int h)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            bmp.SetResolution(96, 96);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float k = Math.Max(w / (float)photo.Width, h / (float)photo.Height);
                float sw = w / k, sh = h / k;
                var src = new RectangleF((photo.Width - sw) * 0.8f, (photo.Height - sh) * 0.55f, sw, sh);   // Ballance's scene: the ball sits on the right
                g.DrawImage(photo, new RectangleF(0, 0, w, h), src, GraphicsUnit.Pixel);
            }
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[data.Stride];
                float cx = w * 0.62f, cy = h * 0.46f, rx = w * 0.62f, ry = h * 0.60f;
                for (int y = 0; y < h; y++)
                {
                    var ptr = data.Scan0 + y * data.Stride;
                    Marshal.Copy(ptr, row, 0, data.Stride);
                    for (int x = 0; x < w; x++)
                    {
                        float dx = (x - cx) / rx, dy = (y - cy) / ry;
                        float d = (float)Math.Sqrt(dx * dx + dy * dy);
                        float a = d <= 0.35f ? 1f : d >= 1f ? 0f : (1f - d) / 0.65f;
                        row[x * 4 + 3] = (byte)(row[x * 4 + 3] * a * 0.95f);
                    }
                    Marshal.Copy(row, 0, ptr, data.Stride);
                }
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

    }
}
