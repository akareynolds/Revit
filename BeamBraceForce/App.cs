using System.Linq;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace BeamBraceForce
{
    /// <summary>Adds a "Beam/Brace Force" button to the Add-Ins tab, in the shared Structural Tools panel.</summary>
    public class App : IExternalApplication
    {
        private const string PanelName = "Structural Tools";

        public Result OnStartup(UIControlledApplication application)
        {
            RibbonPanel panel = GetOrCreatePanel(application);
            var button = new PushButtonData(
                "BeamBraceForce",
                "Beam/Brace\nForce",
                Assembly.GetExecutingAssembly().Location,
                typeof(Command).FullName)
            {
                ToolTip = "Fill in the Beam/Brace Force parameter using the Beam and Brace Force Nomenclature (H, M, TOR, R, A, T, C, C/T)."
            };
            panel.AddItem(button);
            return Result.Succeeded;
        }

        private static RibbonPanel GetOrCreatePanel(UIControlledApplication application)
        {
            try
            {
                RibbonPanel existing = application.GetRibbonPanels(Tab.AddIns)
                    .FirstOrDefault(p => p.Name == PanelName);
                if (existing != null) return existing;
            }
            catch
            {
                // Fall through and create a panel.
            }

            try
            {
                return application.CreateRibbonPanel(PanelName);
            }
            catch
            {
                return application.CreateRibbonPanel("Beam/Brace Force");
            }
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
    }

    [Transaction(TransactionMode.Manual)]
    public class Command : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null)
            {
                message = "Open a project before running Beam/Brace Force.";
                return Result.Failed;
            }
            if (uidoc.Document.IsFamilyDocument)
            {
                message = "Beam/Brace Force works in project files, not the Family Editor.";
                return Result.Failed;
            }

            var window = new ForceWindow(uidoc);
            new System.Windows.Interop.WindowInteropHelper(window).Owner =
                commandData.Application.MainWindowHandle;
            window.ShowDialog();
            return Result.Succeeded;
        }
    }
}
