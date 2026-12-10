using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace OpeningFraming
{
    public partial class FramingWindow : Window
    {
        private readonly UIDocument _uidoc;
        private readonly ViewPlan _view;
        private readonly FramingSettings _settings;
        private readonly List<FamilySymbol> _types;
        private List<PlanRow> _rows = new List<PlanRow>();

        public FramingWindow(UIDocument uidoc, ViewPlan view)
        {
            InitializeComponent();
            _uidoc = uidoc;
            _view = view;
            _settings = FramingSettings.Load();

            ViewText.Text = $"Plan view: {view.Name}";

            int selectedFloors = uidoc.Selection.GetElementIds().Count(id => uidoc.Document.GetElement(id) is Floor);
            ScopeSelected.IsEnabled = selectedFloors > 0;
            ScopeSelected.Content = selectedFloors > 0
                ? $"Only openings in the {selectedFloors} selected floor(s)"
                : "Only openings in selected floors (none selected)";
            bool useSelected = selectedFloors > 0 && _settings.SelectedFloorsOnly;
            ScopeSelected.IsChecked = useSelected;
            ScopeView.IsChecked = !useSelected;

            TriggerBox.Text = FeetInches.Format(_settings.TriggerFt);
            OffsetBox.Text = FeetInches.Format(_settings.OffsetFt);
            MinBox.Text = FeetInches.Format(_settings.MinOpeningFt);

            _types = RevitFraming.BeamTypes(uidoc.Document);
            TypeCombo.ItemsSource = _types.Select(RevitFraming.Label).ToList();
            int idx = _types.FindIndex(t => string.Equals(t.Name, _settings.BeamType, StringComparison.OrdinalIgnoreCase)
                                            && SmithGroup.Structural.SteelShapes.LooksLikeWShapeName(t.Name));
            if (idx < 0) idx = _types.FindIndex(t => string.Equals(t.Name, _settings.BeamType, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) idx = _types.FindIndex(t => t.Name.StartsWith("W12", StringComparison.OrdinalIgnoreCase));
            TypeCombo.SelectedIndex = idx >= 0 ? idx : (_types.Count > 0 ? 0 : -1);

            RunPreview();
        }

        private FamilySymbol SelectedType =>
            TypeCombo.SelectedIndex >= 0 && TypeCombo.SelectedIndex < _types.Count ? _types[TypeCombo.SelectedIndex] : null;

        private string ReadUi()
        {
            if (!FeetInches.TryParse(TriggerBox.Text, true, out double trigger) || trigger <= 0)
                return "Enter the trigger distance in feet and inches, e.g. 2'-0\".";
            if (!FeetInches.TryParse(OffsetBox.Text, false, out double offset))
                return "Enter the offset from the opening edge, e.g. 6\".";
            if (!FeetInches.TryParse(MinBox.Text, true, out double min))
                return "Enter the smallest opening to frame, e.g. 1'-0\" (0 for all).";
            if (offset >= trigger)
                return "The offset must be smaller than the trigger distance, or the tool would keep adding beams.";
            if (SelectedType == null)
                return "This model has no structural framing types to place.";

            _settings.TriggerFt = trigger;
            _settings.OffsetFt = offset;
            _settings.MinOpeningFt = min;
            _settings.BeamType = SelectedType.Name;
            _settings.SelectedFloorsOnly = ScopeSelected.IsChecked == true;
            return null;
        }

        private bool RunPreview()
        {
            string error = ReadUi();
            if (error != null)
            {
                StatusText.Foreground = Brushes.Firebrick;
                StatusText.Text = error;
                AddButton.IsEnabled = false;
                return false;
            }

            try
            {
                _rows = RevitFraming.BuildPlan(_uidoc, _view, _settings, SelectedType, out string summary);
                PreviewGrid.ItemsSource = _rows;
                StatusText.Foreground = Brushes.Black;
                StatusText.Text = summary;
                AddButton.IsEnabled = _rows.Any(r => r.Proposal != null);
                return true;
            }
            catch (Exception ex)
            {
                StatusText.Foreground = Brushes.Firebrick;
                StatusText.Text = "Could not read the openings: " + ex.Message;
                AddButton.IsEnabled = false;
                return false;
            }
        }

        private void Preview_Click(object sender, RoutedEventArgs e) => RunPreview();

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            if (!RunPreview()) return;
            int count = _rows.Count(r => r.Proposal != null);
            if (count == 0) return;

            List<ElementId> created = RevitFraming.Place(_uidoc.Document, _rows, SelectedType, out int failed, out string err);
            _settings.Save();
            try { _uidoc.Selection.SetElementIds(created); } catch { /* selection is a convenience */ }

            RunPreview();
            StatusText.Foreground = failed == 0 ? Brushes.DarkGreen : Brushes.Firebrick;
            StatusText.Text = failed == 0
                ? $"Added {created.Count} beam(s); they are selected in Revit. Use Undo to reverse."
                : $"Added {created.Count} beam(s); {failed} could not be placed ({err}).";
        }

        protected override void OnClosed(EventArgs e)
        {
            if (ReadUi() == null) _settings.Save();
            base.OnClosed(e);
        }
    }
}
