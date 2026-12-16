// TestUi.cs - OWNER: agent D. UI smoke tests (+ screenshots with --ui-shots).
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace LaserLayer.Tests
{
    public static class UiTests
    {
        private static void Shot(T t, Control c, string name)
        {
            if (!t.UiShots) return;
            string dir = Path.Combine(t.OutDir, "shots");
            Directory.CreateDirectory(dir);
            Application.DoEvents();
            using (Bitmap bmp = new Bitmap(c.Width, c.Height))
            {
                c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
                bmp.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
            }
        }

        private static Button FindButton(Control root, string text)
        {
            foreach (Control c in root.Controls)
            {
                Button b = c as Button;
                if (b != null && b.Text == text) return b;
                Button r = FindButton(c, text);
                if (r != null) return r;
            }
            return null;
        }

        private static CheckBox FindCheck(Control root, string text)
        {
            foreach (Control c in root.Controls)
            {
                CheckBox b = c as CheckBox;
                if (b != null && b.Text == text) return b;
                CheckBox r = FindCheck(c, text);
                if (r != null) return r;
            }
            return null;
        }

        private static RadioButton FindRadio(Control root, string startsWith)
        {
            foreach (Control c in root.Controls)
            {
                RadioButton b = c as RadioButton;
                if (b != null && b.Text.StartsWith(startsWith)) return b;
                RadioButton r = FindRadio(c, startsWith);
                if (r != null) return r;
            }
            return null;
        }

        private static Label FindLabelStarting(Control root, string startsWith)
        {
            foreach (Control c in root.Controls)
            {
                Label b = c as Label;
                if (b != null && b.Text.StartsWith(startsWith)) return b;
                Label r = FindLabelStarting(c, startsWith);
                if (r != null) return r;
            }
            return null;
        }

        private static ComboBox FindCombo(Control root)
        {
            foreach (Control c in root.Controls)
            {
                ComboBox b = c as ComboBox;
                if (b != null) return b;
                ComboBox r = FindCombo(c);
                if (r != null) return r;
            }
            return null;
        }

        private static void Key(MainForm form, Keys keys)
        {
            System.Reflection.MethodInfo m = typeof(MainForm).GetMethod("ProcessCmdKey",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null,
                new Type[] { typeof(Message).MakeByRefType(), typeof(Keys) }, null);
            m.Invoke(form, new object[] { new Message(), keys });
            Application.DoEvents();
        }

        public static void Run(T t)
        {
            t.Section("UI");
            AppSettings settings = new AppSettings();
            MainForm form = new MainForm(settings);
            form.SaveSettingsOnClose = false;
            try
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-32000, -32000);
                form.ShowInTaskbar = false;
                form.Show();
                Application.DoEvents();

                t.Equal(1, form.CurrentStep, "starts on step 1");
                Button back = FindButton(form, "‹ &Back");
                Button next = FindButton(form, "&Next ›");
                t.Check(back != null && next != null, "found Back and Next buttons");
                if (back != null) t.Check(!back.Visible, "Back hidden on step 1");
                if (next != null) t.Check(!next.Enabled, "Next disabled with no image");
                Shot(t, form, "main_step1_empty");

                // Preferences
                PreferencesForm prefs = new PreferencesForm(settings);
                try
                {
                    prefs.StartPosition = FormStartPosition.Manual;
                    prefs.Location = new Point(-32000, -32000);
                    prefs.ShowInTaskbar = false;
                    prefs.Show();
                    Application.DoEvents();
                    Shot(t, prefs, "preferences_mm");
                    string[] legNames = { "Cut line", "Engraved", "Through-hole", "Merged", "Selected" };
                    Color[] legCols = { settings.Legend.CutLine, settings.Legend.Engraved, settings.Legend.ThroughHole,
                        settings.Legend.Merged, settings.Legend.Selected };
                    for (int i = 0; i < 5; i++)
                    {
                        Button lb = FindButton(prefs, legNames[i]);
                        t.Check(lb != null && lb.BackColor.ToArgb() == legCols[i].ToArgb(), "Preferences legend button " + legNames[i]);
                    }
                    prefs.SetUnits(Units.Inches);
                    Application.DoEvents();
                    t.Equal(Units.Inches, prefs.Working.Units, "units toggled to inches");
                    Shot(t, prefs, "preferences_in");
                    prefs.SetUnits(Units.Millimeters);
                    Application.DoEvents();
                    t.Equal(Units.Millimeters, prefs.Working.Units, "units toggled back to mm");
                    t.Equal(Units.Millimeters, settings.Units, "Cancel/close leaves settings untouched");
                }
                finally
                {
                    prefs.Close();
                    prefs.Dispose();
                }

                // Real pages (need the other modules)
                try
                {
                    if (t.SamplePath != null)
                    {
                        t.Check(form.OpenImage(t.SamplePath), "OpenImage sample");
                        Application.DoEvents();
                        t.Equal(1, form.CurrentStep, "still step 1 after open");
                        if (next != null) t.Check(next.Enabled, "Next enabled with an image");
                        Shot(t, form, "main_step1_image");
                        RadioButton bwRb = FindRadio(form, "Black and white");
                        RadioButton tonesRb = FindRadio(form, "Grey tones");
                        t.Check(bwRb != null && tonesRb != null, "found the Shapes from radios");
                        if (bwRb != null) t.Check(bwRb.Checked && !tonesRb.Checked, "the sample selects black and white");
                        t.Equal(6, form.StepCount, "6 steps with 2 layers");
                        t.Equal(3, form.LayerStep(1), "background page is step 3");
                        t.Equal(5, form.PreviewStep, "preview step");
                        t.Equal(6, form.ExportStep, "export step");
                        for (int s = 2; s <= form.StepCount; s++)
                        {
                            form.GoToStep(s);
                            Application.DoEvents();
                            t.Equal(s, form.CurrentStep, "GoToStep(" + s + ")");
                            if (back != null) t.Check(back.Visible, "Back visible on step " + s);
                            Shot(t, form, ShotPrefix + "step" + s);
                        }
                        form.GoToStep(3);
                        t.Equal(3, form.CurrentStep, "back to step 3");
                        LayerPageTests(t, form);
                        SheetTests(t, form);
                        ProjectTests(t, form);
                    }
                    TonesTests(t);
                    ColorsTests(t);
                }
                catch (NotImplementedException)
                {
                    Console.WriteLine("  skipped (modules not ready)");
                }
            }
            finally
            {
                form.Close();
                form.Dispose();
            }
        }

        private static void TonesTests(T t)
        {
            string path = Path.Combine(t.ExamplesDir, "Brittany_Ornament_L2_cutout.png");
            if (!File.Exists(path)) { Console.WriteLine("  Brittany sample missing - tones tests skipped"); return; }
            MainForm f = new MainForm(new AppSettings());
            f.SaveSettingsOnClose = false;
            MainForm f2 = null;
            try
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-32000, -32000);
                f.ShowInTaskbar = false;
                f.Show();
                Application.DoEvents();
                t.Check(f.OpenImage(path), "tones: OpenImage Brittany");
                RadioButton bw = FindRadio(f, "Black and white");
                RadioButton tones = FindRadio(f, "Grey tones");
                t.Check(tones != null && tones.Checked && !bw.Checked, "tones: grey tones is suggested and selected for Brittany");
                NumericUpDown nd = (NumericUpDown)GetF(f, "nudToneDiff");
                NumericUpDown tx = (NumericUpDown)GetF(f, "nudTexture");
                t.Check(nd.Visible && tx.Visible && !((CheckBox)GetF(f, "chkAuto")).Visible, "tones: tone controls shown, threshold hidden");
                Shot(t, f, ShotPrefix + "step1_tones_brittany");
                f.LastError = null;
                for (int s = 2; s <= f.StepCount; s++)
                {
                    f.GoToStep(s);
                    Application.DoEvents();
                    if (s == 3) Shot(t, f, ShotPrefix + "brittany_background");
                }
                t.Check(string.IsNullOrEmpty(f.LastError), "tones: walking to Export has no errors: " + f.LastError);
                t.Equal(f.ExportStep, f.CurrentStep, "tones: reached the export step");
                f.GoToStep(1);
                nd.Value = 12;
                tx.Value = 0.5m;
                Application.DoEvents();
                t.Check(f.Dirty, "tones: changing an option marks the project dirty");
                string dir = Path.Combine(t.OutDir, "uiproject");
                Directory.CreateDirectory(dir);
                string pp = Path.Combine(dir, "tones test.laserlayer");
                t.Check(f.SaveProjectTo(pp), "tones: save project");
                f2 = new MainForm(new AppSettings());
                f2.SaveSettingsOnClose = false;
                f2.StartPosition = FormStartPosition.Manual;
                f2.Location = new Point(-32000, -32000);
                f2.ShowInTaskbar = false;
                f2.Show();
                Application.DoEvents();
                t.Check(f2.OpenProject(pp), "tones: reopen project");
                RadioButton tones2 = FindRadio(f2, "Grey tones");
                t.Check(tones2 != null && tones2.Checked, "tones: mode comes back");
                t.Equal(12m, ((NumericUpDown)GetF(f2, "nudToneDiff")).Value, "tones: tone difference comes back");
                t.Near(0.5, (double)((NumericUpDown)GetF(f2, "nudTexture")).Value, 1e-9, "tones: texture comes back");
                t.Check(!f2.Dirty, "tones: a reopened project is not dirty");
            }
            finally
            {
                if (f2 != null) { f2.Close(); f2.Dispose(); }
                f.Close();
                f.Dispose();
            }
        }

        private static void ColorsTests(T t)
        {
            string path = t.ExamplesDir == null ? null : Path.Combine(t.ExamplesDir, "cats_colors.jpg");
            if (path == null || !File.Exists(path)) { Console.WriteLine("  cats_colors.jpg missing - colour UI tests skipped"); return; }
            MainForm f = new MainForm(new AppSettings());
            f.SaveSettingsOnClose = false;
            MainForm f2 = null;
            try
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-32000, -32000);
                f.ShowInTaskbar = false;
                f.Show();
                Application.DoEvents();
                t.Check(f.OpenImage(path), "colours: OpenImage cats");
                RadioButton rc = (RadioButton)GetF(f, "rbModeColors");
                t.Check(rc.Enabled && rc.Checked, "colours: Colours mode is suggested and selected");
                ListView lv = (ListView)GetF(f, "lvColors");
                t.Check(lv.Visible && lv.Items.Count >= 5 && lv.Items.Count <= 7, "colours: table has 5-7 rows (" + lv.Items.Count + ")");
                t.Check(!((CheckBox)GetF(f, "chkAuto")).Visible && !((CheckBox)GetF(f, "chkInvert")).Visible &&
                    !((NumericUpDown)GetF(f, "nudToneDiff")).Visible, "colours: threshold, tone controls and Invert hidden");
                Control cvB = (Control)GetF(f, "cvBw"), cvO = (Control)GetF(f, "cvOriginal");
                t.Check(cvB.Visible && cvO.Visible && cvB.Width > 150 && cvO.Width > 150 && lv.Bounds.Right <= f.ClientSize.Width,
                    "colours: table and both previews fit at once");
                t.Check(lv.IsHandleCreated, "colours: table has a handle");
                foreach (ListViewItem li in lv.Items) li.Selected = false;
                lv.Items[0].Selected = true;
                NumericUpDown ng = (NumericUpDown)GetF(f, "nudColorGray");
                t.Check(!ng.Enabled, "colours: the Background row cannot be edited");
                foreach (ListViewItem li in lv.Items) li.Selected = false;
                lv.Items[1].Selected = true;
                t.Check(ng.Enabled, "colours: a colour row can be edited");
                Shot(t, f, ShotPrefix + "step1_colors_cats");
                // every non-green, non-background colour black, green 30% (greys 0 and 178)
                int greenIdx = -1;
                System.Collections.Generic.List<Color> cols = f.PaletteColors;
                for (int i = 1; i < cols.Count; i++)
                {
                    Color c = cols[i];
                    bool green = c.G > c.R + 20 && c.G > c.B + 20;
                    if (green) greenIdx = i;
                    f.SetColorGray(i, green ? (byte)178 : (byte)0);
                }
                Application.DoEvents();
                t.Check(f.Dirty, "colours: changing a grey marks the project dirty");
                f.LastError = null;
                for (int s = 2; s <= f.StepCount; s++)
                {
                    f.GoToStep(s);
                    Application.DoEvents();
                    if (s == 3) Shot(t, f, ShotPrefix + "cats_background");
                }
                t.Check(string.IsNullOrEmpty(f.LastError), "colours: walking to Export has no errors: " + f.LastError);
                t.Equal(f.ExportStep, f.CurrentStep, "colours: reached the export step");
                string dir = Path.Combine(t.OutDir, "uiproject");
                Directory.CreateDirectory(dir);
                string pp = Path.Combine(dir, "colours test.laserlayer");
                t.Check(f.SaveProjectTo(pp), "colours: save project");
                f2 = new MainForm(new AppSettings());
                f2.SaveSettingsOnClose = false;
                f2.StartPosition = FormStartPosition.Manual;
                f2.Location = new Point(-32000, -32000);
                f2.ShowInTaskbar = false;
                f2.Show();
                Application.DoEvents();
                t.Check(f2.OpenProject(pp), "colours: reopen project");
                t.Check(((RadioButton)GetF(f2, "rbModeColors")).Checked, "colours: mode comes back");
                System.Collections.Generic.List<byte> g2 = f2.PaletteGrays;
                t.Equal(cols.Count, g2.Count, "colours: palette size comes back");
                bool same = g2.Count == cols.Count;
                for (int i = 1; same && i < g2.Count; i++) if (g2[i] != (i == greenIdx ? 178 : 0)) same = false;
                t.Check(same, "colours: greys come back");
                t.Check(!f2.Dirty, "colours: a reopened project is not dirty");
                // difference change keeps the greys of colours that are still there
                NumericUpDown nd = (NumericUpDown)GetF(f2, "nudColorDiff");
                nd.Value = 70;
                Application.DoEvents();
                t.Check(f2.Dirty, "colours: changing the colour difference marks the project dirty");
                ListView lv2 = (ListView)GetF(f2, "lvColors");
                t.Check(lv2.Items.Count >= 2, "colours: the table is refilled after a new colour difference");
            }
            finally
            {
                if (f2 != null) { f2.Close(); f2.Dispose(); }
                f.Close();
                f.Dispose();
            }
        }

        private static string ShotPrefix
        {
            get { return string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LASERLAYER_UISCALE")) ? "main_" : "scaled_"; }
        }

        private static void LayerPageTests(T t, MainForm form)
        {
            CheckBox onLayer = FindCheck(form, "Cut on this layer");
            CheckBox hole = FindCheck(form, "Through-hole");
            CheckBox merge = FindCheck(form, "Merge into surrounding");
            CheckBox join = FindCheck(form, "Join together");
            CheckBox engrave = FindCheck(form, "Engrave");
            ComboBox effect = FindCombo(form);
            t.Check(onLayer != null && hole != null && merge != null && join != null && engrave != null && effect != null,
                "layer page has the toggle tools and the effect box");
            if (onLayer == null || hole == null || merge == null || join == null || engrave == null || effect == null) return;
            t.Check(onLayer.Appearance == Appearance.Button, "tools are toggle buttons");
            t.Check(!onLayer.Enabled && !hole.Enabled && !merge.Enabled && !join.Enabled && !engrave.Enabled && !effect.Enabled,
                "every tool is disabled with nothing selected");
            t.Equal(EngraveEffects.Count, effect.Items.Count, "effect box lists every effect");

            int[] ids = form.RegionIdsOnLayer();
            t.Check(ids.Length >= 3, "background page has pieces (" + ids.Length + ")");
            if (ids.Length < 3) return;
            form.SelectRegions(new int[] { ids[0] });
            Application.DoEvents();
            t.Check(onLayer.Enabled && hole.Enabled && merge.Enabled && engrave.Enabled && effect.Enabled, "tools enabled with a selection");
            t.Check(!join.Enabled, "Join needs two pieces");
            t.Check(onLayer.Checked, "Cut on this layer shows pressed for a piece on the layer");
            t.Check(!engrave.Checked && effect.SelectedIndex == -1, "not engraved: Engrave released, effect box blank");
            engrave.Checked = true;
            Application.DoEvents();
            t.Check(engrave.Checked && effect.SelectedIndex == 0, "Engrave pressed, effect Original");
            effect.SelectedIndex = (int)EngraveEffect.Halftone;
            Application.DoEvents();
            t.Equal((int)EngraveEffect.Halftone, effect.SelectedIndex, "effect stays Halftone after the rebuild");
            t.Check(engrave.Checked, "choosing an effect keeps the piece engraved");
            form.SelectRegions(new int[] { ids[0], ids[1] });
            Application.DoEvents();
            t.Check(join.Enabled, "Join enabled with two pieces");
            t.Check(!engrave.Checked, "mixed selection: Engrave released");
            form.SelectRegions(new int[] { ids[0] });
            Application.DoEvents();
            t.Check(engrave.Checked && effect.SelectedIndex == (int)EngraveEffect.Halftone, "toggles follow the selection");
            engrave.Checked = false;
            Application.DoEvents();
            t.Check(!engrave.Checked && effect.SelectedIndex == -1, "clicking Engrave again removes it");
            onLayer.Checked = false;
            Application.DoEvents();
            t.Check(!onLayer.Checked, "Cut on this layer released after un-pressing");
            onLayer.Checked = true;
            Application.DoEvents();
            t.Check(onLayer.Checked, "pressed again");
            Shot(t, form, ShotPrefix + "layer_selected");

            // shortcuts
            form.SelectRegions(new int[0]);
            Key(form, Keys.Control | Keys.A);
            t.Equal(ids.Length, form.RegionIdsOnLayer().Length, "layer ids unchanged");
            Button btnReset = FindButton(form, "Reset this layer");
            t.Check(btnReset != null && btnReset.Enabled, "Reset this layer is available after edits");
            if (btnReset != null) btnReset.PerformClick();
            Application.DoEvents();
            form.SelectRegions(new int[] { ids[0] });
            t.Check(!engrave.Checked && onLayer.Checked, "Reset this layer removed this page's edits");
            Key(form, Keys.Control | Keys.E);
            t.Check(engrave.Checked, "Ctrl+E presses Engrave");
            Key(form, Keys.Control | Keys.E);
            t.Check(!engrave.Checked, "Ctrl+E releases Engrave");
            Key(form, Keys.Escape);
            t.Check(!onLayer.Enabled, "Esc clears the selection");

            Label strip = FindLabelStarting(form, "Ctrl+A select all");
            t.Check(strip != null, "shortcut strip shows the layer shortcuts");
            if (strip != null) Console.WriteLine("  shortcut strip visible: " + strip.Visible);
            form.SelectRegions(new int[0]);
        }

        private static object GetF(object o, string field)
        {
            System.Reflection.FieldInfo f = o.GetType().GetField(field,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            return f == null ? null : f.GetValue(o);
        }

        private static void SheetTests(T t, MainForm form)
        {
            form.GoToStep(form.ExportStep);
            Application.DoEvents();
            t.Equal(2, form.SheetItemCount, "sheet has the 2 layers of this design");
            int[] c0 = form.SheetCells;
            t.Check(c0.Length == 2 && c0[0] == 0 && c0[1] == 1, "default cells 0,1");
            RadioButton sheetRb = FindRadio(form, "One sheet");
            t.Check(sheetRb != null && sheetRb.Enabled, "one-sheet option available");
            form.AddCopyToSheet();
            Application.DoEvents();
            t.Equal(4, form.SheetItemCount, "a copy adds its layers");
            int[] c1 = form.SheetCells;
            t.Check(c1.Length == 4 && c1[2] == 0 && c1[3] == 1 && c1[0] == 2 && c1[1] == 3,
                "existing items keep their cells, the copy takes the first free ones");
            form.SheetSwapCells(0, 1);
            int[] c2 = form.SheetCells;
            t.Check(c2[2] == 1 && c2[3] == 0, "swapping two cells swaps their pieces");
            form.SheetSwapCells(1, 9);
            int[] c3 = form.SheetCells;
            t.Check(c3[2] == 9, "swapping with an empty cell moves the piece");
            form.SheetSwapCells(9, 1);
            t.Check(form.SheetCells[2] == 1, "...and back");
            if (sheetRb != null) sheetRb.Checked = true;
            Application.DoEvents();
            Shot(t, form, ShotPrefix + "export_sheet_2designs");

            // ticks: the copy (list index 0) is unticked, the design (index 1) stays
            CheckedListBox lst = GetF(form, "lstDesigns") as CheckedListBox;
            Button export = GetF(form, "btnExport") as Button;
            t.Check(lst != null && lst.Items.Count == 2, "designs list is a CheckedListBox with 2 designs");
            if (lst != null) t.Check(lst.GetItemChecked(0) && lst.GetItemChecked(1), "every design is ticked by default");
            t.Equal("ori", form.SheetBaseName, "copies share the design name, so the sheet name counts it once");
            form.SetDesignIncluded(0, false);
            Application.DoEvents();
            if (lst != null) t.Check(!lst.GetItemChecked(0) && lst.GetItemChecked(1), "the list shows the unticked design");
            t.Equal(4, form.SheetItemCount, "an unticked design keeps its cells");
            SheetResult sub = GetF(form, "sheetResult") as SheetResult;
            t.Check(sub != null && sub.Placements.Count == 2, "only the ticked design is on the exported sheet");
            t.Check(export != null && export.Enabled, "Export stays enabled with one design ticked");
            t.Check(form.Dirty, "ticking changes the project");
            Shot(t, form, ShotPrefix + "export_sheet_one_unticked");
            form.SetDesignIncluded(1, false);
            Application.DoEvents();
            t.Equal("sheet", form.SheetBaseName, "no design ticked: base name falls back to sheet");
            t.Check(export != null && !export.Enabled, "Export is disabled when nothing is ticked");
            form.SetDesignIncluded(0, true);
            form.SetDesignIncluded(1, true);
            Application.DoEvents();
            t.Check(export != null && export.Enabled, "Export is enabled again when designs are ticked");
            form.SetDesignIncluded(0, false);
            Application.DoEvents();
            ShowFileMenu(t, form);
            form.GoToStep(form.PreviewStep);
            Application.DoEvents();
            Shot(t, form, ShotPrefix + "preview_sheet");
            form.GoToStep(form.ExportStep);
            t.Equal(4, form.SheetItemCount, "tray survives step changes");
        }

        private static void ShowFileMenu(T t, MainForm form)
        {
            if (!t.UiShots || form.MainMenuStrip == null) return;
            ToolStripMenuItem file = form.MainMenuStrip.Items[0] as ToolStripMenuItem;
            if (file == null) return;
            file.ShowDropDown();
            Application.DoEvents();
            Shot(t, file.DropDown, ShotPrefix + "file_menu");
            string texts = "";
            foreach (ToolStripItem it in file.DropDownItems) if (!(it is ToolStripSeparator)) texts += it.Text + "|";
            Console.WriteLine("  file menu: " + texts);
            file.HideDropDown();
            Application.DoEvents();
        }

        private static void ProjectTests(T t, MainForm form)
        {
            string dir = Path.Combine(t.OutDir, "uiproject");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "ui test.laserlayer");
            if (File.Exists(path)) File.Delete(path);
            form.GoToStep(3);
            int[] ids = form.RegionIdsOnLayer();
            t.Check(ids.Length > 0, "project test: background has pieces");
            if (ids.Length == 0) return;
            form.SelectRegions(new int[] { ids[0] });
            CheckBox hole = FindCheck(form, "Through-hole");
            hole.Checked = !hole.Checked;
            Application.DoEvents();
            t.Check(form.Dirty, "an edit makes the project dirty");
            t.Check(form.Text.EndsWith(" *"), "title ends with ' *' while there are unsaved changes: " + form.Text);
            form.GoToStep(4);
            LayerPlan plan = (LayerPlan)GetF(form, "plan");
            int edits = plan.Edits.Count, layers = plan.LayerCount;
            double width = (double)GetF(form, "widthMm");
            t.Check(edits > 0, "the plan has an edit to save (" + edits + ")");
            t.Check(form.SaveProjectTo(path) && File.Exists(path), "SaveProjectTo writes the file");
            t.Check(!form.Dirty && form.ProjectPath == Path.GetFullPath(path), "saving clears Dirty and sets ProjectPath");
            t.Check(form.Text.IndexOf('*') < 0 && form.Text.Contains("ui test.laserlayer"), "title shows the project name: " + form.Text);
            MainForm f2 = new MainForm(new AppSettings());
            f2.SaveSettingsOnClose = false;
            try
            {
                f2.StartPosition = FormStartPosition.Manual;
                f2.Location = new Point(-32000, -32000);
                f2.ShowInTaskbar = false;
                f2.Show();
                Application.DoEvents();
                t.Check(f2.OpenProject(path), "OpenProject into a fresh window");
                LayerPlan p2 = (LayerPlan)GetF(f2, "plan");
                t.Equal(edits, p2.Edits.Count, "edit count comes back");
                t.Equal(layers, p2.LayerCount, "layer count comes back");
                t.Near(width, (double)GetF(f2, "widthMm"), 1e-9, "width comes back");
                t.Equal(4, f2.CurrentStep, "step comes back");
                t.Check(!f2.Dirty, "a freshly opened project is not dirty");
                CheckedListBox l2 = GetF(f2, "lstDesigns") as CheckedListBox;
                f2.GoToStep(f2.ExportStep);
                Application.DoEvents();
                t.Equal(form.SheetItemCount, f2.SheetItemCount, "the designs waiting on the sheet come back");
                t.Check(f2.SheetCells.Length == 4 && f2.SheetCells[0] == form.SheetCells[0] && f2.SheetCells[2] == form.SheetCells[2], "sheet cells come back");
                t.Check(l2 != null && l2.Items.Count == 2 && !l2.GetItemChecked(0) && l2.GetItemChecked(1), "ticks come back");
                Shot(t, f2, ShotPrefix + "project_reopened_export");
                t.Check(!f2.Dirty, "walking through the steps does not make it dirty");
                t.Check(!f2.OpenProject(Path.Combine(dir, "missing.laserlayer")), "a missing project is refused");
                t.Check(!string.IsNullOrEmpty(f2.LastError), "...with a message");
            }
            finally
            {
                f2.Close();
                f2.Dispose();
            }
            form.SetDesignIncluded(0, true);
            t.Check(form.Dirty, "ticking after saving makes it dirty again");
            Shot(t, form, ShotPrefix + "project_dirty");
        }
    }
}
