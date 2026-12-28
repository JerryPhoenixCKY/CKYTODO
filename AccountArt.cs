using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dayfold
{
    internal static class AccountArt
    {
        internal const int Count = 24, PageSize = 6;
        const int Side = 24;

        sealed class Catalog
        {
            public Dictionary<string, string> palette { get; set; }
            public Portrait[] items { get; set; }
        }

        sealed class Portrait
        {
            public string[] name { get; set; }
            public string[] pixels { get; set; }
            public BitmapSource Art;
        }

        // Load the same static data as macOS. Never evaluate JavaScript.
        static Portrait[] Load()
        {
            const string prefix = "window.CKAvatars = ";
            using (var input = new StreamReader(typeof(AccountArt).Assembly.GetManifestResourceStream("avatar-art.js"))) {
                var text = input.ReadToEnd().Trim();
                if (!text.StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidDataException();
                var catalog = new JavaScriptSerializer().Deserialize<Catalog>(text.Substring(prefix.Length).TrimEnd(';'));
                var colors = catalog.palette.ToDictionary(k => k.Key.Single(), k => (Color)ColorConverter.ConvertFromString(k.Value));
                if (catalog.items.Length != Count) throw new InvalidDataException();
                foreach (var item in catalog.items) {
                    var pixels = new byte[Side * Side * 4];
                    int i = 0;
                    foreach (var row in item.pixels) {
                        foreach (var key in row) {
                            var color = colors[key];
                            pixels[i++] = color.B;
                            pixels[i++] = color.G;
                            pixels[i++] = color.R;
                            pixels[i++] = 255;
                        }
                    }
                    item.Art = BitmapSource.Create(Side, Side, 96, 96, PixelFormats.Bgra32, null, pixels, Side * 4);
                    item.Art.Freeze();
                }
                return catalog.items;
            }
        }

        static readonly Lazy<Portrait[]> Gallery = new Lazy<Portrait[]>(Load);
        internal static bool Valid(int id) { return id >= 0 && id < Count; }
        internal static string Name(int id) { return Gallery.Value[id].name[UiLang.En ? 2 : UiLang.Traditional ? 1 : 0]; }
        internal static BitmapSource Bitmap(int id) { return Gallery.Value[Valid(id) ? id : 0].Art; }

        internal static Image Image(int id, int size)
        {
            var image = new Image { Width = size, Height = size, Source = Bitmap(id), IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            return image;
        }
    }
}
