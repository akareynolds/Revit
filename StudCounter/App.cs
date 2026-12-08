using System.Linq;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace StudCounter
{
    /// <summary>Adds a "Number of Studs" button to the Add-Ins tab.</summary>
    public class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            RibbonPanel panel = GetOrCreatePanel(application);
            var button = new PushButtonData(
                "StudCounter",
                "Number of\nStuds",
                Assembly.GetExecutingAssembly().Location,
                typeof(Command).FullName)
            {
                ToolTip = "Fill in the Number of studs parameter for W-shape beams, by beam length or by beam size."
            };
            panel.AddItem(button);
            return Result.Succeeded;
        }

        private const string PanelName = "Structural Tools";

        // Shares the "Structural Tools" panel with other SmithGroup structural add-ins (e.g. Camber Size).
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
                return application.CreateRibbonPanel("Studs");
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
                message = "Open a project before running Stud Counter.";
                return Result.Failed;
            }
            if (uidoc.Document.IsFamilyDocument)
            {
                message = "Stud Counter works in project files, not the Family Editor.";
                return Result.Failed;
            }

            var window = new StudWindow(uidoc);
            new System.Windows.Interop.WindowInteropHelper(window).Owner =
                commandData.Application.MainWindowHandle;
            window.ShowDialog();
            return Result.Succeeded;
        }
    }
}
