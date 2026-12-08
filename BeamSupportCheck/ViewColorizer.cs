using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BeamSupportCheck
{
    /// <summary>
    /// Applies and removes temporary-style graphic overrides on failing beams in one view.
    /// Original overrides are remembered so Reset puts each beam back the way it was.
    /// </summary>
    internal class ViewColorizer
    {
        private static readonly Color SupportedColor = new Color(220, 20, 20);   // red: beam that is too deep for its support
        private static readonly Color SupportingColor = new Color(255, 140, 0);  // orange: support that is too shallow
        private static readonly Color CopeColor = new Color(0, 112, 192);        // blue: same nominal depth, bottom flange cope needed

        private readonly Document _doc;
        private readonly View _view;
        private readonly Dictionary<ElementId, OverrideGraphicSettings> _originals =
            new Dictionary<ElementId, OverrideGraphicSettings>();

        public ViewColorizer(Document doc, View view)
        {
            _doc = doc;
            _view = view;
        }

        public string ViewName => _view.Name;
        public bool HasOverrides => _originals.Count > 0;

        /// <summary>Colors the flagged beams (failures and cope flags). Returns the number of beams colored.</summary>
        public int Apply(IEnumerable<CheckResult> results)
        {
            List<CheckResult> all = results.ToList();
            List<CheckResult> failures = all.Where(r => r.Status == CheckStatus.Fail).ToList();

            var supportedIds = new HashSet<ElementId>(failures.Select(f => f.SupportedId));
            var supportingIds = new HashSet<ElementId>(failures.Select(f => f.SupportingId));
            var copeIds = new HashSet<ElementId>(all.Where(r => r.Status == CheckStatus.Cope).Select(r => r.SupportedId));

            // Priority when a beam has several roles: red, then orange, then blue
            supportingIds.ExceptWith(supportedIds);
            copeIds.ExceptWith(supportedIds);
            copeIds.ExceptWith(supportingIds);

            ElementId solidFill = FindSolidFill();

            int count = 0;
            using (var t = new Transaction(_doc, "Color failing beams"))
            {
                t.Start();
                try
                {
                    foreach (ElementId id in supportedIds)
                        if (Override(id, SupportedColor, solidFill)) count++;
                    foreach (ElementId id in supportingIds)
                        if (Override(id, SupportingColor, solidFill)) count++;
                    foreach (ElementId id in copeIds)
                        if (Override(id, CopeColor, solidFill)) count++;
                    t.Commit();
                }
                catch
                {
                    t.RollBack();
                    throw;
                }
            }
            return count;
        }

        /// <summary>Restores the overrides that were on the beams before coloring.</summary>
        public void Reset()
        {
            if (_originals.Count == 0) return;

            using (var t = new Transaction(_doc, "Reset beam colors"))
            {
                t.Start();
                try
                {
                    foreach (KeyValuePair<ElementId, OverrideGraphicSettings> kv in _originals)
                        _view.SetElementOverrides(kv.Key, kv.Value);
                    t.Commit();
                }
                catch
                {
                    t.RollBack();
                    throw;
                }
            }
            _originals.Clear();
        }

        private bool Override(ElementId id, Color color, ElementId solidFill)
        {
            if (_doc.GetElement(id) == null) return false;

            if (!_originals.ContainsKey(id))
                _originals[id] = _view.GetElementOverrides(id);

            var ogs = new OverrideGraphicSettings();
            ogs.SetProjectionLineColor(color);
            ogs.SetCutLineColor(color);
            if (solidFill != ElementId.InvalidElementId)
            {
                ogs.SetSurfaceForegroundPatternId(solidFill);
                ogs.SetSurfaceForegroundPatternColor(color);
                ogs.SetCutForegroundPatternId(solidFill);
                ogs.SetCutForegroundPatternColor(color);
            }
            _view.SetElementOverrides(id, ogs);
            return true;
        }

        private ElementId FindSolidFill()
        {
            FillPatternElement solid = new FilteredElementCollector(_doc)
                .OfClass(typeof(FillPatternElement))
                .Cast<FillPatternElement>()
                .FirstOrDefault(fp => fp.GetFillPattern().IsSolidFill);
            return solid != null ? solid.Id : ElementId.InvalidElementId;
        }
    }
}
