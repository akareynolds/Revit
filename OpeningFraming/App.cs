using System;
using System.IO;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace OpeningFraming
{
    /// <summary>Adds the Opening Framing button to the SG Structural ribbon tab (Framing panel).</summary>
    public class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                RibbonPanel panel = SmithGroup.Structural.StructuralRibbon.GetPanel(application, "Framing", "Opening Framing");
                var button = new PushButtonData(
                    "OpeningFraming",
                    "Opening\nFraming",
                    Assembly.GetExecutingAssembly().Location,
                    typeof(Command).FullName)
                {
                    ToolTip = "Adds beams (e.g. W12X26) around floor openings where the nearest beam is more than a set distance from the opening edge.",
                    LongDescription =
                        "For each opening in the structural floors in the current plan view, checks each side for a parallel beam " +
                        "within the trigger distance (default 2'-0\"). Where there isn't one, adds a beam at the offset from the " +
                        "opening edge (default 6\"), spanning between the nearest supporting beams. Headers between existing beams " +
                        "go in first; trimmers then frame into them. Everything is previewed before any beam is placed."
                };
                SmithGroup.Structural.StructuralRibbon.SetIcon(button, "OF", System.Windows.Media.Color.FromRgb(0xD3, 0x54, 0x00));
                panel.AddItem(button);
            }
            catch (Exception ex)
            {
                try
                {
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpeningFraming");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "log.txt"), DateTime.Now.ToString("s") + "  Ribbon setup failed: " + ex + Environment.NewLine);
                }
                catch
                {
                    // logging must never break Revit startup
                }
            }
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
    }

    [Transaction(TransactionMode.Manual)]
    public class Command : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null || uidoc.Document.IsFamilyDocument)
            {
                message = "Open a project model and a plan view before running Opening Framing.";
                return Result.Failed;
            }
            if (!(uidoc.ActiveView is ViewPlan plan) || plan.GenLevel == null)
            {
                TaskDialog.Show("Opening Framing", "Open a structural or floor plan view first. The tool frames the openings in the floors shown in that view.");
                return Result.Cancelled;
            }

            var window = new FramingWindow(uidoc, plan);
            new System.Windows.Interop.WindowInteropHelper(window).Owner = commandData.Application.MainWindowHandle;
            window.ShowDialog();
            return Result.Succeeded;
        }
    }
}
