using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace OpeningXLines
{
    public class ViewItem
    {
        public long Id;
        public string Label;
        public bool IsActive;
        public override string ToString() => IsActive ? Label + "   (active view)" : Label;
    }

    public class DialogOptions
    {
        public List<ViewItem> Views = new List<ViewItem>();
        public List<long> CheckedViewIds = new List<long>();
        public List<string> LineStyles = new List<string>();
        public string LineStyle;
        public bool StructuralOnly = true;
        public bool LevelOnly = true;
        public bool SkipExisting = true;
        public int SelectedFloorCount;
        public bool SelectedOnly;
        public decimal MinSizeInches;
    }

    /// <summary>Settings dialog, built in code (no designer file).</summary>
    public class OptionsForm : Form
    {
        private readonly DialogOptions _o;
        private readonly HashSet<long> _checked;
        private bool _filling;

        private readonly TextBox _filter = new TextBox();
        private readonly CheckedListBox _views = new CheckedListBox();
        private readonly ComboBox _style = new ComboBox();
        private readonly CheckBox _structural = new CheckBox();
        private readonly CheckBox _level = new CheckBox();
        private readonly CheckBox _skip = new CheckBox();
        private readonly CheckBox _selected = new CheckBox();
        private readonly NumericUpDown _min = new NumericUpDown();
        private readonly Label _count = new Label();

        public OptionsForm(DialogOptions options)
        {
            _o = options;
            _checked = new HashSet<long>(options.CheckedViewIds);

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Opening X Lines";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(480, 566);
            Font = new Font("Segoe UI", 9F);

            Add(new Label { Text = "Plan views to process:", Location = new Point(12, 12), AutoSize = true });
            _count.Location = new Point(300, 12);
            _count.Size = new Size(168, 18);
            _count.TextAlign = ContentAlignment.TopRight;
            Add(_count);

            Add(new Label { Text = "Filter:", Location = new Point(12, 39), AutoSize = true });
            _filter.Location = new Point(60, 36);
            _filter.Size = new Size(408, 23);
            _filter.TextChanged += (s, e) => FillViews();
            Add(_filter);

            _views.Location = new Point(12, 66);
            _views.Size = new Size(456, 220);
            _views.CheckOnClick = true;
            _views.IntegralHeight = false;
            _views.ItemCheck += OnItemCheck;
            Add(_views);

            Add(MakeButton("Active view only", new Point(12, 292), 130, (s, e) =>
            {
                _checked.Clear();
                foreach (ViewItem v in _o.Views.Where(v => v.IsActive)) _checked.Add(v.Id);
                FillViews();
            }));
            Add(MakeButton("Check all shown", new Point(148, 292), 120, (s, e) =>
            {
                foreach (ViewItem v in _views.Items) _checked.Add(v.Id);
                FillViews();
            }));
            Add(MakeButton("Uncheck all", new Point(274, 292), 100, (s, e) =>
            {
                _checked.Clear();
                FillViews();
            }));

            Add(new Label { Text = "Line style:", Location = new Point(12, 337), AutoSize = true });
            _style.Location = new Point(100, 334);
            _style.Size = new Size(368, 23);
            _style.DropDownStyle = ComboBoxStyle.DropDownList;
            _style.Items.AddRange(_o.LineStyles.Cast<object>().ToArray());
            _style.SelectedItem = _o.LineStyle;
            Add(_style);

            Check(_structural, "Structural floors only", 370, _o.StructuralOnly);
            Check(_level, "Only floors hosted on each view's level", 396, _o.LevelOnly);
            Check(_skip, "Skip openings that already have X lines", 422, _o.SkipExisting);
            Check(_selected, $"Only the floors I selected ({_o.SelectedFloorCount})", 448,
                  _o.SelectedOnly && _o.SelectedFloorCount > 0);
            _selected.Enabled = _o.SelectedFloorCount > 0;

            Add(new Label { Text = "Ignore openings smaller than (in):", Location = new Point(12, 484), AutoSize = true });
            _min.Location = new Point(230, 481);
            _min.Size = new Size(80, 23);
            _min.DecimalPlaces = 1;
            _min.Increment = 1;
            _min.Minimum = 0;
            _min.Maximum = 240;
            _min.Value = Math.Min(Math.Max(_o.MinSizeInches, 0), 240);
            Add(_min);

            var ok = MakeButton("Draw lines", new Point(282, 524), 90, OnOk);
            var cancel = MakeButton("Cancel", new Point(378, 524), 90, null);
            cancel.DialogResult = DialogResult.Cancel;
            Add(ok);
            Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            ResumeLayout(false);
            PerformLayout();

            FillViews();
        }

        private void Add(Control c) => Controls.Add(c);

        private static Button MakeButton(string text, Point at, int width, EventHandler click)
        {
            var b = new Button { Text = text, Location = at, Size = new Size(width, 28) };
            if (click != null) b.Click += click;
            return b;
        }

        private void Check(CheckBox cb, string text, int y, bool value)
        {
            cb.Text = text;
            cb.Location = new Point(12, y);
            cb.Size = new Size(456, 22);
            cb.Checked = value;
            Add(cb);
        }

        private void FillViews()
        {
            _filling = true;
            _views.BeginUpdate();
            _views.Items.Clear();
            string f = _filter.Text.Trim();
            foreach (ViewItem v in _o.Views)
            {
                if (f.Length > 0 && v.Label.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _views.Items.Add(v, _checked.Contains(v.Id));
            }
            _views.EndUpdate();
            _filling = false;
            UpdateCount();
        }

        private void OnItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (_filling) return;
            var v = (ViewItem)_views.Items[e.Index];
            if (e.NewValue == CheckState.Checked) _checked.Add(v.Id);
            else _checked.Remove(v.Id);
            BeginInvoke(new Action(UpdateCount));
        }

        private void UpdateCount() => _count.Text = $"{_checked.Count} checked";

        private void OnOk(object sender, EventArgs e)
        {
            if (_checked.Count == 0)
            {
                MessageBox.Show(this, "Check at least one plan view.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_style.SelectedItem == null)
            {
                MessageBox.Show(this, "Choose a line style.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Keep the views in the dialog's order (by level)
            _o.CheckedViewIds = _o.Views.Where(v => _checked.Contains(v.Id)).Select(v => v.Id).ToList();
            _o.LineStyle = (string)_style.SelectedItem;
            _o.StructuralOnly = _structural.Checked;
            _o.LevelOnly = _level.Checked;
            _o.SkipExisting = _skip.Checked;
            _o.SelectedOnly = _selected.Checked;
            _o.MinSizeInches = _min.Value;

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
