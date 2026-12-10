using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace SmithGroup.Structural
{
    /// <summary>
    /// Shared by all SmithGroup structural add-ins (linked into each project).
    /// Puts every button on one ribbon tab, "SG Structural", so the custom tools sit together.
    ///
    /// Each add-in is a separate DLL and Revit loads them in any order, so every step tolerates
    /// another add-in having done it first: the tab is created by whichever loads first, and a
    /// shared panel is reused when Revit lets us see it, otherwise the add-in gets its own panel.
    /// </summary>
    internal static class StructuralRibbon
    {
        public const string TabName = "SG Structural";

        /// <summary>Returns a panel on the SG Structural tab, creating the tab and panel as needed.</summary>
        /// <param name="panelName">Shared panel name, e.g. "Beam Data".</param>
        /// <param name="fallbackPanelName">Unique panel name used if the shared panel can't be reused.</param>
        public static RibbonPanel GetPanel(UIControlledApplication app, string panelName, string fallbackPanelName)
        {
            try { app.CreateRibbonTab(TabName); }
            catch { /* the tab already exists: another SG add-in created it */ }

            RibbonPanel existing = Find(app, panelName);
            if (existing != null) return existing;

            try { return app.CreateRibbonPanel(TabName, panelName); }
            catch { /* another add-in owns a panel with this name that we can't see */ }

            existing = Find(app, fallbackPanelName);
            if (existing != null) return existing;

            try { return app.CreateRibbonPanel(TabName, fallbackPanelName); }
            catch { return app.CreateRibbonPanel(fallbackPanelName); } // last resort: Add-Ins tab
        }

        private static RibbonPanel Find(UIControlledApplication app, string name)
        {
            try
            {
                return app.GetRibbonPanels(TabName)
                    .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Adds a large and small text icon (e.g. "ST") to a button. Never throws.</summary>
        public static void SetIcon(ButtonData data, string letters, Color color)
        {
            try
            {
                data.LargeImage = MakeIcon(letters, color, 32);
                data.Image = MakeIcon(letters, color, 16);
            }
            catch
            {
                // An icon is cosmetic; the button works without one.
            }
        }

        private static BitmapSource MakeIcon(string letters, Color color, int size)
        {
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                double r = size * 0.18;
                dc.DrawRoundedRectangle(new SolidColorBrush(color), null, new Rect(0, 0, size, size), r, r);

                double fontSize = size * (letters.Length > 2 ? 0.36 : 0.46);
                var text = new FormattedText(
                    letters,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    fontSize,
                    Brushes.White,
                    1.0);
                dc.DrawText(text, new Point((size - text.Width) / 2, (size - text.Height) / 2));
            }

            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            return bmp;
        }
    }
}
