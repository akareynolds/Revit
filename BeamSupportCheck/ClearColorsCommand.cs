using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace BeamSupportCheck
{
    /// <summary>
    /// Removes the red / orange / blue Beam Support Check colors from beams, at any time after a
    /// check (the results window can be closed, and Revit can have been restarted). Beams are found
    /// by their exact override color, so other graphic overrides in the view are left alone.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ClearColorsCommand : IExternalCommand
    {
        private const string Title = "Clear Beam Colors";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null) return Result.Cancelled;
            Document doc = uidoc.Document;
            View active = uidoc.ActiveView;
            bool activeUsable = ViewColorizer.CanOverride(active);

            try
            {
                // No DefaultButton: setting one before the command links exist throws in Revit
                var dlg = new TaskDialog(Title)
                {
                    MainInstruction = "Where should Beam Support Check colors be removed?",
                    MainContent = "Only beams colored by Beam Support Check are changed. Other graphic overrides are left as they are.",
                    CommonButtons = TaskDialogCommonButtons.Cancel
                };
                if (activeUsable)
                    dlg.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Current view", "\"" + active.Name + "\"");
                dlg.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "All views", "Every view in the project that can hold graphic overrides");

                TaskDialogResult choice = dlg.Show();
                List<View> views;
                if (choice == TaskDialogResult.CommandLink1 && activeUsable)
                {
                    views = new List<View> { active };
                }
                else if (choice == TaskDialogResult.CommandLink2)
                {
                    views = new FilteredElementCollector(doc)
                        .OfClass(typeof(View))
                        .Cast<View>()
                        .Where(ViewColorizer.CanOverride)
                        .ToList();
                }
                else
                {
                    return Result.Cancelled;
                }

                var failed = new List<string>();
                int cleared = ViewColorizer.Clear(doc, views, failed);

                string text = cleared == 0
                    ? "No Beam Support Check colors were found."
                    : string.Format("Removed Beam Support Check colors from {0} beam(s).", cleared);
                if (failed.Count > 0)
                {
                    text += "\n\nThese views could not be changed (for example, a view template controls their graphics, or the view is not editable):\n"
                        + string.Join("\n", failed.Take(15))
                        + (failed.Count > 15 ? string.Format("\n...and {0} more", failed.Count - 15) : "");
                }
                TaskDialog.Show(Title, text);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show(Title, "Could not clear the colors.\n\n" + ex.Message);
                return Result.Failed;
            }
        }
    }
}
