using System;
using System.Collections.Generic;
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
        internal const string Accent = "#A882FF", Blue = "#69B5FF";
        internal const string Rose = "#FF92BB", Apricot = "#FFAD68", Mint = "#62D9B9", Sky = "#72CDFF";
        internal const string Ink = "#281735", Link = "#622598", Soft = "#583C6E", Muted = "#6D5082";
        internal const string Paper = "#FFFCF7", CardPaper = "#FFFFFF", Rail = "#F9F4FF", Rule = "#E6D9ED";
        internal const string Lavender = "#F0E5FF", Hero = "#D4ADFF", Progress = "#7333B8";
        internal const string Sidebar = "#EEE0FF", SideKey = "#F4EBFF", SideEdge = "#DECAF2";
        internal const string SideIcon = "#573276", SideShadow = "#D7BEEB", SideLabel = "#DCC1FF";
        internal const string SideRule = "#C7A4E5", SideBadge = "#E3CEFC";
        internal const string TaskGreen = "#B7E875", TaskGreenInk = "#315326";
        static readonly Uri Assets = new Uri("pack://application:,,,/CKYTODO;component/");
        internal static readonly string FontDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CKYTODO", "Fonts");
        static readonly string LocalFont = Path.Combine(FontDirectory, "LemiPixel.ttf");
        // Never put a partial pixel face in the Traditional Chinese fallback chain.
        internal static readonly FontFamily TraditionalFont = new FontFamily(
            "Microsoft JhengHei UI, Microsoft JhengHei, Noto Sans CJK TC, Noto Sans TC, Microsoft YaHei UI, Segoe UI Symbol");
        static readonly string Fallback = LoadFallback();
        static readonly FontFamily DefaultFont = new FontFamily(Assets, "./fonts/#Space Grotesk, " + Fallback);
        static readonly FontFamily DefaultMono = new FontFamily(Assets, "./fonts/#Space Mono, ./fonts/#Space Grotesk, " + Fallback);
        static readonly FontFamily Pixel = new FontFamily(Fallback);
        internal static FontFamily Font { get { return UiLang.Traditional ? TraditionalFont : DefaultFont; } }
        internal static FontFamily Mono { get { return UiLang.Traditional ? TraditionalFont : DefaultMono; } }
        internal static FontFamily Digits { get { return UiLang.Code == "zh" ? Pixel : Mono; } }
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
        static readonly BitmapSource AppIcon = LoadIcon();
        static readonly Dictionary<string, BitmapSource> Marks = new Dictionary<string, BitmapSource>();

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

        static BitmapSource LoadIcon()
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(Assets, "brand/icon.png");
            image.EndInit();
            image.Freeze();
            return image;
        }

        static BitmapSource ThemedMark(Personalization.Swatch theme)
        {
            if (theme.Key == "lilac") return AppIcon;
            BitmapSource mark;
            if (Marks.TryGetValue(theme.Key, out mark)) return mark;

            // The mark's violet cover and dark outline follow the theme. Preserve the
            // cream pages, lime bookmark and original transparency at the pixel edges.
            var source = new FormatConvertedBitmap(AppIcon, PixelFormats.Bgra32, null, 0);
            int stride = source.PixelWidth * 4;
            var pixels = new byte[stride * source.PixelHeight];
            source.CopyPixels(pixels, stride, 0);
            Color cover = (Color)ColorConverter.ConvertFromString(theme.Accent);
            Color outline = (Color)ColorConverter.ConvertFromString(theme.Ink);
            for (int i = 0; i < pixels.Length; i += 4) {
                if (pixels[i + 3] == 0 || pixels[i] <= pixels[i + 1]) continue;
                Color color = pixels[i] > 140 ? cover : outline;
                pixels[i] = color.B; pixels[i + 1] = color.G; pixels[i + 2] = color.R;
            }
            mark = BitmapSource.Create(source.PixelWidth, source.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            mark.Freeze();
            Marks.Add(theme.Key, mark);
            return mark;
        }

        internal static FrameworkElement Mark(double size)
        {
            var image = new Image { Source = ThemedMark(Personalization.Current), Width = size, Height = size, Stretch = Stretch.Uniform,
                SnapsToDevicePixels = true, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }
    }
}
