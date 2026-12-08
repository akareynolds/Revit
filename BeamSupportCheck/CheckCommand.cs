using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace BeamSupportCheck
{
    [Transaction(TransactionMode.Manual)]
    public class CheckCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            Document doc = uidoc.Document;

            try
            {
                ICollection<ElementId> toCheck;
                if (!TryChooseScope(uidoc, out toCheck)) return Result.Cancelled;

                var checker = new BeamChecker(doc);
                CheckSummary summary = checker.Run(toCheck);

                if (summary.Results.Count == 0)
                {
                    TaskDialog.Show("Beam Support Depth Check",
                        string.Format("{0} beam(s) checked. No beams were found framing into other beams.",
                            summary.BeamsConsidered));
                    return Result.Succeeded;
                }

                // Coloring is only offered when the active view can hold graphic overrides
                View activeView = uidoc.ActiveView;
                ViewColorizer colorizer = IsOverridable(activeView) ? new ViewColorizer(doc, activeView) : null;

                var window = new ResultsWindow(summary, doc.Title, colorizer);
                window.ShowDialog();

                switch (window.Action)
                {
                    case ResultsAction.SelectFailures:
                        {
                            var ids = new HashSet<ElementId>();
                            foreach (CheckResult r in summary.Results.Where(x => x.Status == CheckStatus.Fail))
                            {
                                ids.Add(r.SupportedId);
                                ids.Add(r.SupportingId);
                            }
                            uidoc.Selection.SetElementIds(ids);
                            break;
                        }
                    case ResultsAction.SelectCope:
                        {
                            var ids = new HashSet<ElementId>(
                                summary.Results.Where(x => x.Status == CheckStatus.Cope).Select(x => x.SupportedId));
                            uidoc.Selection.SetElementIds(ids);
                            break;
                        }
                    case ResultsAction.SelectRow:
                        {
                            var ids = new List<ElementId> { window.SelectedRow.SupportedId, window.SelectedRow.SupportingId };
                            uidoc.Selection.SetElementIds(ids);
                            uidoc.ShowElements(ids);
                            break;
                        }
                }

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                WriteLog(ex);
                return Result.Failed;
            }
        }

        /// <summary>Best-effort error log at %LocalAppData%\BeamSupportCheck\log.txt.</summary>
        private static void WriteLog(Exception ex)
        {
            try
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamSupportCheck");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "log.txt"),
                    DateTime.Now.ToString("s") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch
            {
                // logging must never throw
            }
        }

        private static bool IsOverridable(View view)
        {
            return view != null && !view.IsTemplate && !(view is ViewSheet) && !(view is ViewSchedule);
        }

        /// <summary>
        /// Asks which beams to check. Sets toCheck to null for the whole model.
        /// Returns false if the user cancels.
        /// </summary>
        private static bool TryChooseScope(UIDocument uidoc, out ICollection<ElementId> toCheck)
        {
            Document doc = uidoc.Document;
            View view = uidoc.ActiveView;
            toCheck = null;

            ICollection<ElementId> selection = uidoc.Selection.GetElementIds();
            bool viewUsable = IsOverridable(view);

            var dlg = new TaskDialog("Beam Support Depth Check")
            {
                MainInstruction = "Which beams should be checked?",
                MainContent = "Beams outside the chosen scope are still used as potential supports.",
                // No DefaultButton: Revit throws "Corresponding button not found" if it names a
                // command link that hasn't been added yet. The first link gets focus anyway.
                CommonButtons = TaskDialogCommonButtons.Cancel
            };

            // Command links are numbered in the order they are added, so track which is which
            var order = new List<string>();
            if (selection.Count > 0)
            {
                dlg.AddCommandLink((TaskDialogCommandLinkId)(1001 + order.Count),
                    string.Format("Selected elements ({0})", selection.Count));
                order.Add("selection");
            }
            if (viewUsable)
            {
                dlg.AddCommandLink((TaskDialogCommandLinkId)(1001 + order.Count),
                    "Current view", "Beams visible in \"" + view.Name + "\"");
                order.Add("view");
            }
            dlg.AddCommandLink((TaskDialogCommandLinkId)(1001 + order.Count),
                "Whole model", "Every structural framing beam in the project");
            order.Add("model");

            TaskDialogResult result = dlg.Show();
            int index = (int)result - 1001;
            if (index < 0 || index >= order.Count) return false;

            switch (order[index])
            {
                case "selection":
                    toCheck = selection;
                    break;
                case "view":
                    toCheck = new FilteredElementCollector(doc, view.Id)
                        .OfCategory(BuiltInCategory.OST_StructuralFraming)
                        .WhereElementIsNotElementType()
                        .ToElementIds();
                    break;
                default:
                    toCheck = null;
                    break;
            }
            return true;
        }
    }
}
