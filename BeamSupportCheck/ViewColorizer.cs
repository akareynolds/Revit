using System;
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
        private readonly Dictionary<ElementId, OverrideGraphicSettings> _originals;

        // Overrides each beam had before this add-in colored it, per document and view, kept for the
        // Revit session so "Clear Beam Colors" can restore them after the results window is closed.
        private static readonly Dictionary<string, Dictionary<ElementId, OverrideGraphicSettings>> SessionOriginals =
            new Dictionary<string, Dictionary<ElementId, OverrideGraphicSettings>>();

        public ViewColorizer(Document doc, View view)
        {
            _doc = doc;
            _view = view;
            _originals = OriginalsFor(doc, view);
        }

        /// <summary>True when the view can take element graphic overrides.</summary>
        public static bool CanOverride(View view)
        {
            return view != null && !view.IsTemplate && !(view is ViewSheet) && !(view is ViewSchedule);
        }

        private static Dictionary<ElementId, OverrideGraphicSettings> OriginalsFor(Document doc, View view)
        {
            string key = doc.PathName + "|" + doc.Title + "|" + view.UniqueId;
            Dictionary<ElementId, OverrideGraphicSettings> store;
            if (!SessionOriginals.TryGetValue(key, out store))
            {
                store = new Dictionary<ElementId, OverrideGraphicSettings>();
                SessionOriginals[key] = store;
            }
            return store;
        }

        /// <summary>
        /// True when an override is one this add-in applies: projection and cut lines both set to
        /// exactly the red, orange or blue used here. Used to find our colors after the fact.
        /// </summary>
        public static bool IsBeamCheckOverride(OverrideGraphicSettings ogs)
        {
            if (ogs == null) return false;
            Color line = ogs.ProjectionLineColor;
            Color cut = ogs.CutLineColor;
            if (line == null || cut == null || !line.IsValid || !cut.IsValid) return false;
            if (!Same(line, cut)) return false;
            return Same(line, SupportedColor) || Same(line, SupportingColor) || Same(line, CopeColor);
        }

        private static bool Same(Color a, Color b)
        {
            return a.Red == b.Red && a.Green == b.Green && a.Blue == b.Blue;
        }

        /// <summary>
        /// Removes Beam Support Check colors from structural framing in the given views, whether or
        /// not the results window that applied them is still open. Each beam gets back the override
        /// it had before coloring if that is known from this Revit session; otherwise its override
        /// is cleared. Returns the number of beams cleared; views that could not be changed are
        /// listed in failedViews.
        /// </summary>
        public static int Clear(Document doc, IEnumerable<View> views, List<string> failedViews)
        {
            int count = 0;
            using (var t = new Transaction(doc, "Clear Beam Support Check colors"))
            {
                t.Start();
                foreach (View view in views)
                {
                    if (!CanOverride(view)) continue;
                    Dictionary<ElementId, OverrideGraphicSettings> originals = OriginalsFor(doc, view);
                    try
                    {
                        List<ElementId> beams = new FilteredElementCollector(doc, view.Id)
                            .OfCategory(BuiltInCategory.OST_StructuralFraming)
                            .WhereElementIsNotElementType()
                            .ToElementIds()
                            .ToList();

                        using (var st = new SubTransaction(doc))
                        {
                            st.Start();
                            int inView = 0;
                            foreach (ElementId id in beams)
                            {
                                if (!IsBeamCheckOverride(view.GetElementOverrides(id))) continue;
                                OverrideGraphicSettings original;
                                view.SetElementOverrides(id,
                                    originals.TryGetValue(id, out original) ? original : new OverrideGraphicSettings());
                                inView++;
                            }
                            st.Commit();
                            count += inView;
                        }
                        originals.Clear();
                    }
                    catch (Exception)
                    {
                        if (failedViews != null) failedViews.Add(view.Name);
                    }
                }
                t.Commit();
            }
            return count;
        }

        public string ViewName => _view.Name;
        public bool HasOverrides => _originals.Count > 0;

        /// <summary>
        /// Colors the flagged beams in the categories that are switched on. Beams this colorizer
        /// colored earlier that are no longer in a switched-on category go back to their original
        /// overrides. Returns the number of beams colored.
        /// </summary>
        public int Apply(IEnumerable<CheckResult> results, bool tooDeep = true, bool tooShallow = true, bool cope = true)
        {
            List<CheckResult> all = results.ToList();
            List<CheckResult> failures = all.Where(r => r.Status == CheckStatus.Fail).ToList();

            var supportedIds = tooDeep
                ? new HashSet<ElementId>(failures.Select(f => f.SupportedId))
                : new HashSet<ElementId>();
            var supportingIds = tooShallow
                ? new HashSet<ElementId>(failures.Select(f => f.SupportingId))
                : new HashSet<ElementId>();
            var copeIds = cope
                ? new HashSet<ElementId>(all.Where(r => r.Status == CheckStatus.Cope).Select(r => r.SupportedId))
                : new HashSet<ElementId>();

            // Priority when a beam has several roles: red, then orange, then blue
            supportingIds.ExceptWith(supportedIds);
            copeIds.ExceptWith(supportedIds);
            copeIds.ExceptWith(supportingIds);

            var keep = new HashSet<ElementId>(supportedIds);
            keep.UnionWith(supportingIds);
            keep.UnionWith(copeIds);
            List<ElementId> toRestore = _originals.Keys.Where(id => !keep.Contains(id)).ToList();

            ElementId solidFill = FindSolidFill();

            int count = 0;
            using (var t = new Transaction(_doc, "Color flagged beams"))
            {
                t.Start();
                try
                {
                    foreach (ElementId id in toRestore)
                        if (_doc.GetElement(id) != null)
                            _view.SetElementOverrides(id, _originals[id]);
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
            foreach (ElementId id in toRestore)
                _originals.Remove(id);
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
            {
                OverrideGraphicSettings current = _view.GetElementOverrides(id);
                // Already colored by an earlier run whose originals were lost: treat as no override
                _originals[id] = IsBeamCheckOverride(current) ? new OverrideGraphicSettings() : current;
            }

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
