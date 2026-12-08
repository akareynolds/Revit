using System.Linq;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace CamberSize
{
    /// <summary>Adds a "Camber Size" button to the Add-Ins tab, next to Stud Counter when possible.</summary>
    public class App : IExternalApplication
    {
        private const string PanelName = "Structural Tools";

        public Result OnStartup(UIControlledApplication application)
        {
            RibbonPanel panel = GetOrCreatePanel(application);
            var button = new PushButtonData(
                "CamberSize",
                "Camber\nSize",
                Assembly.GetExecutingAssembly().Location,
                typeof(Command).FullName)
            {
                ToolTip = "Fill in the Camber Size parameter for W-shape beams, by beam length or by beam size."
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
                // Another add-in already owns a panel with this name.
                return application.CreateRibbonPanel("Camber");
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
                message = "Open a project before running Camber Size.";
                return Result.Failed;
            }
            if (uidoc.Document.IsFamilyDocument)
            {
                message = "Camber Size works in project files, not the Family Editor.";
                return Result.Failed;
            }

            var window = new CamberWindow(uidoc);
            new System.Windows.Interop.WindowInteropHelper(window).Owner =
                commandData.Application.MainWindowHandle;
            window.ShowDialog();
            return Result.Succeeded;
        }
    }
}
