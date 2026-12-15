using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dayfold
{
    internal static class Brand
    {
        internal const string Accent = "#A882FF";
        internal const string Ink = "#301A48", Link = "#662999", Paper = "#FCF9FF";
        // Keep the original plum hue (270°) when adjusting sidebar brightness.
        internal const string Sidebar = "#663399", SideKey = "#7841AF", SideEdge = "#B17BE7";
        static readonly Uri Assets = new Uri("pack://application:,,,/CKYTODO;component/");
        internal static readonly string FontDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CKYTODO", "Fonts");
        static readonly string LocalFont = Path.Combine(FontDirectory, "LemiPixel.ttf");
        // Pack the Latin faces with the executable. A mixed-language line can
        // then fall back glyph by glyph to the user's optional Chinese font.
        static readonly string Fallback = LoadFallback();
        internal static readonly FontFamily Font = new FontFamily(Assets, "./fonts/#Space Grotesk, " + Fallback);
        internal static readonly FontFamily Mono = new FontFamily(Assets, "./fonts/#Space Mono, ./fonts/#Space Grotesk, " + Fallback);
        static readonly FontFamily Pixel = new FontFamily(Fallback);
        internal static FontFamily Digits { get { return UiLang.En ? Mono : Pixel; } }
        // Grotesk includes a real medium face. Space Mono ships in two
        // weights, so use its bold face for small English labels and times.
        internal static readonly FontWeight BodyWeight = FontWeights.Medium;
        internal static FontWeight MonoWeight { get { return UiLang.En ? FontWeights.Bold : FontWeights.Normal; } }
        // User-defined list names and tags may be in English in either UI.
        internal static bool HasEnglish(string value)
        {
            if (value != null)
                foreach (char c in value)
                    if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) return true;
            return false;
        }
        static readonly ImageSource AppIcon = LoadIcon();

        static string LoadFallback()
        {
            const string system = "LemiXiangSuTi, Microsoft YaHei UI, Segoe UI Symbol";
            try {
                if (File.Exists(LocalFont)) {
                    var directory = new Uri(FontDirectory + Path.DirectorySeparatorChar);
                    return directory.AbsoluteUri.Replace(",", "%2C") + "#LemiXiangSuTi, " + system;
                }
            } catch (Exception error) { Diagnostics.Record("font-load", error); }
            return system;
        }

        internal static void ImportFont(string filename)
        {
            var info = new FileInfo(filename);
            if (!info.Exists || info.Length == 0 || info.Length > 16 * 1024 * 1024)
                throw new InvalidDataException(UiLang.Pick("请选择有效的乐米像素体 TTF 文件（最大 16 MB）。", "Choose a valid Lemi Pixel TTF file up to 16 MB."));
            var face = new GlyphTypeface(new Uri(info.FullName));
            if (!face.FamilyNames.Values.Any(name => name == "LemiXiangSuTi" || name == "乐米像素体"))
                throw new InvalidDataException(UiLang.Pick("所选字体的名称与乐米像素体不符。", "The selected font is not Lemi Pixel."));
            if (String.Equals(info.FullName, LocalFont, StringComparison.OrdinalIgnoreCase)) return;
            Directory.CreateDirectory(FontDirectory);
            string staged = Path.Combine(FontDirectory, Guid.NewGuid().ToString("N") + ".tmp");
            try {
                File.Copy(info.FullName, staged);
                if (File.Exists(LocalFont)) File.Replace(staged, LocalFont, null);
                else File.Move(staged, LocalFont);
            } finally { if (File.Exists(staged)) File.Delete(staged); }
        }

        static ImageSource LoadIcon()
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(Assets, "brand/icon.png");
            image.EndInit();
            image.Freeze();
            return image;
        }

        internal static FrameworkElement Mark(double size)
        {
            var image = new Image { Source = AppIcon, Width = size, Height = size, Stretch = Stretch.Uniform,
                SnapsToDevicePixels = true, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }
    }
}
