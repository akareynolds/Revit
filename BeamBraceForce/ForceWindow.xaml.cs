using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Autodesk.Revit.UI;

namespace BeamBraceForce
{
    public class SizeRow : INotifyPropertyChanged
    {
        private string _entry;

        public string Size { get; set; }
        public int Count { get; set; }

        /// <summary>What the user typed, e.g. "R 25".</summary>
        public string Entry
        {
            get => _entry;
            set
            {
                _entry = value;
                OnChanged(nameof(Entry));
                OnChanged(nameof(Written));
            }
        }

        /// <summary>Live preview of the formatted value, or the problem with the entry.</summary>
        public string Written
        {
            get
            {
                if (string.IsNullOrWhiteSpace(_entry)) return "";
                return ForceFormat.TryFormat(_entry, out string f, out string err)
                    ? (f.Length == 0 ? "(clear)" : f)
                    : "Check entry";
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public partial class ForceWindow : Window
    {
        private readonly UIDocument _uidoc;
        private readonly ForceSettings _settings;
        private readonly ObservableCollection<SizeRow> _sizes = new ObservableCollection<SizeRow>();
        private List<MemberRow> _rows = new List<MemberRow>();
        private bool _loading;

        public ForceWindow(UIDocument uidoc)
        {
            _loading = true;
            InitializeComponent();
            _uidoc = uidoc;
            _settings = ForceSettings.Load();
            SizeGrid.ItemsSource = _sizes;

            // Start on the selection when members are selected; otherwise the current view.
            _settings.Scope = uidoc.Selection.GetElementIds().Count > 0
                ? MemberScope.Selection
                : (_settings.Scope == MemberScope.Selection ? MemberScope.ActiveView : _settings.Scope);

            ScopeModel.IsChecked = _settings.Scope == MemberScope.EntireModel;
            ScopeView.IsChecked = _settings.Scope == MemberScope.ActiveView;
            ScopeSelection.IsChecked = _settings.Scope == MemberScope.Selection;
            BeamsCheck.IsChecked = _settings.IncludeBeams;
            BracesCheck.IsChecked = _settings.IncludeBraces;
            SteelOnlyCheck.IsChecked = _settings.SteelOnly;
            FamilyFilterBox.Text = _settings.FamilyFilter;
            MethodSingle.IsChecked = _settings.Method == ForceMethod.SameForAll;
            MethodSize.IsChecked = _settings.Method == ForceMethod.BySize;
            SingleBox.Text = _settings.SingleEntry;
            ParamBox.Text = _settings.ParameterName;
            OverwriteCheck.IsChecked = _settings.Overwrite;
            _loading = false;

            foreach (var rb in new[] { ScopeModel, ScopeView, ScopeSelection }) rb.Checked += Filter_Changed;
            BeamsCheck.Checked += Filter_Changed; BeamsCheck.Unchecked += Filter_Changed;
            BracesCheck.Checked += Filter_Changed; BracesCheck.Unchecked += Filter_Changed;
            SteelOnlyCheck.Checked += Filter_Changed; SteelOnlyCheck.Unchecked += Filter_Changed;

            UpdateMethodPanels();
            UpdateSingleResult();
            RefreshSizeList();
            RunPreview();
        }

        // ---------- reading the form ----------

        private void ReadFilters()
        {
            _settings.FamilyFilter = FamilyFilterBox.Text.Trim();
            _settings.IncludeBeams = BeamsCheck.IsChecked == true;
            _settings.IncludeBraces = BracesCheck.IsChecked == true;
            _settings.SteelOnly = SteelOnlyCheck.IsChecked == true;
            _settings.Scope = ScopeView.IsChecked == true ? MemberScope.ActiveView
                            : ScopeSelection.IsChecked == true ? MemberScope.Selection
                            : MemberScope.EntireModel;
        }

        /// <summary>Reads the form. Returns an error, or null. singleValue is the formatted single entry.</summary>
        private string ReadUi(out string singleValue)
        {
            singleValue = null;
            SizeGrid.CommitEdit(DataGridEditingUnit.Row, true);
            ReadFilters();
            _settings.Method = MethodSize.IsChecked == true ? ForceMethod.BySize : ForceMethod.SameForAll;
            _settings.SingleEntry = SingleBox.Text.Trim();
            _settings.ParameterName = ParamBox.Text.Trim();
            _settings.Overwrite = OverwriteCheck.IsChecked == true;

            if (!_settings.IncludeBeams && !_settings.IncludeBraces)
                return "Tick Beams, Braces or both.";
            if (_settings.ParameterName.Length == 0)
                return "Enter the parameter name to write to.";

            if (_settings.Method == ForceMethod.SameForAll && _settings.SingleEntry.Length > 0)
            {
                if (!ForceFormat.TryFormat(_settings.SingleEntry, out singleValue, out string err))
                    return $"Force \"{_settings.SingleEntry}\" {err}";
            }

            foreach (SizeRow row in _sizes)
            {
                string text = (row.Entry ?? "").Trim();
                if (text.Length == 0)
                {
                    _settings.SizeForces.Remove(row.Size);
                    continue;
                }
                if (!ForceFormat.TryFormat(text, out string f, out string err))
                {
                    if (_settings.Method == ForceMethod.BySize)
                        return $"Force for {row.Size} (\"{text}\") {err}";
                    continue;
                }
                _settings.SizeForces[row.Size] = f;
            }
            return null;
        }

        private void UpdateMethodPanels()
        {
            bool single = MethodSingle.IsChecked == true;
            SinglePanel.IsEnabled = single;
            SizePanel.IsEnabled = !single;
        }

        private void UpdateSingleResult()
        {
            string text = SingleBox.Text.Trim();
            if (text.Length == 0)
            {
                SingleResult.Text = "";
                return;
            }
            if (ForceFormat.TryFormat(text, out string f, out string err))
            {
                SingleResult.Foreground = Brushes.DarkGreen;
                SingleResult.Text = "Written as: " + (f.Length == 0 ? "(clear)" : f);
            }
            else
            {
                SingleResult.Foreground = Brushes.Firebrick;
                SingleResult.Text = "Entry " + err;
            }
        }

        // ---------- size list ----------

        private void RefreshSizeList()
        {
            SizeGrid.CommitEdit(DataGridEditingUnit.Row, true);
            foreach (SizeRow r in _sizes)
            {
                if (!string.IsNullOrWhiteSpace(r.Entry) && ForceFormat.TryFormat(r.Entry, out string f, out _))
                    _settings.SizeForces[r.Size] = f;
            }

            ReadFilters();
            var groups = ForceEngine.CollectMembers(_uidoc, _settings)
                .GroupBy(ForceEngine.SizeOf, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, new SizeComparer());

            _sizes.Clear();
            foreach (var g in groups)
            {
                _sizes.Add(new SizeRow
                {
                    Size = g.Key,
                    Count = g.Count(),
                    // Saved values are already formatted, and formatted text re-parses to itself.
                    Entry = _settings.SizeForces.TryGetValue(g.Key, out string f)
                        ? (f.Length == 0 ? ForceFormat.ClearKeyword : f)
                        : ""
                });
            }
        }

        // ---------- preview / apply ----------

        private bool RunPreview()
        {
            string error = ReadUi(out string singleValue);
            if (error != null)
            {
                StatusText.Foreground = Brushes.Firebrick;
                StatusText.Text = error;
                ApplyButton.IsEnabled = false;
                return false;
            }

            _rows = ForceEngine.BuildRows(_uidoc, _settings, singleValue);
            PreviewGrid.ItemsSource = _rows;

            int toUpdate = _rows.Count(r => r.WillUpdate);
            StatusText.Foreground = Brushes.Black;
            StatusText.Text = _rows.Count == 0
                ? "No matching members found. Check the scope, Beams/Braces and family name."
                : $"{_rows.Count} member(s) found, {toUpdate} will be updated.";
            ApplyButton.IsEnabled = toUpdate > 0;
            return true;
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            RefreshSizeList();
            RunPreview();
        }

        private void Method_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading || SinglePanel == null || SizePanel == null) return;
            UpdateMethodPanels();
            RunPreview();
        }

        private void SingleBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_loading || SingleResult == null) return;
            UpdateSingleResult();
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
                var (updated, failed) = ForceEngine.Apply(_uidoc.Document, _rows, _settings);
                _settings.Save();
                RunPreview();
                StatusText.Text = failed == 0
                    ? $"Updated {updated} member(s). Use Undo in Revit to reverse."
                    : $"Updated {updated} member(s); {failed} could not be set.";
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Beam/Brace Force", "The update was not applied.\n\n" + ex.Message);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            if (ReadUi(out _) == null) _settings.Save();
            base.OnClosed(e);
        }

        /// <summary>Sorts W sizes by depth then weight; other shapes (HSS, L, ...) follow alphabetically.</summary>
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
                if (string.IsNullOrEmpty(s) || !s.StartsWith("W", StringComparison.OrdinalIgnoreCase)) return;
                string t = s.ToUpperInvariant().Substring(1).Trim();
                int x = t.IndexOf('X');
                if (x <= 0) return;
                if (!double.TryParse(t.Substring(0, x), NumberStyles.Float, CultureInfo.InvariantCulture, out depth)) depth = double.MaxValue;
                if (!double.TryParse(t.Substring(x + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out weight)) weight = double.MaxValue;
            }
        }
    }
}
