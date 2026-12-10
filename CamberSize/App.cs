using System.Linq;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace CamberSize
{
    /// <summary>Adds this tool's button to the SG Structural ribbon tab (Beam Data panel).</summary>
    public class App : IExternalApplication
    {

        public Result OnStartup(UIControlledApplication application)
        {
            RibbonPanel panel = SmithGroup.Structural.StructuralRibbon.GetPanel(application, "Beam Data", "Camber");
            var button = new PushButtonData(
                "CamberSize",
                "Camber\nSize",
                Assembly.GetExecutingAssembly().Location,
                typeof(Command).FullName)
            {
                ToolTip = "Fill in the Camber Size parameter for W-shape beams: one fraction value per beam size."
            };
            SmithGroup.Structural.StructuralRibbon.SetIcon(button, "CA", System.Windows.Media.Color.FromRgb(0x2E, 0x7D, 0x4F));
            panel.AddItem(button);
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
