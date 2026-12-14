// PreferencesForm.cs - OWNER: agent D (UI). Edit > Preferences dialog.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace LaserLayer
{
    public sealed class PreferencesForm : Form
    {
        private readonly AppSettings original;
        private readonly AppSettings work;
        private bool suppress;

        private RadioButton rbMm;
        private RadioButton rbIn;
        private NumericUpDown nudKerf;
        private NumericUpDown nudRes;
        private NumericUpDown nudTiny;
        private Label lblKerf;
        private Label lblRes;
        private Label lblTiny;
        private Button woodButton;
        private NumericUpDown nudSheetW;
        private NumericUpDown nudSheetH;
        private Label lblSheet;
        private TextBox txtFolder;
        private Button[] legendButtons = new Button[5];
        private static readonly string[] LegendNames = { "Cut line", "Engraved", "Through-hole", "Merged", "Selected" };

        public PreferencesForm(AppSettings settings)
        {
            original = settings;
            work = settings.Clone();
            Build();
            LoadValues();
        }

        /// <summary>Test hook: switch the units radio buttons.</summary>
        public void SetUnits(Units u)
        {
            if (u == Units.Inches) rbIn.Checked = true; else rbMm.Checked = true;
        }

        /// <summary>The values currently shown in the dialog (a working copy).</summary>
        public AppSettings Working { get { return work; } }

        private static Label MakeLabel(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(0, UiUtil.S(6), UiUtil.S(10), UiUtil.S(6));
            return l;
        }

        private static NumericUpDown MakeNud()
        {
            NumericUpDown n = new NumericUpDown();
            n.Width = UiUtil.S(100);
            n.Anchor = AnchorStyles.Left;
            return n;
        }

        private void Build()
        {
            Font = UiUtil.UiFont();
            Text = "Preferences";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(UiUtil.S(14));

            TableLayoutPanel t = new TableLayoutPanel();
            t.ColumnCount = 2;
            t.AutoSize = true;
            t.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            t.Dock = DockStyle.Fill;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            // Units
            t.Controls.Add(MakeLabel("Units"));
            FlowLayoutPanel fu = new FlowLayoutPanel();
            fu.AutoSize = true;
            fu.WrapContents = false;
            rbMm = new RadioButton(); rbMm.Text = "Millimetres (mm)"; rbMm.AutoSize = true;
            rbIn = new RadioButton(); rbIn.Text = "Inches (in)"; rbIn.AutoSize = true;
            fu.Controls.Add(rbMm);
            fu.Controls.Add(rbIn);
            t.Controls.Add(fu);

            lblKerf = MakeLabel("Kerf compensation");
            nudKerf = MakeNud();
            t.Controls.Add(lblKerf);
            t.Controls.Add(nudKerf);

            lblRes = MakeLabel("Resolution");
            nudRes = MakeNud();
            t.Controls.Add(lblRes);
            t.Controls.Add(nudRes);

            lblTiny = MakeLabel("Tiny-piece size (0 = never merge)");
            nudTiny = MakeNud();
            t.Controls.Add(lblTiny);
            t.Controls.Add(nudTiny);

            // wood colour
            t.Controls.Add(MakeLabel("Wood colour"));
            woodButton = new Button();
            woodButton.Text = "Choose…";
            woodButton.Width = UiUtil.S(110);
            woodButton.Height = UiUtil.S(30);
            woodButton.UseVisualStyleBackColor = false;
            woodButton.FlatStyle = FlatStyle.Flat;
            woodButton.Anchor = AnchorStyles.Left;
            woodButton.Click += OnColorClick;
            t.Controls.Add(woodButton);

            // legend colours
            t.Controls.Add(MakeLabel("Legend colours"));
            FlowLayoutPanel fl = new FlowLayoutPanel();
            fl.AutoSize = true;
            fl.WrapContents = true;
            fl.MaximumSize = new Size(UiUtil.S(390), 0);
            fl.Margin = new Padding(0);
            for (int i = 0; i < 5; i++)
            {
                Button lb = new Button();
                lb.Text = LegendNames[i];
                lb.Tag = i;
                lb.Size = new Size(UiUtil.S(122), UiUtil.S(28));
                lb.UseVisualStyleBackColor = false;
                lb.FlatStyle = FlatStyle.Flat;
                lb.Click += OnLegendClick;
                legendButtons[i] = lb;
                fl.Controls.Add(lb);
            }
            t.Controls.Add(fl);

            // sheet size
            lblSheet = MakeLabel("Sheet size");
            t.Controls.Add(lblSheet);
            FlowLayoutPanel fs = new FlowLayoutPanel();
            fs.AutoSize = true;
            fs.WrapContents = false;
            nudSheetW = MakeNud();
            nudSheetH = MakeNud();
            Label by = MakeLabel("x");
            by.Margin = new Padding(UiUtil.S(3), UiUtil.S(6), UiUtil.S(3), UiUtil.S(6));
            fs.Controls.Add(nudSheetW);
            fs.Controls.Add(by);
            fs.Controls.Add(nudSheetH);
            t.Controls.Add(fs);

            // folder
            t.Controls.Add(MakeLabel("Default output folder"));
            FlowLayoutPanel ff = new FlowLayoutPanel();
            ff.AutoSize = true;
            ff.WrapContents = false;
            txtFolder = new TextBox();
            txtFolder.ReadOnly = true;
            txtFolder.Width = UiUtil.S(240);
            txtFolder.Anchor = AnchorStyles.Left;
            Button browse = new Button();
            browse.Text = "Browse…";
            browse.AutoSize = true;
            browse.Click += OnBrowse;
            Button next = new Button();
            next.Text = "Next to the image";
            next.AutoSize = true;
            next.Click += delegate { work.DefaultOutputFolder = ""; txtFolder.Text = ""; };
            ff.Controls.Add(txtFolder);
            ff.Controls.Add(browse);
            ff.Controls.Add(next);
            t.Controls.Add(ff);

            // buttons
            FlowLayoutPanel fb = new FlowLayoutPanel();
            fb.AutoSize = true;
            fb.FlowDirection = FlowDirection.RightToLeft;
            fb.Dock = DockStyle.Fill;
            fb.Margin = new Padding(0, UiUtil.S(12), 0, 0);
            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Size = new Size(UiUtil.S(90), UiUtil.S(30));
            Button ok = new Button();
            ok.Text = "OK";
            ok.Size = new Size(UiUtil.S(90), UiUtil.S(30));
            ok.Click += OnOk;
            Button restore = new Button();
            restore.Text = "Restore defaults";
            restore.AutoSize = true;
            restore.MinimumSize = new Size(UiUtil.S(120), UiUtil.S(30));
            restore.Click += OnRestore;
            fb.Controls.Add(cancel);
            fb.Controls.Add(ok);
            fb.Controls.Add(restore);
            t.Controls.Add(fb);
            t.SetColumnSpan(fb, 2);

            Controls.Add(t);
            AcceptButton = ok;
            CancelButton = cancel;

            rbMm.CheckedChanged += OnUnitsChanged;
            rbIn.CheckedChanged += OnUnitsChanged;
            nudKerf.ValueChanged += OnKerfChanged;
            nudRes.ValueChanged += OnResChanged;
            nudTiny.ValueChanged += OnTinyChanged;
            nudSheetW.ValueChanged += OnSheetChanged;
            nudSheetH.ValueChanged += OnSheetChanged;
        }

        private static decimal Clamp(double v, decimal min, decimal max)
        {
            decimal d = (decimal)v;
            if (d < min) d = min;
            if (d > max) d = max;
            return d;
        }

        private void LoadValues()
        {
            suppress = true;
            bool inch = work.Units == Units.Inches;
            rbIn.Checked = inch;
            rbMm.Checked = !inch;
            string u = UnitConv.Suffix(work.Units);

            lblKerf.Text = "Kerf compensation (" + u + ")";
            nudKerf.Minimum = 0;
            if (inch) { nudKerf.DecimalPlaces = 3; nudKerf.Increment = 0.001m; nudKerf.Maximum = 0.080m; }
            else { nudKerf.DecimalPlaces = 2; nudKerf.Increment = 0.01m; nudKerf.Maximum = 2.00m; }
            nudKerf.Value = Clamp(UnitConv.ToDisplay(work.KerfMm, work.Units), nudKerf.Minimum, nudKerf.Maximum);

            if (inch)
            {
                lblRes.Text = "Resolution (DPI)";
                nudRes.DecimalPlaces = 0; nudRes.Increment = 10;
                nudRes.Minimum = 51; nudRes.Maximum = 1016;
                nudRes.Value = Clamp(Math.Round(work.PxPerMm * 25.4), nudRes.Minimum, nudRes.Maximum);
            }
            else
            {
                lblRes.Text = "Resolution (px/mm)";
                nudRes.DecimalPlaces = 1; nudRes.Increment = 0.5m;
                nudRes.Minimum = 2; nudRes.Maximum = 40;
                nudRes.Value = Clamp(work.PxPerMm, nudRes.Minimum, nudRes.Maximum);
            }

            lblTiny.Text = "Tiny-piece size (" + u + "², 0 = never merge)";
            nudTiny.Minimum = 0;
            if (inch) { nudTiny.DecimalPlaces = 4; nudTiny.Increment = 0.0005m; nudTiny.Maximum = 0.155m; }
            else { nudTiny.DecimalPlaces = 1; nudTiny.Increment = 0.5m; nudTiny.Maximum = 100m; }
            nudTiny.Value = Clamp(UnitConv.AreaToDisplay(work.TinyAreaMm2, work.Units), nudTiny.Minimum, nudTiny.Maximum);

            lblSheet.Text = "Sheet size (width x height, " + u + ")";
            foreach (NumericUpDown n in new NumericUpDown[] { nudSheetW, nudSheetH })
            {
                n.Minimum = inch ? 2m : 50m;
                n.Maximum = inch ? 78m : 2000m;
                n.DecimalPlaces = inch ? 3 : 1;
                n.Increment = inch ? 0.5m : 10m;
            }
            nudSheetW.Value = Clamp(UnitConv.ToDisplay(work.SheetWidthMm, work.Units), nudSheetW.Minimum, nudSheetW.Maximum);
            nudSheetH.Value = Clamp(UnitConv.ToDisplay(work.SheetHeightMm, work.Units), nudSheetH.Minimum, nudSheetH.Maximum);
            ApplyColor();
            ApplyLegend();
            txtFolder.Text = work.DefaultOutputFolder ?? "";
            suppress = false;
        }

        private void ApplyColor()
        {
            woodButton.BackColor = work.WoodColor;
            woodButton.ForeColor = UiUtil.TextColorOn(work.WoodColor);
        }

        private static Color LegendColor(LegendColors l, int i)
        {
            switch (i)
            {
                case 0: return l.CutLine;
                case 1: return l.Engraved;
                case 2: return l.ThroughHole;
                case 3: return l.Merged;
                default: return l.Selected;
            }
        }

        private static void SetLegendColor(LegendColors l, int i, Color c)
        {
            switch (i)
            {
                case 0: l.CutLine = c; break;
                case 1: l.Engraved = c; break;
                case 2: l.ThroughHole = c; break;
                case 3: l.Merged = c; break;
                default: l.Selected = c; break;
            }
        }

        private void ApplyLegend()
        {
            if (work.Legend == null) work.Legend = new LegendColors();
            for (int i = 0; i < 5; i++)
            {
                Color c = LegendColor(work.Legend, i);
                legendButtons[i].BackColor = c;
                legendButtons[i].ForeColor = UiUtil.TextColorOn(c);
            }
        }

        private void OnLegendClick(object sender, EventArgs e)
        {
            if (MainForm.Unattended) return;
            int i = (int)((Button)sender).Tag;
            using (ColorDialog cd = new ColorDialog())
            {
                cd.Color = LegendColor(work.Legend, i);
                cd.FullOpen = true;
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    SetLegendColor(work.Legend, i, cd.Color);
                    ApplyLegend();
                }
            }
        }

        private void OnSheetChanged(object sender, EventArgs e)
        {
            if (suppress) return;
            work.SheetWidthMm = UnitConv.FromDisplay((double)nudSheetW.Value, work.Units);
            work.SheetHeightMm = UnitConv.FromDisplay((double)nudSheetH.Value, work.Units);
        }

        private void OnUnitsChanged(object sender, EventArgs e)
        {
            if (suppress) return;
            RadioButton rb = (RadioButton)sender;
            if (!rb.Checked) return;
            work.Units = rbIn.Checked ? Units.Inches : Units.Millimeters;
            LoadValues();
        }

        private void OnKerfChanged(object sender, EventArgs e)
        {
            if (suppress) return;
            work.KerfMm = Math.Max(0, Math.Min(2, UnitConv.FromDisplay((double)nudKerf.Value, work.Units)));
        }

        private void OnResChanged(object sender, EventArgs e)
        {
            if (suppress) return;
            double v = (double)nudRes.Value;
            work.PxPerMm = work.Units == Units.Inches ? Math.Max(2, Math.Min(40, v / 25.4)) : v;
        }

        private void OnTinyChanged(object sender, EventArgs e)
        {
            if (suppress) return;
            work.TinyAreaMm2 = Math.Max(0, Math.Min(100, UnitConv.AreaFromDisplay((double)nudTiny.Value, work.Units)));
        }

        private void OnColorClick(object sender, EventArgs e)
        {
            if (MainForm.Unattended) return;
            using (ColorDialog cd = new ColorDialog())
            {
                cd.Color = work.WoodColor;
                cd.FullOpen = true;
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    work.WoodColor = cd.Color;
                    ApplyColor();
                }
            }
        }

        private void OnBrowse(object sender, EventArgs e)
        {
            if (MainForm.Unattended) return;
            using (FolderBrowserDialog fd = new FolderBrowserDialog())
            {
                fd.Description = "Choose the folder that will contain the <name>_layers folders.";
                if (!string.IsNullOrEmpty(work.DefaultOutputFolder)) fd.SelectedPath = work.DefaultOutputFolder;
                if (fd.ShowDialog(this) == DialogResult.OK)
                {
                    work.DefaultOutputFolder = fd.SelectedPath;
                    txtFolder.Text = fd.SelectedPath;
                }
            }
        }

        private void OnRestore(object sender, EventArgs e)
        {
            AppSettings d = new AppSettings();
            work.Units = d.Units;
            work.KerfMm = d.KerfMm;
            work.PxPerMm = d.PxPerMm;
            work.TinyAreaMm2 = d.TinyAreaMm2;
            work.WoodColor = d.WoodColor;
            work.Legend = d.Legend.Clone();
            work.SheetWidthMm = d.SheetWidthMm;
            work.SheetHeightMm = d.SheetHeightMm;
            work.DefaultOutputFolder = d.DefaultOutputFolder;
            LoadValues();
        }

        private void OnOk(object sender, EventArgs e)
        {
            original.Units = work.Units;
            original.KerfMm = work.KerfMm;
            original.PxPerMm = work.PxPerMm;
            original.TinyAreaMm2 = work.TinyAreaMm2;
            original.WoodColor = work.WoodColor;
            original.Legend = work.Legend.Clone();
            original.SheetWidthMm = work.SheetWidthMm;
            original.SheetHeightMm = work.SheetHeightMm;
            original.DefaultOutputFolder = work.DefaultOutputFolder;
            original.Save();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
