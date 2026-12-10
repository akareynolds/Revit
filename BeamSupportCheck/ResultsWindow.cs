using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BeamSupportCheck
{
    internal enum ResultsAction
    {
        Close,
        SelectFailures,
        SelectCope,
        SelectRow
    }

    /// <summary>Modal results dialog, built in code so there is no XAML to maintain.</summary>
    internal class ResultsWindow : Window
    {
        private readonly DataGrid _grid;
        private readonly List<CheckResult> _all;
        private readonly CheckBox _showPass;
        private readonly TextBlock _status;
        private readonly ViewColorizer _colorizer;
        private readonly string _docTitle;
        private Button _resetColors;
        private CheckBox _colorTooDeep;
        private CheckBox _colorTooShallow;
        private CheckBox _colorCope;

        public ResultsAction Action { get; private set; } = ResultsAction.Close;
        public CheckResult SelectedRow { get; private set; }

        /// <param name="colorizer">Null when the active view cannot take graphic overrides (sheet, schedule, template).</param>
        public ResultsWindow(CheckSummary summary, string docTitle, ViewColorizer colorizer)
        {
            _all = summary.Results;
            _docTitle = docTitle;
            _colorizer = colorizer;

            Title = "Beam Support Depth Check";
            Width = 1100;
            Height = 600;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            int fail = _all.Count(r => r.Status == CheckStatus.Fail);
            int unchecked_ = _all.Count(r => r.Status == CheckStatus.Unchecked);
            int cope = _all.Count(r => r.Status == CheckStatus.Cope);
            int pass = _all.Count(r => r.Status == CheckStatus.Pass);

            var root = new DockPanel { Margin = new Thickness(10) };

            // ---- Header ----
            string text = string.Format(
                "{0} beam(s) checked, {1} supporting relationship(s) found:  {2} fail, {3} cope, {4} unchecked, {5} pass.",
                summary.BeamsConsidered, _all.Count, fail, cope, unchecked_, pass);
            if (summary.CurvedBeamsSkipped > 0)
                text += string.Format("  {0} curved beam(s) were skipped.", summary.CurvedBeamsSkipped);

            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            header.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            header.Children.Add(new TextBlock
            {
                Text = "Rule: the supporting beam must be deeper than the supported beam, or the same nominal depth at a minimum. Same nominal depth is flagged COPE (bottom flange of the supported beam to be coped).",
                Margin = new Thickness(0, 3, 0, 0),
                Foreground = Brushes.DimGray
            });
            _showPass = new CheckBox { Content = "Show passing relationships", Margin = new Thickness(0, 6, 0, 0) };
            _showPass.Checked += (s, e) => Refresh();
            _showPass.Unchecked += (s, e) => Refresh();
            header.Children.Add(_showPass);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // ---- Footer: status line plus two rows of buttons ----
            var footer = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(footer, Dock.Bottom);

            _status = new TextBlock { Margin = new Thickness(0, 0, 0, 6), Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap };
            footer.Children.Add(_status);

            // Row 1: output tools
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };

            var color = new Button
            {
                Content = "Color flagged beams in view",
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(0, 0, 8, 0),
                IsEnabled = (fail > 0 || cope > 0) && colorizer != null,
                ToolTip = colorizer == null
                    ? "The active view is a sheet, schedule or view template and cannot take graphic overrides."
                    : "Red = supported beam too deep. Orange = supporting beam too shallow. Blue = same nominal depth, cope bottom flange."
            };
            color.Click += (s, e) => OnColor();
            tools.Children.Add(color);

            _resetColors = new Button
            {
                Content = "Reset colors",
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(0, 0, 8, 0),
                IsEnabled = colorizer != null && colorizer.HasOverrides
            };
            _resetColors.Click += (s, e) => OnReset();
            tools.Children.Add(_resetColors);

            var export = new Button
            {
                Content = "Export to CSV...",
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(0, 0, 8, 0)
            };
            export.Click += (s, e) => OnExport();
            tools.Children.Add(export);

            footer.Children.Add(tools);

            // Row 2: which colors to apply. Unticking a box while colors are on removes that color.
            var colorChoices = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            colorChoices.Children.Add(new TextBlock
            {
                Text = colorizer != null ? "Colors in \"" + colorizer.ViewName + "\":" : "Colors:",
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brushes.DimGray,
                Margin = new Thickness(0, 0, 10, 0)
            });
            _colorTooDeep = ColorChoice("Red: supported beam too deep", Color.FromRgb(220, 20, 20), fail > 0, colorChoices);
            _colorTooShallow = ColorChoice("Orange: support too shallow", Color.FromRgb(255, 140, 0), fail > 0, colorChoices);
            _colorCope = ColorChoice("Blue: cope", Color.FromRgb(0, 112, 192), cope > 0, colorChoices);
            if (colorizer != null)
                footer.Children.Add(colorChoices);

            // Row 3: selection and close
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var selRow = new Button { Content = "Select and zoom to row", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
            selRow.Click += (s, e) => ChooseRow();
            var selFail = new Button { Content = "Select all failing beams", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0), IsEnabled = fail > 0 };
            selFail.Click += (s, e) => { Action = ResultsAction.SelectFailures; Close(); };
            var selCope = new Button { Content = "Select beams to cope", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0), IsEnabled = cope > 0 };
            selCope.Click += (s, e) => { Action = ResultsAction.SelectCope; Close(); };
            var close = new Button { Content = "Close", Padding = new Thickness(12, 4, 12, 4), IsCancel = true };
            close.Click += (s, e) => Close();
            buttons.Children.Add(selRow);
            buttons.Children.Add(selFail);
            buttons.Children.Add(selCope);
            buttons.Children.Add(close);
            footer.Children.Add(buttons);

            root.Children.Add(footer);

            // ---- Grid ----
            _grid = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                SelectionMode = DataGridSelectionMode.Single,
                CanUserAddRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column
            };
            _grid.Columns.Add(Col("Status", "StatusText", 70));
            _grid.Columns.Add(Col("Level", "Level", 90));
            _grid.Columns.Add(Col("Supported beam", "Supported", 200));
            _grid.Columns.Add(Col("Mark", "SupportedMark", 55));
            _grid.Columns.Add(Col("Id", "SupportedIdText", 80));
            _grid.Columns.Add(Col("Supporting beam", "Supporting", 200));
            _grid.Columns.Add(Col("Mark", "SupportingMark", 55));
            _grid.Columns.Add(Col("Id", "SupportingIdText", 80));
            _grid.Columns.Add(Col("Note", "Note", 260));
            _grid.LoadingRow += (s, e) =>
            {
                var r = e.Row.Item as CheckResult;
                if (r == null) return;
                e.Row.Background = r.Status == CheckStatus.Fail
                    ? new SolidColorBrush(Color.FromRgb(255, 225, 225))
                    : r.Status == CheckStatus.Unchecked
                        ? new SolidColorBrush(Color.FromRgb(255, 245, 210))
                        : r.Status == CheckStatus.Cope
                            ? new SolidColorBrush(Color.FromRgb(220, 235, 250))
                            : Brushes.White;
            };
            _grid.MouseDoubleClick += (s, e) => ChooseRow();
            root.Children.Add(_grid);

            Content = root;
            Refresh();
        }

        // ---- Handlers ----

        private void ChooseRow()
        {
            SelectedRow = _grid.SelectedItem as CheckResult;
            if (SelectedRow == null) return;
            Action = ResultsAction.SelectRow;
            Close();
        }

        private CheckBox ColorChoice(string label, Color swatch, bool hasResults, Panel parent)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new Border
            {
                Width = 10, Height = 10, Margin = new Thickness(0, 0, 4, 0),
                Background = new SolidColorBrush(swatch),
                VerticalAlignment = VerticalAlignment.Center
            });
            content.Children.Add(new TextBlock { Text = label });
            var box = new CheckBox
            {
                Content = content,
                IsChecked = true,
                IsEnabled = hasResults,
                Margin = new Thickness(0, 0, 14, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            box.Checked += (s, e) => OnColorChoiceChanged();
            box.Unchecked += (s, e) => OnColorChoiceChanged();
            parent.Children.Add(box);
            return box;
        }

        private void OnColorChoiceChanged()
        {
            // Only update the view live once colors have been applied; otherwise the boxes
            // just set what the "Color flagged beams" button will do.
            if (_colorizer != null && _colorizer.HasOverrides)
                OnColor();
        }

        private void OnColor()
        {
            try
            {
                int n = _colorizer.Apply(_all, _colorTooDeep.IsChecked == true, _colorTooShallow.IsChecked == true, _colorCope.IsChecked == true);
                _resetColors.IsEnabled = _colorizer.HasOverrides;
                _status.Text = string.Format("Colored {0} beam(s) in \"{1}\".", n, _colorizer.ViewName);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Could not apply the colors to this view.\n\n" + ex.Message +
                    "\n\nIf the view uses a view template that controls visibility/graphics, the overrides may be locked.",
                    Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnReset()
        {
            try
            {
                _colorizer.Reset();
                _resetColors.IsEnabled = false;
                _status.Text = "Colors reset. Beams are back to their previous graphic overrides.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not reset the colors.\n\n" + ex.Message,
                    Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnExport()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export beam support check results",
                Filter = "CSV file (*.csv)|*.csv",
                DefaultExt = ".csv",
                FileName = SafeFileName(string.Format("BeamSupportCheck_{0}_{1:yyyyMMdd}", _docTitle, DateTime.Now))
            };
            if (dlg.ShowDialog(this) != true) return;

            try
            {
                CsvExporter.Write(dlg.FileName, _all);
                _status.Text = string.Format("Exported {0} row(s) to {1}", _all.Count, dlg.FileName);
            }
            catch (IOException ex)
            {
                MessageBox.Show(this,
                    "Could not write the file. If it is open in Excel, close it and try again.\n\n" + ex.Message,
                    Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (UnauthorizedAccessException ex)
            {
                MessageBox.Show(this, "You do not have permission to write to that location.\n\n" + ex.Message,
                    Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Refresh()
        {
            bool showPass = _showPass.IsChecked == true;
            _grid.ItemsSource = _all.Where(r => showPass || r.Status != CheckStatus.Pass).ToList();
        }

        private static string SafeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name;
        }

        private static DataGridTextColumn Col(string header, string path, double width)
        {
            return new DataGridTextColumn
            {
                Header = header,
                Binding = new System.Windows.Data.Binding(path),
                Width = new DataGridLength(width)
            };
        }
    }
}
