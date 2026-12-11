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

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);

        internal static void StyleWindowCaptions()
        {
            if (Environment.OSVersion.Version.Build < 22000) return;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler(delegate(object sender, RoutedEventArgs args) {
                    var window = (Window)sender;
                    if (args.OriginalSource != window || SystemParameters.HighContrast) return;
                    var handle = new WindowInteropHelper(window).Handle;
                    if (handle == IntPtr.Zero) return;
                    int background = ColorTranslator.ToWin32(Color.FromArgb(52, 39, 71));
                    int foreground = ColorTranslator.ToWin32(Color.FromArgb(248, 246, 252));
                    DwmSetWindowAttribute(handle, CaptionColor, ref background, sizeof(int));
                    DwmSetWindowAttribute(handle, CaptionTextColor, ref foreground, sizeof(int));
                }));
        }

        internal static Forms.ContextMenuStrip TrayMenu()
        {
            var menu = new Forms.ContextMenuStrip();
            if (SystemParameters.HighContrast) return menu;
            menu.BackColor = TrayColors.Paper;
            menu.ForeColor = TrayColors.Ink;
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = true;
            menu.Renderer = new Forms.ToolStripProfessionalRenderer(new TrayColors()) { RoundedEdges = false };
            return menu;
        }

        sealed class TrayColors : Forms.ProfessionalColorTable
        {
            internal static readonly Color Paper = Color.FromArgb(248, 246, 252);
            internal static readonly Color Ink = Color.FromArgb(48, 37, 62);
            static readonly Color Lavender = Color.FromArgb(238, 230, 252);
            static readonly Color Rule = Color.FromArgb(221, 214, 232);
            public override Color ToolStripDropDownBackground { get { return Paper; } }
            public override Color MenuBorder { get { return Rule; } }
            public override Color MenuItemBorder { get { return Rule; } }
            public override Color MenuItemSelected { get { return Lavender; } }
            public override Color ImageMarginGradientBegin { get { return Paper; } }
            public override Color ImageMarginGradientMiddle { get { return Paper; } }
            public override Color ImageMarginGradientEnd { get { return Paper; } }
            public override Color CheckBackground { get { return Lavender; } }
            public override Color CheckSelectedBackground { get { return Lavender; } }
            public override Color SeparatorDark { get { return Rule; } }
            public override Color SeparatorLight { get { return Paper; } }
        }
    }
}
