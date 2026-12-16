// TestUiFlow.cs - OWNER: lead (Opus). Drives the real wizard like a user: mouse on the canvas, the per-layer
// pages and their buttons, undo, preview, both export modes, preferences, drag-and-drop. Uses reflection to
// reach private UI state. MainForm.Unattended is set by TestMain, so no dialog ever appears on screen.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace LaserLayer.Tests
{
    public static class UiFlowTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static object Get(object o, string field)
        {
            FieldInfo f = o.GetType().GetField(field, Any);
            if (f == null) throw new MissingFieldException(o.GetType().Name, field);
            return f.GetValue(o);
        }

        private static void Set(object o, string field, object value)
        {
            o.GetType().GetField(field, Any).SetValue(o, value);
        }

        private static object Call(object o, Type declaring, string method, params object[] args)
        {
            Type[] types = new Type[args.Length];
            for (int i = 0; i < args.Length; i++) types[i] = args[i] is Control ? typeof(object) : args[i].GetType();
            MethodInfo m = declaring.GetMethod(method, Any | BindingFlags.DeclaredOnly, null, types, null)
                        ?? declaring.GetMethod(method, Any, null, types, null);
            if (m == null) throw new MissingMethodException(declaring.Name, method);
            return m.Invoke(o, args);
        }

        private static Point ScreenOf(ImageCanvas cv, float ix, float iy)
        {
            PointF p = (PointF)Call(cv, typeof(ImageCanvas), "ToScreen", new PointF(ix, iy));
            return new Point((int)Math.Round(p.X), (int)Math.Round(p.Y));
        }

        private static void Mouse(ImageCanvas cv, string what, Point p)
        {
            MouseEventArgs e = new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0);
            Call(cv, typeof(Control), what, e);
        }

        private static void ClickPixel(ImageCanvas cv, float ix, float iy)
        {
            Point s = ScreenOf(cv, ix, iy);
            Mouse(cv, "OnMouseDown", s);
            Mouse(cv, "OnMouseUp", s);
            Application.DoEvents();
        }

        private static void ClickRegion(ImageCanvas cv, ProcessedSource src, int id)
        {
            Point ip = src.Map.Regions[id].Interior;
            ClickPixel(cv, ip.X + 0.5f, ip.Y + 0.5f);
        }

        private static void LassoRect(ImageCanvas cv, RectangleF r)
        {
            Point a = ScreenOf(cv, r.Left, r.Top), b = ScreenOf(cv, r.Right, r.Top);
            Point c = ScreenOf(cv, r.Right, r.Bottom), d = ScreenOf(cv, r.Left, r.Bottom);
            Mouse(cv, "OnMouseDown", a);
            foreach (Point p in new Point[] { Mid(a, b), b, Mid(b, c), c, Mid(c, d), d, Mid(d, a) })
                Mouse(cv, "OnMouseMove", p);
            Mouse(cv, "OnMouseUp", d);
            Application.DoEvents();
        }

        private static Point Mid(Point a, Point b) { return new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2); }

        /// <summary>Click a toggle tool (CheckBox shown as a button): flips it, which runs its action.</summary>
        private static void Toggle(MainForm form, string box)
        {
            CheckBox c = (CheckBox)Get(form, box);
            c.Checked = !c.Checked;
            Application.DoEvents();
        }

        private static bool Pressed(MainForm form, string box)
        {
            return ((CheckBox)Get(form, box)).Checked;
        }

        private static void Key(MainForm form, Keys keys)
        {
            MethodInfo m = typeof(MainForm).GetMethod("ProcessCmdKey", Any, null,
                new Type[] { typeof(Message).MakeByRefType(), typeof(Keys) }, null);
            Message msg = new Message();
            m.Invoke(form, new object[] { msg, keys });
            Application.DoEvents();
        }

        private static void Press(MainForm form, string button)
        {
            Button b = (Button)Get(form, button);
            b.PerformClick();
            Application.DoEvents();
        }

        private static void Shot(T t, Form form, string name)
        {
            if (!t.UiShots) return;
            Application.DoEvents();
            string dir = Path.Combine(t.OutDir, "shots");
            Directory.CreateDirectory(dir);
            using (Bitmap bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        public static void Run(T t)
        {
            t.Section("UI flow");
            if (t.SamplePath == null) { Console.WriteLine("  (no sample image given)"); return; }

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

                t.Check(form.OpenImage(t.SamplePath), "open sample");
                LayerPlan plan0 = (LayerPlan)Get(form, "plan");
                t.Equal(2, plan0.LayerCount, "defaults to 2 layers (background + layer 1)");
                t.Equal(6, form.StepCount, "Import, Size, Background, Layer 1, Preview, Export");

                // ================= Background page
                form.GoToStep(form.LayerStep(1));
                Application.DoEvents();
                t.Equal(3, form.CurrentStep, "background page is step 3");
                t.Equal(1, (int)Get(form, "curLevel"), "background page shows level 1");
                ProcessedSource src = (ProcessedSource)Get(form, "processed");
                ImageCanvas cv = (ImageCanvas)Get(form, "cvLayers");
                HashSet<int> sel = (HashSet<int>)Get(form, "selection");
                t.Check(cv.AntPaths != null && cv.AntPaths.Count > 0, "background page shows the cut line as marching ants");
                LayerResult lv = (LayerResult)Get(form, "levels");
                t.Check(!lv.LayerHasEngrave[1] && !lv.LayerHasEngrave[2], "nothing engraved by default (plain wood)");

                // keyring hole -> through-hole
                int hole = -1;
                foreach (RegionInfo ri in src.Map.Regions)
                    if (!ri.IsInk && ri.Depth == 2 && ri.Bounds.Bottom < src.CanvasHeightPx * 0.15 &&
                        (hole < 0 || ri.Area > src.Map.Regions[hole].Area)) hole = ri.Id;
                t.Check(hole > 0, "found the keyring hole region");
                ClickRegion(cv, src, hole);
                t.Check(sel.Count == 1 && sel.Contains(hole), "mouse click selects the keyring hole");
                int loopsBefore = cv.AntPaths.Count;
                t.Check(!Pressed(form, "chkHole"), "Through-hole not pressed before");
                Toggle(form, "chkHole");
                t.Check(Pressed(form, "chkHole"), "Through-hole shows pressed for the hole");
                lv = (LayerResult)Get(form, "levels");
                t.Check(lv.RegionHole[hole], "Through-hole marks it");
                t.Check(cv.AntPaths.Count > loopsBefore, "the hole gets its own cut line");

                // engrave the frame (with the deer and trees) on the background
                int frame = src.Map.LabelAt(src.MarginPx + 2, src.CanvasHeightPx / 2);
                for (int x = 0; x < src.CanvasWidthPx && !src.Map.Regions[frame].IsInk; x++) frame = src.Map.LabelAt(x, src.CanvasHeightPx / 2);
                t.Check(src.Map.Regions[frame].IsInk && src.Map.Regions[frame].Depth == 1, "found the frame region");
                ClickPixel(cv, 1, 1);
                t.Equal(0, sel.Count, "click outside the design clears the selection");
                ClickRegion(cv, src, frame);
                t.Check(!Pressed(form, "chkHole") && Pressed(form, "chkOnLayer"), "selecting the frame: Cut on this layer pressed, hole not");
                Toggle(form, "chkEngrave");
                lv = (LayerResult)Get(form, "levels");
                t.Check((lv.RegionEngrave[frame] & 2) != 0 && lv.LayerHasEngrave[1], "Engrave marks the frame on the background");
                t.Check(Pressed(form, "chkEngrave"), "Engrave shows pressed");

                // lasso a tiny merged piece and keep it
                int tiny = -1;
                for (int id = 1; id < lv.RegionTiny.Length; id++)
                    if (lv.RegionTiny[id] && lv.RegionMerged[id] && src.Map.Regions[id].Depth >= 2 && src.Map.Regions[id].Area >= 20) { tiny = id; break; }
                t.Check(tiny > 0, "found a tiny merged piece");
                Rectangle tb = src.Map.Regions[tiny].Bounds;
                LassoRect(cv, new RectangleF(tb.Left - 1.5f, tb.Top - 1.5f, tb.Width + 3f, tb.Height + 3f));
                t.Check(sel.Contains(tiny), "lasso selects the tiny piece");
                t.Check(Pressed(form, "chkMerge"), "Merge shows pressed for an auto-merged tiny piece");
                Toggle(form, "chkMerge");
                t.Check(!Pressed(form, "chkMerge"), "clicking Merge again pops it out");
                lv = (LayerResult)Get(form, "levels");
                t.Check(!lv.RegionMerged[tiny], "Keep as piece un-merges it");
                ClickPixel(cv, 1, 1);
                Shot(t, form, "flow_background_engraved");

                // ================= Layer 1 page (gated: Next from the background page)
                Press(form, "btnNext");
                t.Equal(4, form.CurrentStep, "Next goes to the Layer 1 page");
                t.Equal(2, (int)Get(form, "curLevel"), "Layer 1 page shows level 2");
                t.Equal(0, sel.Count, "selection cleared on a new page");
                lv = (LayerResult)Get(form, "levels");
                t.Check(lv.RegionHole[hole], "through-hole from the background is still a hole on layer 1");

                // join the 2 and the 0 of 2026, then undo
                List<int> digits = new List<int>();
                foreach (RegionInfo ri in src.Map.Regions)
                    if (ri.IsInk && lv.RegionLevel[ri.Id] == 2 && ri.Bounds.Top > src.CanvasHeightPx * 0.8 && !lv.RegionMerged[ri.Id]) digits.Add(ri.Id);
                digits.Sort(delegate(int a, int b) { return src.Map.Regions[a].Bounds.Left.CompareTo(src.Map.Regions[b].Bounds.Left); });
                t.Check(digits.Count >= 2, "found the 2026 digits on layer 1 (" + digits.Count + ")");
                if (digits.Count >= 2)
                {
                    Rectangle u = Rectangle.Union(src.Map.Regions[digits[0]].Bounds, src.Map.Regions[digits[1]].Bounds);
                    LassoRect(cv, new RectangleF(u.Left - 1.5f, u.Top - 1.5f, u.Width + 3f, u.Height + 3f));
                    t.Check(sel.Contains(digits[0]) && sel.Contains(digits[1]), "lasso selects both digits");
                    // the digits sit inside the banner: on layer 1 they are part of the banner piece; join adds a fill
                    Toggle(form, "chkJoin");
                    t.Equal(1, ((LayerPlan)Get(form, "plan")).Joins.Count, "join recorded");
                    t.Check(Pressed(form, "chkJoin"), "Join shows pressed");
                    Press(form, "btnUndo");
                    t.Equal(0, ((LayerPlan)Get(form, "plan")).Joins.Count, "Undo removes the join");
                    t.Check(((LayerResult)Get(form, "levels")).RegionHole[hole], "Undo keeps the earlier through-hole");
                }

                // engrave the fish on layer 1
                int fish = -1;
                foreach (RegionInfo ri in src.Map.Regions)
                    if (ri.IsInk && ri.Depth == 3 && ri.Bounds.Left > src.CanvasWidthPx * 0.55 && (fish < 0 || ri.Area > src.Map.Regions[fish].Area)) fish = ri.Id;
                t.Check(fish > 0, "found the fish");
                ClickRegion(cv, src, fish);
                Toggle(form, "chkEngrave");
                lv = (LayerResult)Get(form, "levels");
                t.Check((lv.RegionEngrave[fish] & 4) != 0 && lv.LayerHasEngrave[2], "Engrave marks the fish on layer 1");
                ComboBox fx = (ComboBox)Get(form, "cboEffect");
                t.Check(fx.Items.Count == EngraveEffects.Count && fx.SelectedIndex == 0, "effect list shows Original for the fish");
                fx.SelectedIndex = (int)EngraveEffect.Halftone;
                Application.DoEvents();
                lv = (LayerResult)Get(form, "levels");
                t.Equal(EngraveEffect.Halftone, lv.RegionEffect[2][fish], "choosing an effect applies it to the selection");
                Control darkRow = (Control)Get(form, "darkRow");
                t.Check(darkRow.Visible, "the darkness slider shows once an effect is chosen");
                form.SetDarkness(60);
                lv = (LayerResult)Get(form, "levels");
                t.Equal(60, lv.RegionDarkness[2][fish], "the darkness slider sets the fish's darkness");
                ClickPixel(cv, 1, 1);
                t.Check(!darkRow.Visible, "the slider hides when nothing engraved is selected");
                ClickRegion(cv, src, fish);
                t.Equal(60, ((TrackBar)Get(form, "trkDark")).Value, "the slider shows the piece's darkness again");
                Shot(t, form, "flow_layer1_engraved");

                // remove a panel from layer 1, then undo
                int panel = src.Map.Regions[fish].ParentId;
                ClickRegion(cv, src, panel);
                t.Check(Pressed(form, "chkOnLayer"), "panel: Cut on this layer pressed");
                Toggle(form, "chkOnLayer");
                t.Equal(1, ((LayerResult)Get(form, "levels")).RegionLevel[panel], "un-pressing Cut on this layer drops the panel to the background");
                Press(form, "btnUndo");
                t.Equal(2, ((LayerResult)Get(form, "levels")).RegionLevel[panel], "Undo puts it back on layer 1");

                // select all on this layer (button and Ctrl+A), clear (button and Esc)
                Press(form, "btnSelAll");
                t.Equal(LayerBuilder.RegionsOnLayer((LayerResult)Get(form, "levels"), 2).Count, sel.Count, "Select all selects every piece of layer 1");
                Press(form, "btnClearSel");
                t.Equal(0, sel.Count, "Clear selection");
                cv.Focus();
                Key(form, Keys.Control | Keys.A);
                t.Equal(LayerBuilder.RegionsOnLayer((LayerResult)Get(form, "levels"), 2).Count, sel.Count, "Ctrl+A selects all");
                Key(form, Keys.Escape);
                t.Equal(0, sel.Count, "Esc clears the selection");
                ClickRegion(cv, src, fish);
                Key(form, Keys.Control | Keys.E);
                t.Check((((LayerResult)Get(form, "levels")).RegionEngrave[fish] & 4) == 0, "Ctrl+E toggles engraving off");
                Key(form, Keys.Control | Keys.E);
                t.Check((((LayerResult)Get(form, "levels")).RegionEngrave[fish] & 4) != 0, "Ctrl+E toggles engraving back on");
                ClickPixel(cv, 1, 1);

                // Reset this layer only touches layer 1's own edits
                LayerPlan pr = LayerBuilder.ClonePlan((LayerPlan)Get(form, "plan"));
                Press(form, "btnResetLayer");
                lv = (LayerResult)Get(form, "levels");
                t.Check((lv.RegionEngrave[fish] & 4) == 0, "Reset this layer removes the fish engraving made here");
                t.Check((lv.RegionEngrave[frame] & 2) != 0 && lv.RegionHole[hole], "...and keeps the background's engraving and hole");
                Press(form, "btnUndo");
                t.Check((((LayerResult)Get(form, "levels")).RegionEngrave[fish] & 4) != 0, "Undo brings the layer's edits back");

                // Help > Keyboard shortcuts lists the shortcuts
                int shortcutItems = 0;
                foreach (ToolStripItem top in form.MainMenuStrip.Items)
                {
                    ToolStripMenuItem mi = top as ToolStripMenuItem;
                    if (mi == null) continue;
                    foreach (ToolStripItem sub in mi.DropDownItems)
                    {
                        ToolStripMenuItem sm = sub as ToolStripMenuItem;
                        if (sm != null && sm.Text.Replace("&", "").IndexOf("Keyboard shortcuts", StringComparison.OrdinalIgnoreCase) >= 0)
                            shortcutItems = sm.DropDownItems.Count;
                    }
                }
                t.Check(shortcutItems >= 8, "Help > Keyboard shortcuts lists the shortcuts (" + shortcutItems + ")");
                t.Equal(settings.Legend.CutLine, cv.AntColor, "ant colour comes from the legend");

                // zoom with the wheel then double-click fits again
                float z0 = (float)Get(cv, "zoom");
                Point centre = new Point(cv.Width / 2, cv.Height / 2);
                Call(cv, typeof(Control), "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, centre.X, centre.Y, 120));
                t.Check((float)Get(cv, "zoom") > z0, "wheel zooms in");
                Call(cv, typeof(Control), "OnMouseDoubleClick", new MouseEventArgs(MouseButtons.Left, 2, centre.X, centre.Y, 0));
                t.Near(z0, (float)Get(cv, "zoom"), 1e-3, "double-click fits again");

                // back to the background page: the through-hole and engraving are still there
                Press(form, "btnBack");
                t.Equal(3, form.CurrentStep, "Back from Layer 1 goes to the background page");
                lv = (LayerResult)Get(form, "levels");
                t.Check(lv.RegionHole[hole] && (lv.RegionEngrave[frame] & 2) != 0, "edits kept when going back");

                // preferences: change resolution on a layer page, edits must survive
                settings.PxPerMm = 6.0;
                Call(form, typeof(MainForm), "ApplyPreferences", 10.0);
                ProcessedSource src2 = (ProcessedSource)Get(form, "processed");
                t.Near(6.0, src2.PxPerMm, 1e-9, "re-processed at the new resolution");
                LayerResult lv2 = (LayerResult)Get(form, "levels");
                int hole2 = LayerBuilder.RegionAtNormalized(src2, LayerBuilder.NormalizePixel(src, src.Map.Regions[hole].Interior));
                t.Check(hole2 > 0 && lv2.RegionHole[hole2], "through-hole survives a resolution change");
                int fish2 = LayerBuilder.RegionAtNormalized(src2, LayerBuilder.NormalizePixel(src, src.Map.Regions[fish].Interior));
                t.Check(fish2 > 0 && (lv2.RegionEngrave[fish2] & 4) != 0, "engraving survives a resolution change");

                // ================= Preview
                form.GoToStep(form.PreviewStep);
                ListBox list = (ListBox)Get(form, "lstPreview");
                ImageCanvas pv = (ImageCanvas)Get(form, "cvPreview");
                t.Check(list.Items.Count >= 4, "preview lists stacked, background, layer 1, sheet (" + list.Items.Count + ")");
                int withAnts = 0;
                for (int i = 0; i < list.Items.Count; i++)
                {
                    list.SelectedIndex = i;
                    Application.DoEvents();
                    t.Check(pv.Image != null, "preview item " + i + " shows a picture");
                    Shot(t, form, "flow_preview_" + i);
                    if (pv.AntPaths != null && pv.AntPaths.Count > 0) withAnts++;
                }
                t.Check(withAnts >= 3, "layer and sheet previews show cut lines as marching ants (" + withAnts + ")");

                // ================= Export: separate files
                form.GoToStep(form.ExportStep);
                LayerResult res = (LayerResult)Get(form, "result");
                string parent = Path.Combine(t.OutDir, "uiexport");
                if (Directory.Exists(parent)) Directory.Delete(parent, true);
                Directory.CreateDirectory(parent);
                ((RadioButton)Get(form, "rbOutLayers")).Checked = true;
                Set(form, "exportParent", parent);
                Press(form, "btnExport");
                string folder = Path.Combine(parent, "original_layers");
                string[] pngs = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.png") : new string[0];
                t.Equal(4, pngs.Length, "separate files: L0 engrave + cutout, L1 engrave + cutout");
                t.Check(File.Exists(Path.Combine(folder, "original_L0_engrave.png")) && File.Exists(Path.Combine(folder, "original_L1_cutout.png")), "L0/L1 file names");
                t.Check(File.Exists(Path.Combine(folder, "original_sizes.txt")), "sizes note written");
                if (File.Exists(Path.Combine(folder, "original_L0_cutout.png")))
                {
                    GrayImage l0 = ImageOps.LoadGray(Path.Combine(folder, "original_L0_cutout.png"));
                    Point ip2 = src2.Map.Regions[hole2].Interior;
                    t.Equal(255, (int)l0[ip2.X, ip2.Y], "keyring hole is cut out of the background");
                    bool pure = true;
                    foreach (byte b in l0.Pixels) if (b != 0 && b != 255) { pure = false; break; }
                    t.Check(pure, "cutout file is solid black/white (for Vectorize)");
                    GrayImage e1 = ImageOps.LoadGray(Path.Combine(folder, "original_L1_engrave.png"));
                    GrayImage built = res.Engraves[2];
                    Rectangle fbx = src2.Map.Regions[fish2].Bounds;
                    bool same = true, dots = false;
                    for (int y = fbx.Top; y < fbx.Bottom && same; y++)
                        for (int x = fbx.Left; x < fbx.Right; x++)
                        {
                            if (e1[x, y] != built[x, y]) { same = false; break; }
                            if (src2.Map.LabelAt(x, y) == fish2 && e1[x, y] == 255) dots = true;
                        }
                    t.Check(same, "engrave file matches the built engraving pixel for pixel");
                    t.Check(dots, "the fish is engraved with the halftone effect (gaps between dots)");
                }

                // ================= Export: one 12 x 12 in sheet
                string parent2 = Path.Combine(t.OutDir, "uiexport_sheet");
                if (Directory.Exists(parent2)) Directory.Delete(parent2, true);
                Directory.CreateDirectory(parent2);
                ((RadioButton)Get(form, "rbOutSheet")).Checked = true;
                Application.DoEvents();
                t.Equal(ExportMode.Sheet, settings.LastExportMode, "sheet choice remembered");
                int before = form.SheetItemCount;
                form.AddCopyToSheet();
                Application.DoEvents();
                t.Equal(before * 2, form.SheetItemCount, "Add a copy of this design doubles the pieces on the sheet");
                int[] cellsBefore = (int[])form.SheetCells.Clone();
                form.SheetSwapCells(0, 3);
                t.Check(form.SheetCells[Array.IndexOf(cellsBefore, 0)] == 3 && form.SheetCells[Array.IndexOf(cellsBefore, 3)] == 0, "swapping two cells");
                Shot(t, form, "flow_export_sheet_two_designs");
                Set(form, "exportParent", parent2);
                t.Equal("ori", form.SheetBaseName, "sheet name = first 3 letters (a copy counts once)");
                Press(form, "btnExport");
                string folder2 = Path.Combine(parent2, "ori_sheet");
                t.Check(File.Exists(Path.Combine(folder2, "ori_sheet_engrave.png")) && File.Exists(Path.Combine(folder2, "ori_sheet_cutout.png")),
                    "sheet export writes ori_sheet_engrave.png and ori_sheet_cutout.png in the ori_sheet folder");
                if (File.Exists(Path.Combine(folder2, "ori_sheet_cutout.png")))
                {
                    using (Bitmap sb = new Bitmap(Path.Combine(folder2, "ori_sheet_cutout.png")))
                    {
                        t.Near(304.8 * 6.0, sb.Width, 1.0, "sheet is 12 in wide at 6 px/mm");
                        t.Near(304.8, sb.Width / (sb.HorizontalResolution / 25.4), 0.5, "sheet DPI makes it 304.8 mm");
                    }
                    string note = File.ReadAllText(Path.Combine(folder2, "ori_sizes.txt"));
                    t.Check(note.Contains("304.8") && note.Contains("engrave file first"), "sheet note gives the sheet size and order");
                }

                // untick the copy: only this design is exported, its cells stay where they were
                int[] cellsKept = (int[])form.SheetCells.Clone();
                form.SetDesignIncluded(0, false);
                Application.DoEvents();
                SheetResult subset = (SheetResult)Get(form, "sheetResult");
                t.Equal(before, subset.Placements.Count, "unticked design is left out of the sheet");
                t.Check(((int[])form.SheetCells).Length == cellsKept.Length && form.SheetCells[0] == cellsKept[0], "cells stay reserved");
                Shot(t, form, "flow_export_sheet_one_ticked");
                form.SetDesignIncluded(1, false);
                Application.DoEvents();
                t.Check(!((Button)Get(form, "btnExport")).Enabled, "Export disabled when no design is ticked");
                form.SetDesignIncluded(0, true);
                form.SetDesignIncluded(1, true);
                Application.DoEvents();
                t.Check(((Button)Get(form, "btnExport")).Enabled, "Export enabled again");

                // ================= Project file: save, change, reopen in a new window
                string proj = Path.Combine(t.OutDir, "flow project.laserlayer");
                if (File.Exists(proj)) File.Delete(proj);
                t.Check(form.Dirty, "unsaved changes are flagged");
                t.Check(form.SaveProjectTo(proj) && File.Exists(proj) && !form.Dirty, "Save project writes the file and clears the flag");
                t.Check(form.Text.IndexOf('*') < 0, "title has no * after saving");
                LayerPlan savedPlan = LayerBuilder.ClonePlan((LayerPlan)Get(form, "plan"));
                int savedStep = form.CurrentStep;
                int savedItems = form.SheetItemCount;
                MainForm f2 = new MainForm(new AppSettings());
                f2.SaveSettingsOnClose = false;
                try
                {
                    f2.StartPosition = FormStartPosition.Manual;
                    f2.Location = new Point(-32000, -32000);
                    f2.ShowInTaskbar = false;
                    f2.Show();
                    Application.DoEvents();
                    t.Check(f2.OpenProject(proj), "Open project");
                    Application.DoEvents();
                    LayerPlan p2 = (LayerPlan)Get(f2, "plan");
                    t.Equal(savedPlan.Edits.Count, p2.Edits.Count, "reopened project has every edit");
                    t.Equal(savedPlan.LayerCount, p2.LayerCount, "reopened layer count");
                    t.Equal(savedStep, f2.CurrentStep, "reopens at the saved step");
                    t.Equal(savedItems, f2.SheetItemCount, "the design waiting on the sheet comes back");
                    t.Check(!f2.Dirty && f2.ProjectPath == Path.GetFullPath(proj), "reopened project is clean and knows its file");
                    LayerResult lr2 = (LayerResult)Get(f2, "levels");
                    ProcessedSource ps2 = (ProcessedSource)Get(f2, "processed");
                    int hole3 = LayerBuilder.RegionAtNormalized(ps2, LayerBuilder.NormalizePixel(src, src.Map.Regions[hole].Interior));
                    t.Check(lr2 != null && hole3 > 0 && lr2.RegionHole[hole3], "the keyring through-hole is still there");
                    t.Check(string.IsNullOrEmpty((string)Get(f2, "LastError")), "no error while reopening: " + Get(f2, "LastError"));
                }
                finally
                {
                    f2.Close();
                    f2.Dispose();
                }

                Label big = (Label)Get(form, "lblSizeBig");
                t.Check(big.Text.Contains("sheet"), "size line talks about the sheet files: " + big.Text);
                Shot(t, form, "flow_export_sheet");
                t.Check(((Button)Get(form, "btnOpenFolder")).Enabled, "Open folder enabled after export");

                // ================= Back, drag-and-drop, remembered values
                Press(form, "btnBack");
                t.Equal(form.PreviewStep, form.CurrentStep, "Back from Export goes to Preview");
                form.GoToStep(1);
                t.Check(!((Button)Get(form, "btnBack")).Visible, "Back hidden on step 1");
                DataObject data = new DataObject(DataFormats.FileDrop, new string[] { t.SamplePath });
                DragEventArgs de = new DragEventArgs(data, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy);
                Call(form, typeof(MainForm), "OnDragEnter", form, de);
                t.Equal(DragDropEffects.Copy, de.Effect, "drag of a .jpg is accepted");
                Call(form, typeof(MainForm), "OnDragDrop", form, de);
                t.Equal(1, form.CurrentStep, "drop opens the image on step 1");
                t.Equal(2, settings.LastLayerCount, "remembered layer count");
                t.Check(string.IsNullOrEmpty((string)Get(form, "LastError")), "no error during the whole run: " + Get(form, "LastError"));
            }
            finally
            {
                form.Close();
                form.Dispose();
            }
            ScaledShots(t);
            BigDesign(t);
        }

        /// <summary>
        /// With LASERLAYER_UISCALE=1.5 (simulated 150% display scaling) and --ui-shots: lay the window out at the
        /// size a maximised window gets on a 1920x1080 screen and save every step.
        /// </summary>
        private static void ScaledShots(T t)
        {
            string env = Environment.GetEnvironmentVariable("LASERLAYER_UISCALE");
            if (!t.UiShots || string.IsNullOrEmpty(env)) return;
            t.Section("UI scaled " + env);
            MainForm form = new MainForm(new AppSettings());
            form.SaveSettingsOnClose = false;
            try
            {
                form.WindowState = FormWindowState.Normal;
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-32000, -32000);
                form.Size = new Size(1920, 1040);
                form.ShowInTaskbar = false;
                form.Show();
                form.Size = new Size(1920, 1040);
                Application.DoEvents();
                t.Check(form.OpenImage(t.SamplePath), "scaled: open sample");
                string dir = Path.Combine(t.OutDir, "shots");
                Directory.CreateDirectory(dir);
                for (int s = 1; s <= form.StepCount; s++)
                {
                    form.GoToStep(s);
                    Application.DoEvents();
                    using (Bitmap bmp = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(Path.Combine(dir, "scaled_step" + s + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    Button next = (Button)Get(form, "btnNext"), back = (Button)Get(form, "btnBack");
                    Button nav = s < form.StepCount ? next : back;
                    Point inForm = form.PointToClient(nav.Parent.PointToScreen(nav.Location));
                    t.Check(inForm.Y + nav.Height <= form.ClientSize.Height, "scaled: step " + s + " nav button inside the window");
                }
            }
            finally
            {
                form.Close();
                form.Dispose();
            }
        }

        /// <summary>
        /// With LASERLAYER_BIGTEST=1: a 4000 px source at 400 mm wide (about 4000 x 4600 px canvas) must go through
        /// every step with the busy window appearing and closing by itself.
        /// </summary>
        private static void BigDesign(T t)
        {
            if (Environment.GetEnvironmentVariable("LASERLAYER_BIGTEST") != "1") return;
            t.Section("UI big design");
            string big = Path.Combine(t.OutDir, "big_source.png");
            GrayImage g = ImageOps.LoadGray(t.SamplePath);
            PngWriter.WriteGray8(big, ImageOps.Resize(g, 4000, (int)Math.Round(4000.0 * g.Height / g.Width)), 300);
            AppSettings settings = new AppSettings();
            settings.LastWidthMm = 400;
            settings.LastLayerCount = 4;
            MainForm form = new MainForm(settings);
            form.SaveSettingsOnClose = false;
            try
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-32000, -32000);
                form.ShowInTaskbar = false;
                form.Show();
                Application.DoEvents();
                t.Timed("big: open 4000 px image", 8000, delegate { t.Check(form.OpenImage(big), "big: open"); });
                t.Timed("big: to the background page (prepare)", 15000, delegate { form.GoToStep(form.LayerStep(1)); });
                t.Timed("big: to export (build)", 30000, delegate { form.GoToStep(form.ExportStep); });
                t.Equal(form.ExportStep, form.CurrentStep, "big: reached the export step");
                string parent = Path.Combine(t.OutDir, "bigexport");
                if (Directory.Exists(parent)) Directory.Delete(parent, true);
                Directory.CreateDirectory(parent);
                ((RadioButton)Get(form, "rbOutLayers")).Checked = true;
                Set(form, "exportParent", parent);
                t.Timed("big: export", 30000, delegate { ((Button)Get(form, "btnExport")).PerformClick(); });
                t.Equal(4, Directory.GetFiles(Path.Combine(parent, "big_source_layers"), "*.png").Length, "big: 4 cutout PNGs written");
                Console.WriteLine("  peak working set: " + (System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64 / (1024 * 1024)) + " MB");
            }
            finally
            {
                form.Close();
                form.Dispose();
            }
        }
    }
}
