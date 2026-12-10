using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
        private readonly UIDocument _uidoc;
        private readonly CamberSettings _settings;
        private readonly ObservableCollection<SizeRow> _sizes = new ObservableCollection<SizeRow>();
        private List<BeamRow> _rows = new List<BeamRow>();
        private readonly List<string> _conversions = new List<string>();

        public CamberWindow(UIDocument uidoc)
        {
            InitializeComponent();
            _uidoc = uidoc;
            _settings = CamberSettings.Load();
            SizeGrid.ItemsSource = _sizes;

            // Default to the selection when beams are selected before starting.
            if (uidoc.Selection.GetElementIds().Count > 0)
                _settings.Scope = BeamScope.Selection;

            ScopeModel.IsChecked = _settings.Scope == BeamScope.EntireModel;
            ScopeView.IsChecked = _settings.Scope == BeamScope.ActiveView;
            ScopeSelection.IsChecked = _settings.Scope == BeamScope.Selection;
            FamilyFilterBox.Text = _settings.FamilyFilter;
            WShapesOnlyCheck.IsChecked = _settings.WShapesOnly;
            OverwriteCheck.IsChecked = _settings.Overwrite;

            ScopeModel.Checked += Scope_Changed;
            ScopeView.Checked += Scope_Changed;
            ScopeSelection.Checked += Scope_Changed;
            WShapesOnlyCheck.Checked += Scope_Changed;
            WShapesOnlyCheck.Unchecked += Scope_Changed;

            RefreshSizeList();
            RunPreview();
        }

        private void ReadScope()
        {
            _settings.FamilyFilter = FamilyFilterBox.Text.Trim();
            _settings.WShapesOnly = WShapesOnlyCheck.IsChecked == true;
            _settings.Scope = ScopeView.IsChecked == true ? BeamScope.ActiveView
                            : ScopeSelection.IsChecked == true ? BeamScope.Selection
                            : BeamScope.EntireModel;
        }

        /// <summary>Reads the form into _settings. Returns an error message, or null if valid.</summary>
        private string ReadUi()
        {
            SizeGrid.CommitEdit(DataGridEditingUnit.Row, true);
            ReadScope();
            _settings.Overwrite = OverwriteCheck.IsChecked == true;
            _conversions.Clear();

            foreach (SizeRow row in _sizes)
            {
                string text = (row.Camber ?? "").Trim();
                if (text.Length == 0)
                {
                    _settings.SizeCamberIn.Remove(row.Size);
                    continue;
                }
                if (!Inches.TryParse(text, out double inches, out string error))
                    return $"Camber for {row.Size} (\"{text}\") {error}";
                _settings.SizeCamberIn[row.Size] = inches;
                string tidy = inches > 0 ? Inches.Format(inches) : "0";

                // Decimal entries are converted to fractions; tell the user what changed.
                if (Inches.IsDecimal(text))
                {
                    string raw = text.Replace(',', '.').TrimEnd('"', '\u201D').Trim();
                    bool rounded = double.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double dec)
                                   && Inches.NeedsRounding(dec);
                    _conversions.Add($"{row.Size}: {text} \u2192 {tidy}" + (rounded ? " (rounded to nearest 1/16\")" : ""));
                }

                row.Camber = tidy;   // show the tidied entry, e.g. 1 1/2"
            }
            SizeGrid.Items.Refresh();
            return null;
        }

        private void RefreshSizeList()
        {
            // Keep valid entries typed in the grid before rebuilding it.
            SizeGrid.CommitEdit(DataGridEditingUnit.Row, true);
            foreach (SizeRow r in _sizes)
            {
                if (Inches.TryParse(r.Camber, out double c, out _)) _settings.SizeCamberIn[r.Size] = c;
            }

            ReadScope();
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
                        ? (c > 0 ? Inches.Format(c) : "0")
                        : ""
                });
            }
        }

        private bool RunPreview()
        {
            string error = ReadUi();
            if (error != null)
            {
                StatusText.Foreground = Brushes.Firebrick;
                StatusText.Text = error;
                ApplyButton.IsEnabled = false;
                return false;
            }

            _rows = CamberEngine.BuildRows(_uidoc, _settings);
            PreviewGrid.ItemsSource = _rows;

            int toUpdate = _rows.Count(r => r.WillUpdate);
            StatusText.Foreground = Brushes.Black;
            StatusText.Text = _rows.Count == 0
                ? "No steel beams found. Check the scope, the W-shapes option and the family name filter."
                : $"{_rows.Count} beam(s) found, {toUpdate} will be updated.";
            if (_conversions.Count > 0)
                StatusText.Text += "  Converted to fractions: " + string.Join("; ", _conversions) + ".";
            ApplyButton.IsEnabled = toUpdate > 0;
            return true;
        }

        private void Scope_Changed(object sender, RoutedEventArgs e)
        {
            RefreshSizeList();
            RunPreview();
        }

        private void RefreshSizes_Click(object sender, RoutedEventArgs e)
        {
            RefreshSizeList();
            RunPreview();
        }

        private void Preview_Click(object sender, RoutedEventArgs e) => RunPreview();

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (!RunPreview()) return;
            if (_rows.Count(r => r.WillUpdate) == 0) return;

            try
            {
                var (updated, failed) = CamberEngine.Apply(_uidoc.Document, _rows);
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
