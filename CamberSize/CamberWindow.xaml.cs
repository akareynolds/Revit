using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.UI;

namespace CamberSize
{
    public class SizeRow
    {
        public string Size { get; set; }
        public int BeamCount { get; set; }
        public string Camber { get; set; }
    }

    public partial class CamberWindow : Window
    {
        private static readonly double[] Increments = { 0.125, 0.25, 0.5 };

        private readonly UIDocument _uidoc;
        private readonly CamberSettings _settings;
        private readonly ObservableCollection<SizeRow> _sizes = new ObservableCollection<SizeRow>();
        private List<BeamRow> _rows = new List<BeamRow>();
        private bool _loading;

        public CamberWindow(UIDocument uidoc)
        {
            InitializeComponent();
            _uidoc = uidoc;
            _settings = CamberSettings.Load();
            SizeGrid.ItemsSource = _sizes;

            if (uidoc.Selection.GetElementIds().Count > 0)
                _settings.Scope = BeamScope.Selection;

            LoadUi();
            RefreshSizeList();
            RunPreview();
        }

        // ---------- settings <-> UI ----------

        private static string Num(double d) => d.ToString(CultureInfo.CurrentCulture);

        private void LoadUi()
        {
            _loading = true;
            FamilyFilterBox.Text = _settings.FamilyFilter;
            BeamsOnlyCheck.IsChecked = _settings.BeamsOnly;
            CompositeOnlyCheck.IsChecked = _settings.CompositeOnly;
            ScopeModel.IsChecked = _settings.Scope == BeamScope.EntireModel;
            ScopeView.IsChecked = _settings.Scope == BeamScope.ActiveView;
            ScopeSelection.IsChecked = _settings.Scope == BeamScope.Selection;

            MethodLength.IsChecked = _settings.Method == CamberMethod.ByLength;
            MethodSize.IsChecked = _settings.Method == CamberMethod.BySize;

            InchesPerBox.Text = Inches.Format(_settings.InchesPer).TrimEnd('"');
            PerLengthBox.Text = Num(_settings.PerLengthFt);
            LengthBasisCombo.SelectedIndex = (int)_settings.LengthBasis;
            int inc = Array.FindIndex(Increments, x => Math.Abs(x - _settings.IncrementIn) < 1e-9);
            IncrementCombo.SelectedIndex = inc >= 0 ? inc : 1;
            RoundingCombo.SelectedIndex = (int)_settings.Rounding;
            MinSpanBox.Text = Num(_settings.MinSpanFt);
            MinCamberBox.Text = _settings.MinCamberIn > 0 ? Inches.Format(_settings.MinCamberIn).TrimEnd('"') : "0";
            MaxCamberBox.Text = _settings.MaxCamberIn > 0 ? Inches.Format(_settings.MaxCamberIn).TrimEnd('"') : "";

            ParamBox.Text = _settings.ParameterName;
            OverwriteCheck.IsChecked = _settings.Overwrite;
            ClearCheck.IsChecked = _settings.ClearWhenNone;
            _loading = false;
            UpdateMethodPanels();
        }

        private void ReadFilterOptions()
        {
            _settings.FamilyFilter = FamilyFilterBox.Text.Trim();
            _settings.BeamsOnly = BeamsOnlyCheck.IsChecked == true;
            _settings.CompositeOnly = CompositeOnlyCheck.IsChecked == true;
            _settings.Scope = ScopeView.IsChecked == true ? BeamScope.ActiveView
                            : ScopeSelection.IsChecked == true ? BeamScope.Selection
                            : BeamScope.EntireModel;
        }

        /// <summary>Reads the form into _settings. Returns an error message, or null if valid.</summary>
        private string ReadUi()
        {
            SizeGrid.CommitEdit(DataGridEditingUnit.Row, true);
            ReadFilterOptions();

            _settings.Method = MethodSize.IsChecked == true ? CamberMethod.BySize : CamberMethod.ByLength;
            _settings.LengthBasis = (LengthBasis)Math.Max(0, LengthBasisCombo.SelectedIndex);
            _settings.IncrementIn = Increments[Math.Max(0, IncrementCombo.SelectedIndex)];
            _settings.Rounding = (RoundingMode)Math.Max(0, RoundingCombo.SelectedIndex);
            _settings.ParameterName = ParamBox.Text.Trim();
            _settings.Overwrite = OverwriteCheck.IsChecked == true;
            _settings.ClearWhenNone = ClearCheck.IsChecked == true;

            if (_settings.Method == CamberMethod.ByLength)
            {
                if (!Inches.TryParse(InchesPerBox.Text, out double per) || per <= 0)
                    return "Enter inches of camber greater than zero, e.g. 1/4.";
                if (!TryParseDouble(PerLengthBox.Text, out double len) || len <= 0)
                    return "Enter a beam length (ft) greater than zero.";
                if (!TryParseDouble(MinSpanBox.Text, out double minSpan) || minSpan < 0)
                    return "Minimum span must be a number of feet, 0 or more.";
                double minCamber = 0;
                if (MinCamberBox.Text.Trim().Length > 0 && !Inches.TryParse(MinCamberBox.Text, out minCamber))
                    return "Minimum camber must be in inches, e.g. 3/4.";
                double maxCamber = 0;
                if (MaxCamberBox.Text.Trim().Length > 0 && !Inches.TryParse(MaxCamberBox.Text, out maxCamber))
                    return "Maximum camber must be in inches, e.g. 2 1/2, or blank.";
                if (maxCamber > 0 && maxCamber < minCamber)
                    return "Maximum camber is smaller than the minimum camber.";

                _settings.InchesPer = per;
                _settings.PerLengthFt = len;
                _settings.MinSpanFt = minSpan;
                _settings.MinCamberIn = minCamber;
                _settings.MaxCamberIn = maxCamber;
            }

            foreach (SizeRow row in _sizes)
            {
                string text = (row.Camber ?? "").Trim();
                if (text.Length == 0)
                {
                    _settings.SizeCamberIn.Remove(row.Size);
                    continue;
                }
                if (!Inches.TryParse(text, out double inches))
                    return $"Camber for {row.Size} must be in inches, e.g. 3/4 or 1 1/4.";
                _settings.SizeCamberIn[row.Size] = inches;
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
            SizeGrid.CommitEdit(DataGridEditingUnit.Row, true);
            foreach (SizeRow r in _sizes)
            {
                if (Inches.TryParse(r.Camber, out double c)) _settings.SizeCamberIn[r.Size] = c;
            }

            ReadFilterOptions();

            var groups = CamberEngine.CollectBeams(_uidoc, _settings)
                .GroupBy(CamberEngine.SizeOf, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, new SizeComparer());

            _sizes.Clear();
            foreach (var g in groups)
            {
                _sizes.Add(new SizeRow
                {
                    Size = g.Key,
                    BeamCount = g.Count(),
                    Camber = _settings.SizeCamberIn.TryGetValue(g.Key, out double c)
                        ? (c > 0 ? Inches.Format(c).TrimEnd('"') : "0")
                        : ""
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

            _rows = CamberEngine.BuildRows(_uidoc, _settings);
            PreviewGrid.ItemsSource = _rows;

            int toUpdate = _rows.Count(r => r.WillUpdate);
            StatusText.Text = _rows.Count == 0
                ? "No matching beams found. Check the family name filter, scope and composite-only option."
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
            if (_rows.Count(r => r.WillUpdate) == 0) return;

            try
            {
                var (updated, failed) = CamberEngine.Apply(_uidoc.Document, _rows, _settings);
                _settings.Save();
                RunPreview();
                StatusText.Text = failed == 0
                    ? $"Updated {updated} beam(s). Use Undo in Revit to reverse."
                    : $"Updated {updated} beam(s); {failed} could not be set.";
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Camber Size", "The update was not applied.\n\n" + ex.Message);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            if (ReadUi() == null) _settings.Save();
            base.OnClosed(e);
        }

        /// <summary>Sorts W sizes by depth, then weight.</summary>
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
