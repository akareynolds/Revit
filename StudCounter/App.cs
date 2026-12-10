using System.Linq;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace StudCounter
{
    /// <summary>Adds this tool's button to the SG Structural ribbon tab (Beam Data panel).</summary>
    public class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            RibbonPanel panel = SmithGroup.Structural.StructuralRibbon.GetPanel(application, "Beam Data", "Studs");
            var button = new PushButtonData(
                "StudCounter",
                "Number of\nStuds",
                Assembly.GetExecutingAssembly().Location,
                typeof(Command).FullName)
            {
                ToolTip = "Fill in the Number of studs parameter for W-shape beams, by beam length or by beam size."
            };
            SmithGroup.Structural.StructuralRibbon.SetIcon(button, "ST", System.Windows.Media.Color.FromRgb(0x1F, 0x5F, 0x8B));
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
