using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;

namespace BeamSupportCheck
{
    /// <summary>
    /// Adds the Beam Support Check and Clear Beam Colors buttons to the SG Structural ribbon tab (Checks panel).
    /// The tab is shared with the other SmithGroup structural add-ins; see Shared/StructuralRibbon.cs.
    /// </summary>
    public class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                RibbonPanel panel = SmithGroup.Structural.StructuralRibbon.GetPanel(application, "Checks", "Beam Support");

                var button = new PushButtonData(
                    "BeamSupportCheck",
                    "Beam Support\nCheck",
                    Assembly.GetExecutingAssembly().Location,
                    typeof(CheckCommand).FullName)
                {
                    ToolTip = "Checks that beams supporting other beams are deeper, or the same nominal depth. Same-depth framing is flagged for bottom flange coping."
                };
                SmithGroup.Structural.StructuralRibbon.SetIcon(button, "BS", System.Windows.Media.Color.FromRgb(0xC0, 0x39, 0x2B));
                panel.AddItem(button);

                var clear = new PushButtonData(
                    "BeamSupportClearColors",
                    "Clear Beam\nColors",
                    Assembly.GetExecutingAssembly().Location,
                    typeof(ClearColorsCommand).FullName)
                {
                    ToolTip = "Removes the red, orange and blue Beam Support Check colors from the current view or all views. Works after the results window is closed or Revit is restarted."
                };
                SmithGroup.Structural.StructuralRibbon.SetIcon(clear, "CL", System.Windows.Media.Color.FromRgb(0x7F, 0x8C, 0x8D));
                panel.AddItem(clear);
            }
            catch (Exception ex)
            {
                Log("Ribbon setup failed: " + ex);
            }
            return Result.Succeeded;
        }

        private static void Log(string message)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamSupportCheck");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "log.txt"), DateTime.Now.ToString("s") + "  " + message + Environment.NewLine);
            }
            catch
            {
                // logging must never break Revit startup
            }
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
    }
}
