using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lounge
{
    // Box pictures the user chose. They are copied to data\art\<id>-myfront.jpg and -myback.jpg and win over every other source.
    public static class MyArt
    {
        public static List<string> Folders = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
        public static readonly string[] Types = { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".gif", ".tif", ".tiff" };

        static string PathOf(Game g, bool back) { return Library.ArtBase(g) + (back ? "-myback.jpg" : "-myfront.jpg"); }
        public static bool Has(Game g, bool back) { return File.Exists(PathOf(g, back)); }
        public static void Remove(Game g, bool back) { File.Delete(PathOf(g, back)); }

        // The newest pictures in the usual folders, so one can be picked with a controller.
        public static List<FileInfo> Recent(int n)
        {
            return Folders.Where(Directory.Exists).SelectMany(f => { try { return new DirectoryInfo(f).GetFiles(); } catch (Exception) { return new FileInfo[0]; } })
                .Where(f => Types.Contains(f.Extension.ToLowerInvariant()) && f.Length > 3000).OrderByDescending(f => f.LastWriteTime).Take(n).ToList();
        }
        public static BitmapSource Open(string file)
        {
            using (var s = File.OpenRead(file)) return BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        }
        public static void Set(Game g, bool back, BitmapSource p)
        {
            if (p.PixelWidth < 100 || p.PixelHeight < 100) throw new InvalidDataException("That picture is too small.");
            double shape = (double)p.PixelWidth / p.PixelHeight;
            if (back && (shape < .66 || shape > .805))                 // a back is printed as it is, so cut the middle out in the shape of a box
            {
                int w = shape > .71 ? (int)(p.PixelHeight * .71) : p.PixelWidth, h = shape > .71 ? p.PixelHeight : (int)(p.PixelWidth / .71);
                p = new CroppedBitmap(p, new Int32Rect((p.PixelWidth - w) / 2, (p.PixelHeight - h) / 2, w, h));
            }
            if (p.PixelHeight > 1600) { double k = 1600.0 / p.PixelHeight; p = new TransformedBitmap(p, new ScaleTransform(k, k)); }
            var j = new JpegBitmapEncoder { QualityLevel = 92 }; j.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(p, PixelFormats.Bgr24, null, 0)));
            string file = PathOf(g, back), part = file + ".part"; Directory.CreateDirectory(Path.GetDirectoryName(file));
            using (var s = File.Create(part)) j.Save(s); File.Delete(file); File.Move(part, file);
        }
        public static void Apply(Game g)
        {
            if (Has(g, true)) g.Back = PathOf(g, true); if (!Has(g, false)) return;
            try
            {
                using (var s = File.OpenRead(PathOf(g, false))) { var f = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0]; double shape = (double)f.PixelWidth / f.PixelHeight; g.Boxed = shape > .685 && shape < .74; }
                g.Cover = PathOf(g, false);                             // Boxed: the shape of a real box, so no banner is added
            }
            catch (Exception e) { Store.Log("Your cover for " + g.Title + ": " + e.Message); }
        }
    }
}
