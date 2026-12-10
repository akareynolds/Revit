using System;
using System.IO;
using System.Reflection;
using Autodesk.Revit.UI;

namespace OpeningXLines
{
    /// <summary>
    /// Adds the Opening X Lines button to the SG Structural ribbon tab (Annotation panel).
    /// The tab is shared with the other SmithGroup structural add-ins; see Shared/StructuralRibbon.cs.
    /// </summary>
    public class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                RibbonPanel panel = SmithGroup.Structural.StructuralRibbon.GetPanel(application, "Annotation", "Opening X Lines");

                var button = new PushButtonData(
                    "OpeningXLines",
                    "Opening\nX Lines",
                    Assembly.GetExecutingAssembly().Location,
                    typeof(DrawOpeningXCommand).FullName)
                {
                    ToolTip = "Draws diagonal detail lines (an X) across openings in structural floors in plan views.",
                    LongDescription =
                        "Finds the openings in the structural floors shown in the chosen plan views " +
                        "(sketch holes, shaft openings and floor openings) and draws two diagonal detail " +
                        "lines across each one using the selected line style. Openings that already have " +
                        "matching X lines are skipped, so the tool can be re-run."
                };
                SmithGroup.Structural.StructuralRibbon.SetIcon(button, "OX", System.Windows.Media.Color.FromRgb(0x27, 0xAE, 0x60));
                panel.AddItem(button);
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
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpeningXLines");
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
