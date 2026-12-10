using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.UI;

namespace StudCounter
{
    public class SizeRow
    {
        public string Size { get; set; }
        public int BeamCount { get; set; }
        public string Studs { get; set; }
    }

    public partial class StudWindow : Window
    {
        private readonly UIDocument _uidoc;
        private readonly StudSettings _settings;
        private readonly ObservableCollection<SizeRow> _sizes = new ObservableCollection<SizeRow>();
        private List<BeamRow> _rows = new List<BeamRow>();
        private bool _loading;

        public StudWindow(UIDocument uidoc)
        {
            InitializeComponent();
            _uidoc = uidoc;
            _settings = StudSettings.Load();
            SizeGrid.ItemsSource = _sizes;

            // Default to the selection when the user has framing selected before starting.
            if (uidoc.Selection.GetElementIds().Count > 0)
                _settings.Scope = BeamScope.Selection;

            LoadUi();
            RefreshSizeList();
            RunPreview();
        }

        // ---------- settings <-> UI ----------

        private void LoadUi()
        {
            _loading = true;
            FamilyFilterBox.Text = _settings.FamilyFilter;
            WShapesOnlyCheck.IsChecked = _settings.WShapesOnly;
            BeamsOnlyCheck.IsChecked = _settings.BeamsOnly;
            ScopeModel.IsChecked = _settings.Scope == BeamScope.EntireModel;
            ScopeView.IsChecked = _settings.Scope == BeamScope.ActiveView;
            ScopeSelection.IsChecked = _settings.Scope == BeamScope.Selection;

            MethodLength.IsChecked = _settings.Method == StudMethod.ByLength;
            MethodSize.IsChecked = _settings.Method == StudMethod.BySize;

            StudsPerBox.Text = _settings.StudsPer.ToString(CultureInfo.CurrentCulture);
            PerLengthBox.Text = _settings.PerLengthFt.ToString(CultureInfo.CurrentCulture);
            LengthBasisCombo.SelectedIndex = (int)_settings.LengthBasis;
            RoundingCombo.SelectedIndex = (int)_settings.Rounding;
            MinStudsBox.Text = _settings.MinStuds.ToString(CultureInfo.CurrentCulture);
            EvenCheck.IsChecked = _settings.RoundToEven;

            ParamBox.Text = _settings.ParameterName;
            OverwriteCheck.IsChecked = _settings.Overwrite;
            _loading = false;
            UpdateMethodPanels();
        }

        /// <summary>Reads the form into _settings. Returns an error message, or null if valid.</summary>
        private string ReadUi()
        {
            SizeGrid.CommitEdit(DataGridEditingUnit.Row, true);

            _settings.FamilyFilter = FamilyFilterBox.Text.Trim();
            _settings.WShapesOnly = WShapesOnlyCheck.IsChecked == true;
            _settings.BeamsOnly = BeamsOnlyCheck.IsChecked == true;
            _settings.Scope = ScopeView.IsChecked == true ? BeamScope.ActiveView
                            : ScopeSelection.IsChecked == true ? BeamScope.Selection
                            : BeamScope.EntireModel;
            _settings.Method = MethodSize.IsChecked == true ? StudMethod.BySize : StudMethod.ByLength;
            _settings.LengthBasis = (LengthBasis)Math.Max(0, LengthBasisCombo.SelectedIndex);
            _settings.Rounding = (RoundingMode)Math.Max(0, RoundingCombo.SelectedIndex);
            _settings.RoundToEven = EvenCheck.IsChecked == true;
            _settings.ParameterName = ParamBox.Text.Trim();
            _settings.Overwrite = OverwriteCheck.IsChecked == true;

            if (_settings.Method == StudMethod.ByLength)
            {
                if (!TryParseDouble(StudsPerBox.Text, out double per) || per <= 0)
                    return "Enter a number of studs greater than zero.";
                if (!TryParseDouble(PerLengthBox.Text, out double len) || len <= 0)
                    return "Enter a beam length (ft) greater than zero.";
                if (!int.TryParse(MinStudsBox.Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int min) || min < 0)
                    return "Minimum studs must be a whole number, 0 or more.";
                _settings.StudsPer = per;
                _settings.PerLengthFt = len;
                _settings.MinStuds = min;
            }

            // Size table: blank removes the size; anything else must be a whole number.
            foreach (SizeRow row in _sizes)
            {
                string text = (row.Studs ?? "").Trim();
                if (text.Length == 0)
                {
                    _settings.SizeCounts.Remove(row.Size);
                    continue;
                }
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int n) || n < 0)
                    return $"Studs for {row.Size} must be a whole number, 0 or more.";
                _settings.SizeCounts[row.Size] = n;
            }
            return null;
        }

        private static bool TryParseDouble(string text, out double value) =>
            double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
            double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        private void UpdateMethodPanels()
        {
            bool byLength = MethodLength.IsChecked == true;
            LengthPanel.IsEnabled = byLength;
            SizePanel.IsEnabled = !byLength;
        }

        // ---------- size list ----------

        private void RefreshSizeList()
        {
            // Keep anything typed in the grid before rebuilding it.
            SizeGrid.CommitEdit(DataGridEditingUnit.Row, true);
            foreach (SizeRow r in _sizes)
            {
                if (int.TryParse((r.Studs ?? "").Trim(), out int n)) _settings.SizeCounts[r.Size] = n;
            }

            _settings.FamilyFilter = FamilyFilterBox.Text.Trim();
            _settings.WShapesOnly = WShapesOnlyCheck.IsChecked == true;
            _settings.BeamsOnly = BeamsOnlyCheck.IsChecked == true;
            _settings.Scope = ScopeView.IsChecked == true ? BeamScope.ActiveView
                            : ScopeSelection.IsChecked == true ? BeamScope.Selection
                            : BeamScope.EntireModel;

            var groups = StudEngine.CollectBeams(_uidoc, _settings)
                .GroupBy(StudEngine.SizeOf, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, new SizeComparer());

            _sizes.Clear();
            foreach (var g in groups)
            {
                _sizes.Add(new SizeRow
                {
                    Size = g.Key,
                    BeamCount = g.Count(),
                    Studs = _settings.SizeCounts.TryGetValue(g.Key, out int n)
                        ? n.ToString(CultureInfo.CurrentCulture) : ""
                });
            }
        }

        // ---------- preview / apply ----------

        private bool RunPreview()
        {
            string error = ReadUi();
            if (error != null)
            {
                StatusText.Text = error;
                return false;
            }

            _rows = StudEngine.BuildRows(_uidoc, _settings);
            PreviewGrid.ItemsSource = _rows;

            int toUpdate = _rows.Count(r => r.WillUpdate);
            StatusText.Text = _rows.Count == 0
                ? "No steel beams found. Check the scope, the W-shapes option and the family name filter."
                : $"{_rows.Count} beam(s) found, {toUpdate} will be updated.";
            ApplyButton.IsEnabled = toUpdate > 0;
            return true;
        }

        private void Preview_Click(object sender, RoutedEventArgs e) => RunPreview();

        private void RefreshSizes_Click(object sender, RoutedEventArgs e)
        {
            RefreshSizeList();
            RunPreview();
        }

        private void Method_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading || LengthPanel == null || SizePanel == null) return;
            UpdateMethodPanels();
        }

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (!RunPreview()) return;
            int count = _rows.Count(r => r.WillUpdate);
            if (count == 0) return;

            try
            {
                var (updated, failed) = StudEngine.Apply(_uidoc.Document, _rows, _settings);
                _settings.Save();
                RunPreview();
                StatusText.Text = failed == 0
                    ? $"Updated {updated} beam(s). Use Undo in Revit to reverse."
                    : $"Updated {updated} beam(s); {failed} could not be set.";
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Stud Counter", "The update was not applied.\n\n" + ex.Message);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            if (ReadUi() == null) _settings.Save();
            base.OnClosed(e);
        }

        /// <summary>Sorts W sizes by depth, then weight (W8X10 before W10X12 before W10X22).</summary>
        private class SizeComparer : IComparer<string>
        {
            public int Compare(string a, string b)
            {
                Parse(a, out double da, out double wa);
                Parse(b, out double db, out double wb);
                int c = da.CompareTo(db);
                if (c != 0) return c;
                c = wa.CompareTo(wb);
                return c != 0 ? c : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            }

            private static void Parse(string s, out double depth, out double weight)
            {
                depth = double.MaxValue; weight = double.MaxValue;
                if (string.IsNullOrEmpty(s)) return;
                string t = s.ToUpperInvariant().TrimStart('W', ' ');
                int x = t.IndexOf('X');
                if (x <= 0) return;
                double.TryParse(t.Substring(0, x), NumberStyles.Float, CultureInfo.InvariantCulture, out depth);
                double.TryParse(t.Substring(x + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out weight);
            }
        }
    }
}
