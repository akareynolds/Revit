using System;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.UI;

namespace BeamSupportCheck
{
    /// <summary>Adds a "Beam Support Check" button to the Add-Ins tab, next to the other Structural Tools.</summary>
    public class App : IExternalApplication
    {
        private const string PanelName = "Structural Tools";

        public Result OnStartup(UIControlledApplication application)
        {
            RibbonPanel panel = null;
            try
            {
                // Reuse the panel if another add-in (e.g. Stud Counter) already created it
                panel = application.GetRibbonPanels()
                    .FirstOrDefault(p => string.Equals(p.Name, PanelName, StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                // fall through and create our own
            }

            if (panel == null)
                panel = application.CreateRibbonPanel(PanelName);

            var button = new PushButtonData(
                "BeamSupportCheck",
                "Beam Support\nCheck",
                Assembly.GetExecutingAssembly().Location,
                typeof(CheckCommand).FullName)
            {
                ToolTip = "Checks that beams supporting other beams are deeper, or the same nominal depth. Same-depth framing is flagged for bottom flange coping."
            };
            panel.AddItem(button);
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
    }
}
