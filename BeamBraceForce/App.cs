using System.Linq;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace BeamBraceForce
{
    /// <summary>Adds this tool's button to the SG Structural ribbon tab (Beam Data panel).</summary>
    public class App : IExternalApplication
    {

        public Result OnStartup(UIControlledApplication application)
        {
            RibbonPanel panel = SmithGroup.Structural.StructuralRibbon.GetPanel(application, "Beam Data", "Beam/Brace Force");
            var button = new PushButtonData(
                "BeamBraceForce",
                "Beam/Brace\nForce",
                Assembly.GetExecutingAssembly().Location,
                typeof(Command).FullName)
            {
                ToolTip = "Fill in the Beam/Brace Force parameter using the Beam and Brace Force Nomenclature (H, M, TOR, R, A, T, C, C/T)."
            };
            SmithGroup.Structural.StructuralRibbon.SetIcon(button, "F", System.Windows.Media.Color.FromRgb(0x8E, 0x44, 0xAD));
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
