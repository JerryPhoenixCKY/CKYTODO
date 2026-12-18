using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace Dayfold
{
    internal static class DesktopChrome
    {
        const int CaptionColor = 35, CaptionTextColor = 36;
        static event Action TrayThemeChanged;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);

        internal static void StyleWindowCaptions()
        {
            if (Environment.OSVersion.Version.Build < 22000) return;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler(delegate(object sender, RoutedEventArgs args) {
                    if (args.OriginalSource == sender) StyleCaption((Window)sender);
                }));
        }

        static void StyleCaption(Window window)
        {
            if (SystemParameters.HighContrast) return;
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            int background = ColorTranslator.ToWin32(ColorTranslator.FromHtml(Personalization.Current.Sidebar));
            int foreground = ColorTranslator.ToWin32(ColorTranslator.FromHtml(Personalization.Current.Ink));
            DwmSetWindowAttribute(handle, CaptionColor, ref background, sizeof(int));
            DwmSetWindowAttribute(handle, CaptionTextColor, ref foreground, sizeof(int));
        }

        internal static void ApplyTheme()
        {
            var app = Application.Current;
            if (app == null || !app.CheckAccess()) return;
            ButtonChrome.ApplyTheme(app.Resources);
            var update = TrayThemeChanged;
            if (update != null) update();
            if (Environment.OSVersion.Version.Build >= 22000)
                foreach (Window window in app.Windows) StyleCaption(window);
        }

        internal static Forms.ContextMenuStrip TrayMenu()
        {
            var menu = new Forms.ContextMenuStrip();
            if (SystemParameters.HighContrast) return menu;
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = true;
            Action update = delegate {
                if (menu.IsDisposed || SystemParameters.HighContrast) return;
                var colors = new TrayColors();
                menu.BackColor = colors.Paper;
                menu.ForeColor = colors.Ink;
                menu.Renderer = new Forms.ToolStripProfessionalRenderer(colors) { RoundedEdges = false };
            };
            update();
            TrayThemeChanged += update;
            menu.Disposed += delegate { TrayThemeChanged -= update; };
            return menu;
        }

        sealed class TrayColors : Forms.ProfessionalColorTable
        {
            internal readonly Color Paper = ColorTranslator.FromHtml(Personalization.Current.Paper);
            internal readonly Color Ink = ColorTranslator.FromHtml(Personalization.Current.Ink);
            readonly Color Lavender = ColorTranslator.FromHtml(Personalization.Current.Lavender);
            readonly Color Rule = ColorTranslator.FromHtml(Personalization.Current.Rule);
            readonly Color Accent = ColorTranslator.FromHtml(Personalization.Current.Accent);
            public override Color ToolStripDropDownBackground { get { return Paper; } }
            public override Color MenuBorder { get { return Rule; } }
            public override Color MenuItemBorder { get { return Rule; } }
            public override Color MenuItemSelected { get { return Accent; } }
            public override Color MenuItemSelectedGradientBegin { get { return Accent; } }
            public override Color MenuItemSelectedGradientEnd { get { return Accent; } }
            public override Color ImageMarginGradientBegin { get { return Paper; } }
            public override Color ImageMarginGradientMiddle { get { return Paper; } }
            public override Color ImageMarginGradientEnd { get { return Paper; } }
            public override Color CheckBackground { get { return Lavender; } }
            public override Color CheckSelectedBackground { get { return Accent; } }
            public override Color SeparatorDark { get { return Rule; } }
            public override Color SeparatorLight { get { return Paper; } }
        }
    }
}
