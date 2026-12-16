// TestLayers.cs - OWNER: lead (Opus). Pipeline / LayerBuilder / end-to-end tests.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace LaserLayer.Tests
{
    public static class LayerTests
    {
        public static void Run(T t)
        {
            t.Section("Layers synthetic");
            Synthetic(t);
            t.Section("Layers edits");
            Edits(t);
            t.Section("Paper levelling");
            Levelling(t);
            t.Section("Stale files");
            Stale(t);
            t.Section("Toggles and page reset");
            Toggles(t);
            t.Section("Engrave effects");
            Effects(t);
            t.Section("Multi-design sheet");
            MultiSheet(t);
            t.Section("Project files and sheet names");
            ProjectFiles(t);
            t.Section("Grey tones");
            GreyTones(t);
            t.Section("Colours");
            Colours(t);
            t.Section("Contours");
            ContourTests(t);
            t.Section("Layers sample");
            Sample(t);
        }

        private static void Toggles(T t)
        {
            ProcessedSource src = PrepareDesign();
            LayerPlan plan = new LayerPlan();
            plan.LayerCount = 3;
            plan.TinyAreaMm2 = 5.0;
            plan.KerfMm = 0.0;
            int frame = RegionAtSource(src, 25, 25), panel = RegionAtSource(src, 45, 45), square = RegionAtSource(src, 75, 75);
            int dot = RegionAtSource(src, 100, 100), speck = RegionAtSource(src, 50, 50);
            int d1 = RegionAtSource(src, 141, 61), d2 = RegionAtSource(src, 151, 61);
            LayerResult lv = LayerBuilder.BuildLevels(src, plan);

            ToolState none = LayerBuilder.GetToolState(lv, new List<int>(), 2);
            t.Check(none.Count == 0 && !none.AllHole && !none.AllMerged && none.CommonEffect == -1, "empty selection: nothing pressed");
            ToolState st = LayerBuilder.GetToolState(lv, new int[] { speck }, 2);
            t.Check(st.AllMerged && st.AllOnLayer, "auto-merged tiny speck shows Merge pressed");

            // through-hole on / off
            LayerBuilder.SetHole(src, plan, lv, new int[] { dot }, 3, true);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Check(LayerBuilder.GetToolState(lv, new int[] { dot }, 3).AllHole, "Through-hole pressed after on");
            LayerBuilder.SetHole(src, plan, lv, new int[] { dot }, 3, false);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Check(!lv.RegionHole[dot] && lv.RegionLevel[dot] == 3, "Through-hole off restores the automatic level");

            // merge off = keep as piece (tiny), merge on for a big piece
            LayerBuilder.SetMerged(src, plan, lv, new int[] { speck }, 2, false);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Check(!lv.RegionMerged[speck] && lv.RegionLevel[speck] == 3, "Merge off keeps the tiny speck as its own piece");
            LayerBuilder.SetMerged(src, plan, lv, new int[] { speck, square }, 2, true);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Check(LayerBuilder.GetToolState(lv, new int[] { speck, square }, 2).AllMerged, "Merge on for both");
            LayerBuilder.SetMerged(src, plan, lv, new int[] { square }, 2, false);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Check(!lv.RegionMerged[square] && lv.RegionMerged[speck], "Merge off only touches the selected piece");

            // join on / off (off from one member removes the whole join)
            LayerBuilder.SetJoined(src, plan, new List<int>(new int[] { d1 }), 3, true);
            t.Equal(0, plan.Joins.Count, "join needs two pieces");
            LayerBuilder.SetJoined(src, plan, new List<int>(new int[] { d1, d2 }), 3, true);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Check(lv.RegionJoined[d1] && lv.RegionJoined[d2] && LayerBuilder.GetToolState(lv, new int[] { d1, d2 }, 3).AllJoined, "Join pressed for both members");
            LayerBuilder.SetJoined(src, plan, new List<int>(new int[] { d2 }), 3, false);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Check(plan.Joins.Count == 0 && !lv.RegionJoined[d1], "un-join from one member removes the join");

            // cut on this layer
            LayerBuilder.SetOnLayer(src, plan, lv, new int[] { square }, 3, false);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Check(lv.RegionLevel[square] == 2 && !LayerBuilder.GetToolState(lv, new int[] { square }, 3).AllOnLayer, "Cut on this layer off");
            LayerBuilder.SetOnLayer(src, plan, lv, new int[] { square }, 3, true);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Equal(3, lv.RegionLevel[square], "Cut on this layer on");

            // engrave + effect state
            LayerBuilder.SetEffect(src, plan, new int[] { square, d1 }, 3, EngraveEffect.Halftone);
            lv = LayerBuilder.BuildLevels(src, plan);
            st = LayerBuilder.GetToolState(lv, new int[] { square, d1 }, 3);
            t.Check(st.AllEngraved && st.CommonEffect == (int)EngraveEffect.Halftone, "effect sets engraving and shows the common effect");
            LayerBuilder.SetEffect(src, plan, new int[] { d1 }, 3, EngraveEffect.Solid);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Equal(-1, LayerBuilder.GetToolState(lv, new int[] { square, d1 }, 3).CommonEffect, "mixed effects show blank");

            // page reset only removes this page's edits
            LayerBuilder.SetEngrave(src, plan, new int[] { frame }, 1, true);       // page 1
            LayerBuilder.SetHole(src, plan, lv, new int[] { dot }, 2, true);         // page 2
            LayerPlan before = LayerBuilder.ClonePlan(plan);
            LayerBuilder.ResetPage(plan, 2);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Check((lv.RegionEngrave[frame] & 2) != 0, "Reset this layer (layer 1) keeps the background engraving");
            t.Check(!lv.RegionHole[dot], "Reset this layer removes the hole made on that page");
            t.Check(lv.RegionMerged[speck] && !lv.RegionMerged[square], "page-2 merge edits removed, the automatic tiny merge is back");
            t.Check(before.Edits.Count > plan.Edits.Count && before.Edits[0].Page == before.Edits[0].Page, "ClonePlan keeps pages");
            LayerBuilder.ResetPage(plan, 3);
            lv = LayerBuilder.BuildLevels(src, plan);
            t.Check(!lv.LayerHasEngrave[3] && lv.LayerHasEngrave[1], "Reset layer 2 removes its engraving only");
        }

        private static void Effects(T t)
        {
            if (t.SamplePath == null) return;
            GrayImage g = ImageOps.LoadGray(t.SamplePath);
            ProcessedSource src = Pipeline.Prepare(g, ImageOps.OtsuThreshold(g), 80.0, 10.0);
            LayerPlan plan = new LayerPlan();
            plan.LayerCount = 2;
            plan.KerfMm = 0;
            LayerResult lv = LayerBuilder.BuildLevels(src, plan);
            int fish = -1, panel = -1;
            foreach (RegionInfo ri in src.Map.Regions)
            {
                if (ri.IsInk && ri.Depth == 3 && ri.Bounds.Left > src.CanvasWidthPx * 0.55 && (fish < 0 || ri.Area > src.Map.Regions[fish].Area)) fish = ri.Id;
            }
            panel = src.Map.Regions[fish].ParentId;
            int w = src.CanvasWidthPx;
            Rectangle fb = src.Map.Regions[panel].Bounds;
            int tile = 160;
            Bitmap gallery = new Bitmap(tile * 5, (tile + 18) * 3, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            Graphics gg = Graphics.FromImage(gallery);
            gg.Clear(Color.White);
            Font font = new Font("Segoe UI", 8f);
            bool allOk = true;
            for (int e = 0; e < EngraveEffects.Count; e++)
            {
                LayerPlan p = LayerBuilder.ClonePlan(plan);
                LayerBuilder.SetEffect(src, p, new int[] { fish, panel }, 2, (EngraveEffect)e);
                LayerResult r = LayerBuilder.BuildLevels(src, p);
                byte[] m = r.EngraveMaps[2];
                if (m == null) { allOk = false; Console.WriteLine("  effect " + e + " burns nothing"); continue; }
                int fishBurn = 0, panelBurn = 0, fishPx = 0, panelPx = 0, fishStrong = 0, panelStrong = 0;
                for (int i = 0; i < m.Length; i++)
                {
                    int lab = src.Map.Labels[i];
                    if (lab == fish) { fishPx++; if (m[i] < 255) fishBurn++; if (m[i] < 128) fishStrong++; }
                    else if (lab == panel) { panelPx++; if (m[i] < 255) panelBurn++; if (m[i] < 128) panelStrong++; }
                    else if (m[i] != 255 && r.RegionEngrave[lab] == 0 && !r.RegionMerged[lab]) allOk = false;
                }
                EngraveEffect ef = (EngraveEffect)e;
                Console.WriteLine(String.Format("  {0,-22} fish {1}/{2}  panel {3}/{4}", EngraveEffects.Name(ef), fishBurn, fishPx, panelBurn, panelPx));
                // shading effects: strong burns (darker than mid grey) on the dark fish, hardly any on the white panel
                if (EngraveEffects.FollowsShading(ef) && ef != EngraveEffect.Inverted)
                    t.Check(fishStrong > fishPx / 3 && panelStrong < panelPx / 10, EngraveEffects.Name(ef) + ": burns the dark fish, leaves the white panel");
                else if (ef == EngraveEffect.Inverted)
                    t.Check(panelStrong > panelPx / 2 && fishStrong < fishPx / 2, "Inverted: burns the white panel, not the black fish");
                else
                    t.Check(panelBurn > panelPx / 50, EngraveEffects.Name(ef) + ": fill pattern also covers the white panel");
                // gallery tile of the panel area
                using (Bitmap tb = new Bitmap(fb.Width, fb.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                {
                    for (int y = 0; y < fb.Height; y++)
                        for (int x = 0; x < fb.Width; x++)
                        {
                            int i = (fb.Top + y) * w + fb.Left + x;
                            float rr = 227, gc = 199, bb = 154;
                            if (r.LevelMap[i] < 1) { rr = gc = bb = 255; }
                            else StackPreview.Burn(m[i], ref rr, ref gc, ref bb);
                            tb.SetPixel(x, y, Color.FromArgb((int)rr, (int)gc, (int)bb));
                        }
                    int col = e % 5, row = e / 5;
                    float sc = Math.Min(tile / (float)fb.Width, tile / (float)fb.Height);
                    gg.DrawImage(tb, col * tile, row * (tile + 18) + 16, fb.Width * sc, fb.Height * sc);
                    gg.DrawString(EngraveEffects.Name(ef), font, Brushes.Black, col * tile + 2, row * (tile + 18));
                }
            }
            t.Check(allOk, "every effect burns something and only inside engraved pieces");
            gallery.Save(Path.Combine(t.OutDir, "effects_gallery.png"), ImageFormat.Png);
            gg.Dispose(); font.Dispose(); gallery.Dispose();

            // darkness: scales how dark the engraving burns
            LayerPlan pd = LayerBuilder.ClonePlan(plan);
            LayerBuilder.SetEffect(src, pd, new int[] { panel }, 2, EngraveEffect.Solid);
            LayerBuilder.SetDarkness(src, pd, new int[] { panel }, 2, 40);
            LayerBuilder.SetDarkness(src, pd, new int[] { panel }, 2, 50);
            LayerResult rd = LayerBuilder.BuildLevels(src, pd);
            Point pp = src.Map.Regions[panel].Interior;
            t.Equal(128, (int)rd.EngraveMaps[2][pp.Y * w + pp.X], "Solid at 50% darkness burns half (128)");
            int darkEdits = 0;
            foreach (RegionEdit e in pd.Edits) if (e.Kind == EditKind.Darkness) darkEdits++;
            t.Equal(1, darkEdits, "moving the slider again replaces the darkness, no pile-up");
            t.Equal(50, LayerBuilder.GetToolState(rd, new int[] { panel }, 2).CommonDarkness, "tool state shows the darkness");
            LayerPlan pm = LayerBuilder.ClonePlan(pd);
            LayerBuilder.SetEngrave(src, pm, new int[] { fish }, 2, true);
            t.Equal(-1, LayerBuilder.GetToolState(LayerBuilder.BuildLevels(src, pm), new int[] { panel, fish }, 2).CommonDarkness, "mixed darkness shows mixed");
            LayerBuilder.SetDarkness(src, pd, new int[] { panel }, 2, 0);
            rd = LayerBuilder.BuildLevels(src, pd);
            t.Check(rd.EngraveMaps[2] == null || rd.EngraveMaps[2][pp.Y * w + pp.X] == 255, "0% darkness burns nothing");
            DesignRecipe drc = new DesignRecipe(); drc.Name = "d"; drc.SourceGray = g; drc.WidthMm = 80; drc.Plan = pd;
            LaserLayerProject dpr = new LaserLayerProject(); dpr.Current = drc;
            string dpath = Path.Combine(t.OutDir, "darkness.laserlayer");
            ProjectFile.Save(dpath, dpr);
            bool kept = false;
            foreach (RegionEdit e in ProjectFile.Load(dpath).Current.Plan.Edits) if (e.Kind == EditKind.Darkness && e.Strength == 0) kept = true;
            t.Check(kept, "project keeps the darkness");

            // exact values for simple effects
            LayerPlan ps = LayerBuilder.ClonePlan(plan);
            LayerBuilder.SetEffect(src, ps, new int[] { panel }, 2, EngraveEffect.Solid);
            LayerResult rs = LayerBuilder.BuildLevels(src, ps);
            Point pi = src.Map.Regions[panel].Interior;
            t.Equal(0, (int)rs.EngraveMaps[2][pi.Y * w + pi.X], "Solid fill burns the white panel fully");
            LayerBuilder.SetEffect(src, ps, new int[] { panel }, 2, EngraveEffect.HalfShade);
            rs = LayerBuilder.BuildLevels(src, ps);
            t.Equal(128, (int)rs.EngraveMaps[2][pi.Y * w + pi.X], "Half shade = 128");
            LayerBuilder.SetEffect(src, ps, new int[] { panel }, 2, EngraveEffect.Outline);
            rs = LayerBuilder.BuildLevels(src, ps);
            t.Equal(255, (int)rs.EngraveMaps[2][pi.Y * w + pi.X], "Outline leaves the middle of the panel unburned");
            LayerBuilder.SetEffect(src, ps, new int[] { panel }, 2, EngraveEffect.Fade);
            rs = LayerBuilder.BuildLevels(src, ps);
            Rectangle pb = src.Map.Regions[panel].Bounds;
            int topV = 255, botV = 0;
            for (int x = pb.Left; x < pb.Right; x++)
            {
                if (src.Map.Labels[(pb.Top + 2) * w + x] == panel) topV = Math.Min(topV, rs.EngraveMaps[2][(pb.Top + 2) * w + x]);
                if (src.Map.Labels[(pb.Bottom - 3) * w + x] == panel) botV = Math.Max(botV, rs.EngraveMaps[2][(pb.Bottom - 3) * w + x]);
            }
            t.Check(topV < 40 && botV > 200, "Fade: dark at the top, light at the bottom (" + topV + " / " + botV + ")");
            LayerBuilder.SetEffect(src, ps, new int[] { fish }, 2, EngraveEffect.Dither);
            rs = LayerBuilder.BuildLevels(src, ps);
            bool binary = true;
            for (int i = 0; i < w * src.CanvasHeightPx; i++)
                if (src.Map.Labels[i] == fish && rs.EngraveMaps[2][i] != 0 && rs.EngraveMaps[2][i] != 255) binary = false;
            t.Check(binary, "Dither is pure black/white");
            LayerResult full = LayerBuilder.Build(src, ps);
            t.Check(full.Engraves[2] != null && full.Engraves[2].Pixels[pi.Y * w + pi.X] == rs.EngraveMaps[2][pi.Y * w + pi.X], "Build engrave image carries the effects");
        }

        private static void MultiSheet(T t)
        {
            if (t.SamplePath == null) return;
            GrayImage g = ImageOps.LoadGray(t.SamplePath);
            int th = ImageOps.OtsuThreshold(g);
            ProcessedSource a = Pipeline.Prepare(g, th, 80.0, 10.0);           // 84 x 95 mm canvas
            LayerPlan pa = new LayerPlan(); pa.LayerCount = 2;
            LayerResult ra = LayerBuilder.Build(a, pa);
            ProcessedSource b = Pipeline.Prepare(MakeDesign(), 128, 50.0, 6.0); // 54 x 54 mm canvas at another resolution
            LayerPlan pb = new LayerPlan(); pb.LayerCount = 3; pb.TinyAreaMm2 = 0.1;
            LayerResult rb = LayerBuilder.Build(b, pb);

            List<SheetItem> items = SheetBuilder.ItemsFor("Axel", a, ra);
            items.AddRange(SheetBuilder.ItemsFor("Tag", b, rb));
            t.Equal(5, items.Count, "2 + 3 items");
            t.Equal("Tag - Layer 2", items[4].Label, "item label");
            SheetGrid grid = SheetBuilder.Grid(items, 304.8, 304.8, 10.0);
            t.Check(grid.CellWidthPx == a.CanvasWidthPx && grid.CellHeightPx == a.CanvasHeightPx, "cell = the largest canvas");
            t.Equal(9, grid.PerSheet, "3 x 3 cells on 12 x 12 in");

            SheetResult s = SheetBuilder.Build(items, SheetBuilder.DefaultCells(5), 304.8, 304.8, 10.0);
            t.Equal(1, s.SheetCount, "5 pieces fit one sheet");
            t.Equal(5, s.Placements.Count, "5 placements");
            SheetPlacement tag0 = s.Placements[2];
            t.Check(tag0.Label == "Tag - Background" && Math.Abs(tag0.Width - (int)Math.Round(b.CanvasWidthMm * 10.0)) <= 1,
                "the 6 px/mm design is resampled to 10 px/mm");
            Rectangle cell2 = SheetBuilder.CellRect(grid, 2, out th);
            t.Check(tag0.X >= cell2.X && tag0.X + tag0.Width <= cell2.Right && tag0.Y > cell2.Y, "smaller piece centred in its cell");
            bool pure = true;
            foreach (byte v in s.CutSheets[0].Pixels) if (v != 0 && v != 255) { pure = false; break; }
            t.Check(pure, "multi-design cut sheet is pure black/white");

            // user-chosen cells: Tag background into cell 8, Axel layer 1 onto sheet 2
            int[] cells = SheetBuilder.DefaultCells(5);
            cells[2] = 8; cells[1] = 12;
            SheetResult s2 = SheetBuilder.Build(items, cells, 304.8, 304.8, 10.0);
            t.Equal(2, s2.SheetCount, "a piece in cell 12 makes a second sheet");
            SheetPlacement moved = null;
            foreach (SheetPlacement pl in s2.Placements) if (pl.Item == 1) moved = pl;
            t.Check(moved != null && moved.Sheet == 1 && moved.Cell == 12, "Axel layer 1 is on sheet 2");
            cells[3] = -1;
            t.Equal(4, SheetBuilder.Build(items, cells, 304.8, 304.8, 10.0).Placements.Count, "cell -1 leaves a piece off");
            bool clash = false;
            try { cells[3] = 8; SheetBuilder.Build(items, cells, 304.8, 304.8, 10.0); }
            catch (ArgumentException) { clash = true; }
            t.Check(clash, "two pieces in one cell are refused");
        }

        private static void ProjectFiles(T t)
        {
            // sheet names
            t.Equal("ori", Exporter.SheetBaseName(new string[] { "original" }), "one design -> first 3 letters");
            t.Equal("ori-Axe", Exporter.SheetBaseName(new string[] { "original", "Axel", "original" }), "designs joined, copies once");
            t.Equal("ab-My_", Exporter.SheetBaseName(new string[] { "ab", "My Art" }), "short names whole, unsafe chars replaced");
            t.Equal("sheet", Exporter.SheetBaseName(new string[0]), "no designs -> sheet");
            t.Equal(@"C:\x\ori-Axe_sheet", Exporter.SheetOutputFolderFor(@"C:\x\original.jpg", "", "ori-Axe"), "sheet folder next to the image");
            t.Equal(@"D:\out\ori_sheet", Exporter.SheetOutputFolderFor(@"C:\x\original.jpg", @"D:\out", "ori"), "sheet folder in the default folder");

            // a project with a current design (all kinds of edits) and a tray design
            DesignRecipe cur = new DesignRecipe();
            cur.Name = "design";
            cur.SourcePath = @"C:\somewhere\design.png";
            cur.SourceGray = MakeDesign();
            cur.Invert = false;
            cur.AutoThreshold = false;
            cur.Threshold = 120;
            cur.WidthMm = 160.0;
            cur.Plan.LayerCount = 3;
            cur.Plan.KerfMm = 0.15;
            cur.Plan.TinyAreaMm2 = 5.0;
            ProcessedSource src = Pipeline.Prepare(cur.SourceGray, 120, 160.0, 1.0);
            LayerResult lv = LayerBuilder.BuildLevels(src, cur.Plan);
            int dot = RegionAtSource(src, 100, 100), square = RegionAtSource(src, 75, 75), speck = RegionAtSource(src, 50, 50);
            int d1 = RegionAtSource(src, 141, 61), d2 = RegionAtSource(src, 151, 61), frame = RegionAtSource(src, 25, 25);
            LayerBuilder.SetHole(src, cur.Plan, lv, new int[] { dot }, 1, true);
            LayerBuilder.SetMerged(src, cur.Plan, lv, new int[] { speck }, 2, false);
            LayerBuilder.SetJoined(src, cur.Plan, new List<int>(new int[] { d1, d2 }), 3, true);
            LayerBuilder.SetEngrave(src, cur.Plan, new int[] { frame }, 1, true);
            LayerBuilder.SetEffect(src, cur.Plan, new int[] { square }, 3, EngraveEffect.ContourRings);

            DesignRecipe tray = new DesignRecipe();
            tray.Name = "Axel";
            tray.SourceGray = ImageOps.Invert(MakeDesign());
            tray.Invert = true;
            tray.WidthMm = 50.0;
            tray.Plan.LayerCount = 2;

            LaserLayerProject p = new LaserLayerProject();
            p.Current = cur;
            p.Tray.Add(tray);
            p.SheetCells = new int[] { 3, 0, 1, 2, 4 };
            p.SheetInclude = new bool[] { false, true };
            p.ExportMode = ExportMode.Sheet;
            p.Step = 4;
            p.PxPerMm = 1.0;

            string path = Path.Combine(t.OutDir, "test project.laserlayer");
            ProjectFile.Save(path, p);
            t.Check(File.Exists(path) && !File.Exists(path + ".tmp"), "project saved (no temp file left)");
            LaserLayerProject q = ProjectFile.Load(path);
            t.Equal("design", q.Current.Name, "current design name");
            t.Equal(@"C:\somewhere\design.png", q.Current.SourcePath, "source path");
            t.Check(!q.Current.AutoThreshold && q.Current.Threshold == 120 && q.Current.WidthMm == 160.0, "threshold and width");
            t.Check(q.Current.Plan.LayerCount == 3 && q.Current.Plan.KerfMm == 0.15 && q.Current.Plan.TinyAreaMm2 == 5.0, "plan settings");
            t.Equal(cur.Plan.Edits.Count, q.Current.Plan.Edits.Count, "every edit saved");
            t.Equal(1, q.Current.Plan.Joins.Count, "join saved");
            t.Equal(2, q.Current.Plan.Joins[0].Members.Count, "join members saved");
            bool samePixels = q.Current.SourceGray.Width == cur.SourceGray.Width;
            for (int i = 0; samePixels && i < cur.SourceGray.Pixels.Length; i++) if (cur.SourceGray.Pixels[i] != q.Current.SourceGray.Pixels[i]) samePixels = false;
            t.Check(samePixels, "embedded image is lossless");
            t.Check(q.Tray.Count == 1 && q.Tray[0].Name == "Axel" && q.Tray[0].Invert && q.Tray[0].Plan.LayerCount == 2, "tray design saved");
            t.Check(q.SheetCells != null && q.SheetCells.Length == 5 && q.SheetCells[0] == 3, "sheet cells saved");
            t.Check(q.SheetInclude != null && !q.SheetInclude[0] && q.SheetInclude[1], "design ticks saved");
            t.Check(q.ExportMode == ExportMode.Sheet && q.Step == 4, "export mode and step saved");

            // rebuilding from the loaded recipe gives the same layers as the original
            GrayImage wg; int th; ProcessedSource s1, s2; LayerResult r1, r2;
            ProjectFile.Rebuild(cur, 1.0, out wg, out th, out s1, out r1);
            ProjectFile.Rebuild(q.Current, 1.0, out wg, out th, out s2, out r2);
            bool sameOut = r1.LayerCount == r2.LayerCount;
            for (int k = 1; sameOut && k <= r1.LayerCount; k++)
            {
                for (int i = 0; i < r1.Cutouts[k].Pixels.Length; i++) if (r1.Cutouts[k].Pixels[i] != r2.Cutouts[k].Pixels[i]) { sameOut = false; break; }
                bool e1 = r1.Engraves[k] != null, e2 = r2.Engraves[k] != null;
                if (e1 != e2) sameOut = false;
                else if (e1) for (int i = 0; i < r1.Engraves[k].Pixels.Length; i++) if (r1.Engraves[k].Pixels[i] != r2.Engraves[k].Pixels[i]) { sameOut = false; break; }
            }
            t.Check(sameOut, "a reopened project builds exactly the same files");
            t.Check(r2.RegionHole[dot] && r2.RegionJoined[d1] && (r2.RegionEngrave[frame] & 2) != 0 && r2.RegionEffect[3][square] == EngraveEffect.ContourRings,
                "hole, join, engraving and effect all come back");
            ProcessedSource s3; LayerResult r3;
            ProjectFile.Rebuild(q.Current, 2.0, out wg, out th, out s3, out r3);
            int dot3 = LayerBuilder.RegionAtNormalized(s3, LayerBuilder.NormalizePixel(s1, s1.Map.Regions[dot].Interior));
            t.Check(dot3 > 0 && r3.RegionHole[dot3], "a project reopened at another resolution keeps its edits");

            // bad files
            string notXml = Path.Combine(t.OutDir, "bad1.laserlayer");
            File.WriteAllText(notXml, "hello");
            string otherXml = Path.Combine(t.OutDir, "bad2.laserlayer");
            File.WriteAllText(otherXml, "<Something/>");
            string newer = Path.Combine(t.OutDir, "bad3.laserlayer");
            File.WriteAllText(newer, "<LaserLayerProject version=\"99\"/>");
            string dtd = Path.Combine(t.OutDir, "bad4.laserlayer");
            File.WriteAllText(dtd, "<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///c:/windows/win.ini\">]><LaserLayerProject version=\"1\">&e;</LaserLayerProject>");
            foreach (string bad in new string[] { notXml, otherXml, newer, dtd, Path.Combine(t.OutDir, "missing.laserlayer") })
            {
                bool rejected = false;
                try { ProjectFile.Load(bad); }
                catch (InvalidDataException ex) { rejected = ex.Message.Length > 0; }
                t.Check(rejected, "rejected with a message: " + Path.GetFileName(bad));
            }
        }

        /// <summary>200 x 200, background 130: A (tone 84) with a 1 px dither patch, B (120) touching A, C (200)
        /// inside A, D a soft gradient 150..190, and a 5 px dark line inside B.</summary>
        private static GrayImage MakeToneDesign()
        {
            GrayImage g = GrayImage.Filled(200, 200, 130);
            FillRect(g, 20, 20, 99, 99, 84);
            for (int y = 30; y < 50; y++) for (int x = 30; x < 50; x++) if (((x + y) & 1) == 0) g[x, y] = 40;   // dither
            FillRect(g, 100, 20, 179, 99, 120);
            FillRect(g, 55, 65, 79, 89, 200);
            FillRect(g, 130, 40, 134, 89, 60);                                                                  // thin line
            for (int y = 120; y < 180; y++) for (int x = 20; x < 180; x++) g[x, y] = (byte)(150 + (x - 20) * 40 / 160);
            return g;
        }

        private static void GreyTones(T t)
        {
            GrayImage g = MakeToneDesign();
            t.Equal(ShapeMode.Tones, ToneSegmenter.SuggestMode(g), "multi-tone image suggests grey tones");
            t.Equal(130, (int)ToneSegmenter.BackgroundTone(g), "background tone from the border");
            t.Equal(new Rectangle(20, 20, 160, 160), Pipeline.DesignBoundsTones(g, new ToneOptions()), "design bounds = everything not background");
            ProcessedSource src = null;
            t.Timed("PrepareTones 160 x 160 px", 3000, delegate { src = Pipeline.PrepareTones(g, new ToneOptions(), 16.0, 10.0); });
            int m = src.MarginPx;
            Func<int, int, int> lab = delegate(int sx, int sy) { return src.Map.LabelAt(sx - 20 + m, sy - 20 + m); };
            int a = lab(25, 25), b = lab(170, 25), c = lab(65, 75), d1 = lab(25, 150), d2 = lab(175, 150), line = lab(132, 60), dith = lab(40, 40);
            t.Equal(0, src.Map.LabelAt(1, 1), "region 0 is the background");
            t.Check(a > 0 && b > 0 && a != b, "touching shapes of different tones are separate shapes");
            t.Equal(a, dith, "the dithered patch is part of its shape");
            t.Check(c > 0 && c != a && src.Map.Regions[c].ParentId == a, "a shape inside another is its child");
            t.Check(src.Map.Regions[a].Depth == 1 && src.Map.Regions[b].Depth == 1 && src.Map.Regions[c].Depth == 2, "depths");
            t.Check(d1 > 0 && d1 == d2, "a softly shaded shape is one shape");
            t.Check(line > 0 && line != b && src.Map.Regions[line].MaxWidthPx < 8, "the thin line is found and measured as thin");
            t.Near(84, src.Map.Regions[a].Tone, 3, "shape tone");
            LayerPlan plan = new LayerPlan();
            plan.LayerCount = 3;
            LayerResult r = LayerBuilder.Build(src, plan);
            t.Check(r.RegionMerged[line] && r.RegionLevel[line] == r.RegionLevel[b], "the line drawing is merged into its shape (detail, not a piece)");
            t.Check(r.RegionLevel[c] == 2 && r.RegionLevel[a] == 1, "the inner shape sits one layer up");
            LayerBuilder.SetEngrave(src, plan, new int[] { a }, 1, true);
            r = LayerBuilder.Build(src, plan);
            t.Equal(40, (int)r.Engraves[1][40 - 20 + m, 40 - 20 + m] / 1, "engraving keeps the original dither pixels");
            CheckInvariants(t, src, r, "grey tones");

            // project round trip keeps the mode and options
            DesignRecipe rec = new DesignRecipe();
            rec.Name = "tones"; rec.SourceGray = g; rec.WidthMm = 16.0; rec.Mode = ShapeMode.Tones;
            rec.Tones.ToneDifference = 10; rec.Tones.TextureMm = 0.25; rec.Plan = plan;
            LaserLayerProject pr = new LaserLayerProject();
            pr.Current = rec;
            string path = Path.Combine(t.OutDir, "tones.laserlayer");
            ProjectFile.Save(path, pr);
            LaserLayerProject back = ProjectFile.Load(path);
            t.Check(back.Current.Mode == ShapeMode.Tones && back.Current.Tones.ToneDifference == 10 && back.Current.Tones.TextureMm == 0.25,
                "project keeps the grey-tones mode and options");
            t.Equal(ShapeMode.BlackWhite, ImageOps.LoadGray(t.SamplePath ?? path) != null && t.SamplePath != null
                ? ToneSegmenter.SuggestMode(ImageOps.LoadGray(t.SamplePath)) : ShapeMode.BlackWhite, "the black-and-white sample suggests black and white");

            // the Brittany example (grey tones touching, a dithered letter), if present
            string brit = t.ExamplesDir != null ? Path.Combine(t.ExamplesDir, "Brittany_Ornament_L2_cutout.png") : null;
            if (brit == null || !File.Exists(brit)) { Console.WriteLine("  (Brittany example not present)"); return; }
            GrayImage bg = ImageOps.LoadGray(brit);
            t.Equal(ShapeMode.Tones, ToneSegmenter.SuggestMode(bg), "Brittany suggests grey tones");
            ToneOptions o = new ToneOptions();
            Rectangle bb = Pipeline.DesignBoundsTones(bg, o);
            ProcessedSource bs = null;
            t.Timed("PrepareTones Brittany 80 mm", 4000, delegate { bs = Pipeline.PrepareTones(bg, o, 80.0, 10.0); });
            double sc = (bs.CanvasWidthPx - 2 * bs.MarginPx) / (double)bb.Width;
            Func<int, int, int> bl = delegate(int nx, int ny)
            {
                return bs.Map.LabelAt((int)((nx - bb.X) * sc) + bs.MarginPx, (int)((ny - bb.Y) * sc) + bs.MarginPx);
            };
            int baby = bl(520, 620), babyHead = bl(250, 330), heart = bl(700, 250), smallHeart = bl(415, 505);
            Console.WriteLine(String.Format("  Brittany: {0} regions, max depth {1}; baby tone {2}, heart {3}, small heart {4}",
                bs.Map.Regions.Count, bs.Map.MaxDepth, bs.Map.Regions[baby].Tone, bs.Map.Regions[heart].Tone, bs.Map.Regions[smallHeart].Tone));
            t.Check(baby > 0 && baby == babyHead, "the baby's body and head are one shape");
            t.Check(heart > 0 && baby != heart, "the baby and the dark heart behind it are separate shapes");
            t.Check(smallHeart > 0 && smallHeart != baby, "the small heart on the baby is its own shape");
            int[] bLetter = { bl(275, 745), bl(283, 760), bl(290, 790), bl(300, 770), bl(310, 750) };
            bool oneB = true;
            foreach (int id in bLetter) if (id != bLetter[0] || id <= 0) oneB = false;
            t.Check(oneB, "the shaded, glowing B is one shape (" + string.Join(",", Array.ConvertAll(bLetter, delegate(int v) { return v.ToString(); })) + ")");
            LayerPlan bp = new LayerPlan();
            bp.LayerCount = 3;
            LayerResult br = LayerBuilder.Build(bs, bp);
            CheckInvariants(t, bs, br, "Brittany");
            using (Bitmap pv = ToneSegmenter.RenderPreview(bg, o, 929 / 80.0)) pv.Save(Path.Combine(t.OutDir, "brittany_shapes.png"), ImageFormat.Png);
            for (int k = 1; k <= 3; k++)
                using (Bitmap pg = LayerOverlay.RenderPage(bs, br, k, null, new AppSettings().WoodColor))
                    pg.Save(Path.Combine(t.OutDir, "brittany_layer" + (k - 1) + ".png"), ImageFormat.Png);
        }

        private static void FillColor(ColorImage img, int x0, int y0, int x1, int y1, Color c)
        {
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = (y * img.Width + x) * 3;
                    img.Rgb[i] = c.R; img.Rgb[i + 1] = c.G; img.Rgb[i + 2] = c.B;
                }
        }

        private static void Colours(T t)
        {
            // white background, blue frame, green panel inside, yellow and red patches on the green (touching)
            ColorImage img = new ColorImage(200, 200);
            FillColor(img, 0, 0, 199, 199, Color.White);
            FillColor(img, 20, 20, 179, 179, Color.FromArgb(40, 30, 230));
            FillColor(img, 35, 35, 164, 164, Color.FromArgb(30, 240, 60));
            FillColor(img, 60, 60, 99, 99, Color.FromArgb(250, 240, 20));
            FillColor(img, 100, 60, 139, 99, Color.FromArgb(240, 20, 20));
            // a soft anti-aliased edge between blue and white along the left side (blend colours)
            for (int y = 20; y < 180; y++) { FillColor(img, 18, y, 18, y, Color.FromArgb(150, 140, 245)); FillColor(img, 19, y, 19, y, Color.FromArgb(95, 85, 238)); }
            t.Check(ColorSegmenter.HasColor(img), "a coloured image is detected as colour");
            List<ColorEntry> pal = ColorSegmenter.FindPalette(img, 60);
            t.Equal(5, pal.Count, "palette = white, blue, green, yellow, red (edge blends left out)");
            t.Equal(Color.White.ToArgb() & 0xF0F0F0, pal[0].Color.ToArgb() & 0xF0F0F0, "background colour first");
            ColorOptions o = new ColorOptions();
            o.Palette = pal;
            int yellow = -1, blue = -1, red = -1, green = -1;
            for (int i = 0; i < pal.Count; i++)
            {
                Color c = pal[i].Color;
                if (c.R > 200 && c.G > 200 && c.B < 100) yellow = i;
                else if (c.B > 180 && c.R < 100) blue = i;
                else if (c.R > 200 && c.G < 100) red = i;
                else if (c.G > 180 && c.R < 100) green = i;
            }
            t.Check(yellow > 0 && blue > 0 && red > 0 && green > 0, "found yellow, blue, red and green");
            if (yellow < 0 || blue < 0 || red < 0 || green < 0) return;
            // the user's choice: yellow and blue black, red black too, green 30% grey
            pal[yellow].Gray = 0; pal[blue].Gray = 0; pal[red].Gray = 0; pal[green].Gray = (byte)Math.Round(255 * 0.7);
            ProcessedSource src = Pipeline.PrepareColors(img, o, 18.0, 10.0);
            int m = src.MarginPx;
            Func<int, int, int> lab = delegate(int sx, int sy) { return src.Map.LabelAt(sx - 18 + m, sy - 18 + m); };
            int ry = lab(80, 80), rr = lab(120, 80), rg = lab(50, 50), rb = lab(25, 100);
            t.Check(ry > 0 && rr > 0 && ry != rr, "yellow and red touch and have the same grey, yet are separate shapes");
            t.Check(rg > 0 && ry != rg && rb != rg && rb > 0, "green and blue are their own shapes");
            t.Equal(0, (int)src.Map.Regions[ry].Tone, "yellow region engraves as black");
            t.Equal((int)pal[green].Gray, (int)src.Map.Regions[rg].Tone, "green engraves as the chosen 30% grey");
            t.Check(src.Map.Regions[ry].ParentId == rg && src.Map.Regions[rg].Depth == 2, "patches sit on the green panel, which sits on the blue frame");
            LayerPlan plan = new LayerPlan(); plan.LayerCount = 3;
            LayerBuilder.SetEngrave(src, plan, new int[] { rg, ry }, 2, true);
            LayerResult r = LayerBuilder.Build(src, plan);
            t.Equal((int)pal[green].Gray, (int)r.Engraves[2][50 - 18 + m, 50 - 18 + m], "engraving burns the chosen grey");
            CheckInvariants(t, src, r, "colours");
            // project round trip with the colour image and the greys
            DesignRecipe rec = new DesignRecipe();
            rec.Name = "col"; rec.SourceGray = ColorSegmenter.ToGray(img); rec.SourceColor = img; rec.Mode = ShapeMode.Colors;
            rec.Colors = o; rec.WidthMm = 18.0; rec.Plan = plan;
            LaserLayerProject pr = new LaserLayerProject(); pr.Current = rec;
            string path = Path.Combine(t.OutDir, "colours.laserlayer");
            ProjectFile.Save(path, pr);
            DesignRecipe back = ProjectFile.Load(path).Current;
            t.Check(back.Mode == ShapeMode.Colors && back.SourceColor != null && back.Colors.Palette.Count == 5 &&
                    back.Colors.Palette[yellow].Gray == 0 && back.Colors.Palette[green].Gray == pal[green].Gray, "project keeps the colour image and greys");
            GrayImage wg; int th; ProcessedSource s2; LayerResult r2;
            ProjectFile.Rebuild(back, 10.0, out wg, out th, out s2, out r2);
            t.Check(s2.Mode == ShapeMode.Colors && s2.Map.Regions.Count == src.Map.Regions.Count, "reopened colour project rebuilds the same shapes");

            // the user's cat example, if present
            string cats = t.ExamplesDir != null ? Path.Combine(t.ExamplesDir, "cats_colors.jpg") : null;
            if (cats == null || !File.Exists(cats)) { Console.WriteLine("  (colour cat example not present)"); return; }
            ColorImage ci = ColorSegmenter.LoadColor(cats);
            t.Check(ColorSegmenter.HasColor(ci), "cats: detected as colour");
            List<ColorEntry> cp = null;
            t.Timed("FindPalette cats 2000 px", 3000, delegate { cp = ColorSegmenter.FindPalette(ci, 60); });
            string names = "";
            foreach (ColorEntry e in cp) names += String.Format("#{0:X2}{1:X2}{2:X2}({3:0.0}%) ", e.Color.R, e.Color.G, e.Color.B, e.Share * 100);
            Console.WriteLine("  cats palette: " + names);
            t.Check(cp.Count >= 5 && cp.Count <= 7, "cats palette is about white, blue, green, yellow, red (" + cp.Count + ")");
            ColorOptions co = new ColorOptions(); co.Palette = cp;
            ProcessedSource cs = null;
            t.Timed("PrepareColors cats 80 mm", 5000, delegate { cs = Pipeline.PrepareColors(ci, co, 80.0, 10.0); });
            Console.WriteLine("  cats: " + cs.Map.Regions.Count + " shapes, max depth " + cs.Map.MaxDepth);
            LayerResult cr = LayerBuilder.Build(cs, new LayerPlan());
            CheckInvariants(t, cs, cr, "cats");
            using (Bitmap pv = ColorSegmenter.RenderPreview(ColorSegmenter.Resize(ci, 1000, 1000), co, 12.5)) pv.Save(Path.Combine(t.OutDir, "cats_shapes.png"), ImageFormat.Png);
        }

        private static void ContourTests(T t)
        {
            Mask one = new Mask(6, 6);
            one[3, 4] = true;
            List<PointF[]> c = Contours.Trace(one);
            t.Equal(1, c.Count, "single pixel: one loop");
            t.Equal(4, c[0].Length, "single pixel: 4 corners");
            bool hasCorners = false;
            foreach (PointF p in c[0]) if (p == new PointF(3, 4)) hasCorners = true;
            t.Check(hasCorners && Area(c[0]) == 1f, "single pixel loop is the unit square at (3,4), area 1");

            // ring: square 1..6 with a hole 3..4 -> outer loop (clockwise, +area) and hole loop (counter-clockwise)
            Mask ring = new Mask(8, 8);
            for (int y = 1; y <= 6; y++) for (int x = 1; x <= 6; x++) ring[x, y] = !(x >= 3 && x <= 4 && y >= 3 && y <= 4);
            c = Contours.Trace(ring);
            t.Equal(2, c.Count, "ring: outer + hole");
            float a0 = Area(c[0]), a1 = Area(c[1]);
            t.Check(Math.Abs(a0 + a1 - 32f) < 0.01f && (a0 * a1) < 0, "ring: signed areas 36 and -4 (outer cw, hole ccw)");
            foreach (PointF[] loop in c) t.Equal(4, loop.Length, "ring loops are rectangles (straight runs collapsed)");

            // diagonal pixels are one 8-connected piece -> one loop
            Mask diag = new Mask(5, 5);
            diag[1, 1] = true; diag[2, 2] = true;
            c = Contours.Trace(diag);
            t.Equal(1, c.Count, "diagonal pixels: one outline");
            t.Near(2.0, Area(c[0]), 1e-6, "diagonal outline area 2");

            t.Equal(0, Contours.Trace(new Mask(4, 4)).Count, "empty mask: no outlines");
            Mask full = new Mask(3, 2);
            for (int i = 0; i < full.Bits.Length; i++) full.Bits[i] = true;
            c = Contours.Trace(full);
            t.Check(c.Count == 1 && Math.Abs(Area(c[0]) - 6f) < 0.01f, "mask touching every edge closes along the image border");
        }

        /// <summary>Signed shoelace area (positive = clockwise on screen, y down).</summary>
        private static float Area(PointF[] poly)
        {
            double s = 0;
            for (int i = 0; i < poly.Length; i++)
            {
                PointF a = poly[i], b = poly[(i + 1) % poly.Length];
                s += (double)a.X * b.Y - (double)b.X * a.Y;
            }
            return (float)(s / 2.0);
        }

        // 200 x 200 white image:
        //   ink frame (square ring) 20..179, white panel inside 40..159,
        //   ink square 70..129 on the panel, white dot 95..104 inside the square,
        //   a 2x2 ink speck on the panel at (50,50), a 2x2 ink speck outside at (5,5) (tiny, outside the design),
        //   two 3x3 ink dots at (140,60) and (150,60) on the panel (for joins).
        private static GrayImage MakeDesign()
        {
            GrayImage g = GrayImage.Filled(200, 200, 255);
            FillRect(g, 20, 20, 179, 179, 0);
            FillRect(g, 40, 40, 159, 159, 255);
            FillRect(g, 70, 70, 129, 129, 0);
            FillRect(g, 95, 95, 104, 104, 255);
            FillRect(g, 50, 50, 51, 51, 0);
            FillRect(g, 140, 60, 142, 62, 0);
            FillRect(g, 150, 60, 152, 62, 0);
            FillRect(g, 5, 5, 6, 6, 0);
            return g;
        }

        private static void FillRect(GrayImage g, int x0, int y0, int x1, int y1, byte v)
        {
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) g[x, y] = v;
        }

        // Design bounds are 20..179 (160 px). Width 160 mm at 1 px/mm -> design pixels == source pixels.
        private static ProcessedSource PrepareDesign()
        {
            return Pipeline.Prepare(MakeDesign(), 128, 160.0, 1.0);
        }

        // canvas point for a source pixel (crop at 20, margin 2 px)
        private static int Lv(ProcessedSource src, LayerResult r, int sx, int sy)
        {
            int x = sx - 20 + src.MarginPx, y = sy - 20 + src.MarginPx;
            return r.LevelMap[y * src.Map.Width + x];
        }

        private static int RegionAtSource(ProcessedSource src, int sx, int sy)
        {
            return src.Map.LabelAt(sx - 20 + src.MarginPx, sy - 20 + src.MarginPx);
        }

        private static void Synthetic(T t)
        {
            GrayImage g = MakeDesign();
            int ot = ImageOps.OtsuThreshold(g);
            t.Check(ot > 100 && ot < 160, "Otsu on a clean 0/255 design lands mid-gap (got " + ot + ")");
            t.Equal(new Rectangle(20, 20, 160, 160), Pipeline.DesignBounds(g, 128), "design bounds ignore the outside speck");
            double hmm;
            Size predicted = Pipeline.PredictCanvasPx(new Rectangle(20, 20, 160, 160), 160.0, 1.0, out hmm);
            ProcessedSource src = PrepareDesign();
            t.Equal(predicted, new Size(src.CanvasWidthPx, src.CanvasHeightPx), "PredictCanvasPx matches Prepare");
            t.Near(160.0, hmm, 1e-9, "predicted design height");
            t.Equal(2, src.MarginPx, "margin 2 mm at 1 px/mm");
            t.Equal(164, src.CanvasWidthPx, "canvas width = design + 2 margins");
            t.Near(25.4, src.Dpi, 1e-9, "dpi");

            LayerPlan plan = new LayerPlan();
            plan.LayerCount = 4;
            plan.TinyAreaMm2 = 5.0;      // 2x2 speck (4 px) is tiny, 3x3 dots (9 px) are not
            plan.KerfMm = 0.0;
            LayerResult r = LayerBuilder.Build(src, plan);
            t.Equal(1, Lv(src, r, 25, 25), "frame on layer 1");
            t.Equal(2, Lv(src, r, 45, 45), "panel on layer 2");
            t.Equal(3, Lv(src, r, 75, 75), "square on layer 3");
            t.Equal(4, Lv(src, r, 100, 100), "dot on layer 4");
            t.Equal(2, Lv(src, r, 50, 50), "tiny speck merged into the panel (layer 2)");
            t.Check(r.RegionMerged[RegionAtSource(src, 50, 50)], "speck flagged merged");
            t.Equal(3, Lv(src, r, 141, 61), "3x3 dot is its own piece on layer 3");
            t.Equal(1, r.PieceCounts[1], "1 piece on layer 1");
            t.Equal(1, r.PieceCounts[2], "1 piece on layer 2");
            t.Equal(3, r.PieceCounts[3], "3 pieces on layer 3 (square + 2 dots)");
            t.Equal(1, r.PieceCounts[4], "1 piece on layer 4");

            // fewer layers: everything deeper is capped
            plan.LayerCount = 2;
            LayerResult r2 = LayerBuilder.Build(src, plan);
            t.Equal(2, Lv(src, r2, 75, 75), "2 layers: square capped to layer 2");
            t.Equal(2, Lv(src, r2, 100, 100), "2 layers: dot capped to layer 2");
            t.Check(r2.Engraves[1] == null && r2.Engraves[2] == null, "2 layers: nothing engraved by default (plain wood)");
            CheckInvariants(t, src, r2, "2 layers");
            Engraving(t, src);

            // kerf grows the cut by kerf/2 per side
            plan.LayerCount = 4;
            plan.KerfMm = 2.0;   // radius 1 px at 1 px/mm
            LayerResult rk = LayerBuilder.Build(src, plan);
            int sq0 = CountBlack(r.Cutouts[3]);
            int sqK = CountBlack(rk.Cutouts[3]);
            t.Check(sqK > sq0, "kerf makes layer 3 cut pieces larger");
            t.Equal(0, (int)rk.Cutouts[1][1, 50], "kerf grows layer 1 by 1 px into the margin");
            t.Equal(255, (int)rk.Cutouts[1][0, 50], "kerf growth stops at its radius");
            t.Equal(255, (int)r.Cutouts[1][1, 50], "no kerf: margin pixel stays white");
            CheckInvariants(t, src, rk, "kerf");
        }

        /// <summary>Opt-in engraving: exact original pixels, only selected regions, only on the layer's material.</summary>
        private static void Engraving(T t, ProcessedSource src)
        {
            LayerPlan plan = new LayerPlan();
            plan.LayerCount = 2;            // background + layer 1
            plan.TinyAreaMm2 = 5.0;
            plan.KerfMm = 0.0;
            int frame = RegionAtSource(src, 25, 25);
            int square = RegionAtSource(src, 75, 75);
            int panel = RegionAtSource(src, 45, 45);
            int speck = RegionAtSource(src, 50, 50);
            int w = src.CanvasWidthPx;
            Func<int, int, int> at = delegate(int sx, int sy) { return (sy - 20 + src.MarginPx) * w + (sx - 20 + src.MarginPx); };

            // engrave the frame on the background, the square on layer 1
            LayerBuilder.SetEngrave(src, plan, new int[] { frame }, 1, true);
            LayerBuilder.SetEngrave(src, plan, new int[] { square }, 2, true);
            LayerResult r = LayerBuilder.Build(src, plan);
            t.Check(r.Engraves[1] != null && r.Engraves[2] != null, "engraved layers get an engrave image");
            t.Equal(0, (int)r.Engraves[1].Pixels[at(25, 25)], "background engraves the frame black (original pixels)");
            t.Equal(255, (int)r.Engraves[1].Pixels[at(45, 45)], "background does not engrave the unselected panel");
            t.Equal(0, (int)r.Engraves[2].Pixels[at(75, 75)], "layer 1 engraves the selected square");
            t.Equal(255, (int)r.Engraves[2].Pixels[at(100, 100)], "the white dot inside the square stays white (exact original)");
            t.Equal(255, (int)r.Engraves[2].Pixels[at(141, 61)], "unselected dot on layer 1 not engraved");
            t.Check((r.RegionEngrave[square] & 4) != 0 && (r.RegionEngrave[square] & 2) == 0, "RegionEngrave bit per layer");

            // a merged tiny speck follows the panel it was merged into
            LayerBuilder.SetEngrave(src, plan, new int[] { panel }, 2, true);
            r = LayerBuilder.Build(src, plan);
            t.Check(r.RegionMerged[speck] && (r.RegionEngrave[speck] & 4) != 0, "merged speck inherits the panel's engraving");
            t.Equal(0, (int)r.Engraves[2].Pixels[at(50, 50)], "merged speck engraved as detail on layer 1");
            // ...unless it has its own decision
            LayerBuilder.SetEngrave(src, plan, new int[] { speck }, 2, false);
            r = LayerBuilder.Build(src, plan);
            t.Equal(255, (int)r.Engraves[2].Pixels[at(50, 50)], "explicit Don't engrave overrides the inherited engraving");

            // engraving on a layer a region is not on is ignored (frame is background only)
            LayerBuilder.SetEngrave(src, plan, new int[] { frame }, 2, true);
            r = LayerBuilder.Build(src, plan);
            t.Equal((int)0, r.RegionEngrave[frame] & 4, "engrave bit dropped for a layer the region is not on");

            // turning engraving off again leaves no engrave image
            LayerBuilder.SetEngrave(src, plan, new int[] { frame }, 1, false);
            r = LayerBuilder.Build(src, plan);
            t.Check(r.Engraves[1] == null && !r.LayerHasEngrave[1], "Don't engrave removes the background engraving");
            CheckInvariants(t, src, r, "engraving");

            // Add / Remove from a layer
            LayerPlan p2 = new LayerPlan();
            p2.LayerCount = 3;
            p2.KerfMm = 0;
            p2.TinyAreaMm2 = 5.0;
            LayerResult lv = LayerBuilder.BuildLevels(src, p2);
            t.Equal(3, lv.RegionLevel[square], "square on level 3 (layer 2) automatically");
            LayerBuilder.RemoveFromLayer(src, p2, lv, new int[] { square }, 3);
            lv = LayerBuilder.BuildLevels(src, p2);
            t.Equal(2, lv.RegionLevel[square], "Remove from layer 2 drops the square to layer 1");
            LayerBuilder.RemoveFromLayer(src, p2, lv, new int[] { panel }, 1);
            lv = LayerBuilder.BuildLevels(src, p2);
            t.Check(lv.RegionHole[panel], "Remove from the background makes a hole");
            LayerBuilder.AddToLayer(src, p2, lv, new int[] { panel }, 2);
            lv = LayerBuilder.BuildLevels(src, p2);
            t.Equal(2, lv.RegionLevel[panel], "Add to layer 1 brings the panel back on layer 1");
            List<int> on3 = LayerBuilder.RegionsOnLayer(lv, 3);
            t.Check(!on3.Contains(panel) && !on3.Contains(frame), "RegionsOnLayer lists only regions on that layer");
        }

        private static void Edits(T t)
        {
            ProcessedSource src = PrepareDesign();
            LayerPlan plan = new LayerPlan();
            plan.LayerCount = 4;
            plan.TinyAreaMm2 = 5.0;
            plan.KerfMm = 0.0;

            int dot = RegionAtSource(src, 100, 100);
            int square = RegionAtSource(src, 75, 75);
            int speck = RegionAtSource(src, 50, 50);
            int d1 = RegionAtSource(src, 141, 61);
            int d2 = RegionAtSource(src, 151, 61);

            // through-hole
            plan.Edits.Add(LayerBuilder.MakeEdit(src, dot, EditKind.SetLevel, 0));
            LayerResult r = LayerBuilder.Build(src, plan);
            t.Equal(0, Lv(src, r, 100, 100), "through-hole: dot level 0");
            t.Check(r.RegionHole[dot], "through-hole flagged");
            t.Equal(255, (int)r.Cutouts[1].Pixels[(100 - 18) * 164 + (100 - 18)], "through-hole is cut out of layer 1");

            // merge the square into the panel; its child (the hole) stays a hole
            plan.Edits.Add(LayerBuilder.MakeEdit(src, square, EditKind.Merge, 0));
            r = LayerBuilder.Build(src, plan);
            t.Equal(2, Lv(src, r, 75, 75), "merge: square takes the panel's level");
            t.Equal(0, Lv(src, r, 100, 100), "merge: earlier through-hole kept");

            // keep the tiny speck as its own piece
            plan.Edits.Add(LayerBuilder.MakeEdit(src, speck, EditKind.Keep, 0));
            r = LayerBuilder.Build(src, plan);
            t.Equal(3, Lv(src, r, 50, 50), "keep: speck becomes a layer 3 piece");

            // move the panel to layer 3 -> its contents follow to layer 4
            int panel = RegionAtSource(src, 45, 45);
            plan.Edits.Add(LayerBuilder.MakeEdit(src, panel, EditKind.SetLevel, 3));
            r = LayerBuilder.Build(src, plan);
            t.Equal(3, Lv(src, r, 45, 45), "set level: panel on layer 3");
            t.Equal(4, Lv(src, r, 141, 61), "set level: dot on the panel follows to layer 4");
            CheckInvariants(t, src, r, "edits");

            // reset the panel -> back to automatic
            LayerBuilder.ResetRegions(src, plan, new List<int>(new int[] { panel }));
            r = LayerBuilder.BuildLevels(src, plan);
            t.Equal(2, Lv(src, r, 45, 45), "reset: panel back on layer 2");

            // join the two 3x3 dots into one piece
            LayerPlan before = LayerBuilder.ClonePlan(plan);
            int piecesBefore = LayerBuilder.Build(src, plan).PieceCounts[3];
            plan.Joins.Add(LayerBuilder.MakeJoin(src, new List<int>(new int[] { d1, d2 }), 3));
            r = LayerBuilder.Build(src, plan);
            t.Equal(3, Lv(src, r, 146, 61), "join: gap between the dots is filled");
            t.Equal(piecesBefore - 1, r.PieceCounts[3], "join: two pieces became one");
            CheckInvariants(t, src, r, "join");

            // undo copy is independent
            t.Equal(0, before.Joins.Count, "ClonePlan is a deep copy");
            t.Equal(plan.Edits.Count, before.Edits.Count, "ClonePlan copies edits");

            // anchors survive re-processing at another resolution
            ProcessedSource src2 = Pipeline.Prepare(MakeDesign(), 128, 160.0, 2.0);
            LayerResult r3 = LayerBuilder.BuildLevels(src2, before);
            int dot2 = src2.Map.LabelAt((100 - 20) * 2 + src2.MarginPx, (100 - 20) * 2 + src2.MarginPx);
            t.Check(r3.RegionHole[dot2], "edits survive a resolution change (through-hole re-mapped)");

            // anchors are relative to the design, not the canvas (the margin is a fixed 2 mm), so a point
            // keeps its place on the artwork when the width changes: 160 mm -> 40 mm and 640 mm at 1 px/mm.
            double[] widths = { 40.0, 640.0 };
            foreach (double wmm in widths)
            {
                ProcessedSource sw = Pipeline.Prepare(MakeDesign(), 128, wmm, 1.0);
                double scale = (sw.CanvasWidthPx - 2 * sw.MarginPx) / 160.0;   // design px per source px
                bool same = true;
                PointF[] probes = { new PointF(20.5f, 20.5f), new PointF(179.5f, 100.5f), new PointF(60.5f, 170.5f) };
                foreach (PointF sp in probes)
                {
                    PointF c1 = new PointF(sp.X - 20 + src.MarginPx, sp.Y - 20 + src.MarginPx);   // 1:1 canvas
                    PointF n = LayerBuilder.ToNormalized(src, c1);
                    PointF c2 = LayerBuilder.FromNormalized(sw, n);
                    float backX = 20 + (float)((c2.X - sw.MarginPx) / scale), backY = 20 + (float)((c2.Y - sw.MarginPx) / scale);
                    if (Math.Abs(backX - sp.X) > 0.01 || Math.Abs(backY - sp.Y) > 0.01) same = false;
                }
                t.Check(same, "anchors map to the same artwork point at " + wmm + " mm wide");
            }
            // and every edit of a fully edited plan lands on the same region after a 4x width change
            LayerPlan all = new LayerPlan();
            all.LayerCount = 4;
            for (int id = 1; id < src.Map.Regions.Count; id++) all.Edits.Add(LayerBuilder.MakeEdit(src, id, EditKind.Keep, 0));
            ProcessedSource big = Pipeline.Prepare(MakeDesign(), 128, 640.0, 1.0);
            int moved = 0;
            for (int i = 0; i < all.Edits.Count; i++)
            {
                RegionInfo a = src.Map.Regions[i + 1];
                int b = LayerBuilder.RegionAtNormalized(big, all.Edits[i].Anchor);
                if (b <= 0 || big.Map.Regions[b].IsInk != a.IsInk || big.Map.Regions[b].Depth != a.Depth) moved++;
            }
            t.Equal(0, moved, "no edit lands on another region after a 4x width change");
        }

        private static void Levelling(T t)
        {
            // off-white paper (243) with a mid-grey detail (120) and black: paper -> 255, black stays 0
            GrayImage g = GrayImage.Filled(120, 120, 243);
            FillRect(g, 20, 20, 99, 99, 0);
            FillRect(g, 40, 40, 79, 79, 243);
            FillRect(g, 50, 50, 59, 59, 120);
            FillRect(g, 45, 45, 46, 46, 238);   // paper noise a few levels below the paper colour
            ProcessedSource src = Pipeline.Prepare(g, 128, 80.0, 1.0);
            int m = src.MarginPx;
            // canvas = source - 20 (crop) + margin
            t.Equal(255, (int)src.Gray[m + 22, m + 22], "off-white paper panel becomes pure white");
            t.Equal(255, (int)src.Gray[m + 25, m + 25], "paper noise near the paper level becomes white");
            t.Equal(0, (int)src.Gray[m + 5, m + 5], "black stays black");
            int mid = src.Gray[m + 30 + 5, m + 30 + 5];
            t.Check(mid > 120 && mid < 140, "mid grey is stretched slightly (got " + mid + ")");
            t.Equal(255, (int)src.Gray[0, 0], "margin is white");
        }

        private static void Stale(T t)
        {
            string dir = Path.Combine(t.OutDir, "stale");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            foreach (string n in new string[] { "art_L0_cutout.png", "art_L1_engrave.png", "art_L1_cutout.png",
                "art_L2_engrave.png", "art_L2_cutout.png", "art_sheet_cutout.png", "art_notes.png", "other_L3_cutout.png" })
                File.WriteAllText(Path.Combine(dir, n), "x");
            LayerResult r = new LayerResult();
            r.LayerCount = 2;                     // background + layer 1, nothing engraved
            r.Cutouts = new GrayImage[3];
            r.Engraves = new GrayImage[3];
            List<ExportFile> files = Exporter.PlanFiles("art", r);
            t.Equal(2, files.Count, "2 layers, nothing engraved -> 2 cutout files");
            t.Equal("art_L0_cutout.png", files[0].FileName, "background file is L0");
            List<string> stale = Exporter.FindStale(dir, "art", files);
            t.Equal(4, stale.Count, "stale = L1 engrave, L2 engrave, L2 cutout, sheet cutout");
            bool onlyLayers = true;
            foreach (string s in stale)
            {
                string n = Path.GetFileName(s);
                if (n == "art_L0_cutout.png" || n == "art_L1_cutout.png" || !n.StartsWith("art_")) onlyLayers = false;
            }
            t.Check(onlyLayers, "stale list ignores this export's files, other names and other designs");
            t.Equal(0, Exporter.FindStale(Path.Combine(dir, "missing"), "art", files).Count, "missing folder -> none");
        }

        private static void Sample(T t)
        {
            if (t.SamplePath == null) { Console.WriteLine("  (no sample image given)"); return; }
            GrayImage g = ImageOps.LoadGray(t.SamplePath);
            int th = ImageOps.OtsuThreshold(g);
            Console.WriteLine("  sample Otsu threshold: " + th);
            t.Check(th > 60 && th < 200, "sample threshold sensible");
            ProcessedSource src = null;
            t.Timed("Prepare 80 mm @ 10 px/mm", 3000, delegate { src = Pipeline.Prepare(g, th, 80.0, 10.0); });
            t.Near(80.0, src.DesignWidthMm, 0.05, "design width 80 mm");
            Console.WriteLine(String.Format("  canvas {0} x {1} px = {2:0.0} x {3:0.0} mm, regions {4}, max depth {5}",
                src.CanvasWidthPx, src.CanvasHeightPx, src.CanvasWidthMm, src.CanvasHeightMm, src.Map.Regions.Count, src.Map.MaxDepth));
            t.Check(src.Map.MaxDepth >= 4, "sample nests at least 4 deep");

            LayerPlan plan = new LayerPlan();
            plan.LayerCount = 4;
            LayerResult r = null;
            t.Timed("Build 4 layers", 3000, delegate { r = LayerBuilder.Build(src, plan); });
            t.Equal(1, r.PieceCounts[1], "sample: one base piece");
            Console.WriteLine("  pieces per layer: " + r.PieceCounts[1] + ", " + r.PieceCounts[2] + ", " + r.PieceCounts[3] + ", " + r.PieceCounts[4]);
            CheckInvariants(t, src, r, "sample");

            LayerResult lv = null;
            t.Timed("BuildLevels (per click)", 500, delegate { lv = LayerBuilder.BuildLevels(src, plan); });

            t.Equal(4, Exporter.PlanFiles("original", r).Count, "4 layers, nothing engraved -> 4 cutout files");

            // engrave everything on every layer (the old automatic look), then write it all for a visual check
            for (int k = 1; k <= 4; k++) LayerBuilder.SetEngrave(src, plan, LayerBuilder.RegionsOnLayer(lv, k), k, true);
            r = LayerBuilder.Build(src, plan);
            CheckInvariants(t, src, r, "sample engraved");
            string dir = Path.Combine(t.OutDir, "sample_layers");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            List<ExportFile> files = Exporter.PlanFiles("original", r);
            t.Equal(8, files.Count, "4 layers, all engraved -> 8 files");
            Exporter.WriteAll(dir, "original", files, src.Dpi,
                Exporter.BuildSizesText("original", src, r, files, Units.Millimeters, plan.KerfMm));
            foreach (ExportFile f in files)
            {
                using (Bitmap b = new Bitmap(Path.Combine(dir, f.FileName)))
                {
                    t.Equal(src.CanvasWidthPx, b.Width, f.FileName + " width");
                    t.Equal(src.CanvasHeightPx, b.Height, f.FileName + " height");
                    t.Near(src.Dpi, b.HorizontalResolution, 0.5, f.FileName + " dpi");
                }
            }
            Color wood = new AppSettings().WoodColor;
            using (Bitmap stack = StackPreview.Render(src, r, wood))
                stack.Save(Path.Combine(dir, "preview_stack.png"), ImageFormat.Png);
            List<int> sel = new List<int>();
            sel.Add(src.Map.LabelAt(src.CanvasWidthPx / 2, src.CanvasHeightPx / 2));
            LayerResult lv2 = LayerBuilder.BuildLevels(src, plan);
            using (Bitmap ov = LayerOverlay.RenderPage(src, lv2, 2, sel, wood))
                ov.Save(Path.Combine(dir, "preview_page_layer1.png"), ImageFormat.Png);
            using (Bitmap one = LayerOverlay.RenderLayer(src, r, 3, wood))
            {
                t.Equal(src.CanvasWidthPx, one.Width, "RenderLayer canvas size");
                one.Save(Path.Combine(dir, "preview_layer2.png"), ImageFormat.Png);
            }

            // sheet: 4 layers of an 84 x 95 mm canvas on a 12 x 12 in sheet -> one sheet, 3 per row
            int cap = SheetBuilder.Capacity(src, 304.8, 304.8);
            t.Equal(9, cap, "12 in sheet holds 3 x 3 canvases of 84 x 95 mm");
            SheetResult sheet = null;
            t.Timed("SheetBuilder 12 x 12 in", 3000, delegate { sheet = SheetBuilder.Build(src, r, 304.8, 304.8); });
            t.Equal(1, sheet.SheetCount, "one sheet");
            t.Equal(3048, sheet.SheetWidthPx, "sheet is 3048 px at 10 px/mm");
            SheetPlacement p1 = sheet.Placements[1];
            t.Check(p1.Level == 2 && p1.X == src.CanvasWidthPx && p1.Y == 0, "layer 1 sits right of the background");
            t.Equal(src.CanvasHeightPx, sheet.Placements[3].Y, "4th layer starts the second row");
            bool same = true;
            for (int y = 0; y < src.CanvasHeightPx && same; y += 7)
                for (int x = 0; x < src.CanvasWidthPx; x += 5)
                {
                    int sp = (p1.Y + y) * sheet.SheetWidthPx + p1.X + x;
                    if (sheet.CutSheets[0].Pixels[sp] != r.Cutouts[2][x, y] || sheet.EngraveSheets[0].Pixels[sp] != r.Engraves[2][x, y]) { same = false; break; }
                }
            t.Check(same, "sheet cut and engrave match the layer files at their placement (registered)");
            List<ExportFile> sheetFiles = Exporter.PlanSheetFiles("original", sheet);
            t.Equal(2, sheetFiles.Count, "sheet export = engrave + cutout");
            Exporter.WriteAll(Path.Combine(dir, "sheet"), "original", sheetFiles, src.Dpi,
                Exporter.BuildSheetSizesText("original", src, r, sheet, sheetFiles, Units.Inches, plan.KerfMm));
            using (Bitmap sp = SheetBuilder.RenderPreview(sheet, 0, wood)) sp.Save(Path.Combine(dir, "preview_sheet.png"), ImageFormat.Png);
            t.Check(Contours.Trace(sheet.ExactMasks[0]).Count >= 4, "sheet outline has a loop per piece at least");
            // too small a sheet: refused with a message
            bool refused = false;
            try { SheetBuilder.Build(src, r, 50, 50); }
            catch (InvalidOperationException ex) { refused = ex.Message.Contains("larger than the sheet"); }
            t.Check(refused && SheetBuilder.Capacity(src, 50, 50) == 0, "design larger than the sheet is refused");
            // 2 sheets when they do not all fit
            SheetResult two = SheetBuilder.Build(src, r, 180, 100);   // 2 x 1 per sheet -> 2 sheets for 4 layers
            t.Equal(2, two.SheetCount, "4 layers on a 2-per-sheet sheet -> 2 sheets");
            t.Equal(1, two.Placements[2].Sheet, "3rd layer on the 2nd sheet");

            // 1-layer export with nothing engraved: just the cutout
            plan.LayerCount = 1;
            plan.Edits.Clear();
            LayerResult r1 = LayerBuilder.Build(src, plan);
            t.Equal(1, Exporter.PlanFiles("x", r1).Count, "1 layer -> 1 file");
            CheckInvariants(t, src, r1, "sample 1 layer");
        }

        private static int CountBlack(GrayImage g)
        {
            int n = 0;
            foreach (byte b in g.Pixels) if (b == 0) n++;
            return n;
        }

        /// <summary>Invariants every result must satisfy.</summary>
        private static void CheckInvariants(T t, ProcessedSource src, LayerResult r, string tag)
        {
            int w = src.CanvasWidthPx, h = src.CanvasHeightPx;
            bool sizes = true, pure = true, nested = true, engraveOk = true, marginClear = true;
            for (int k = 1; k <= r.LayerCount; k++)
            {
                GrayImage c = r.Cutouts[k];
                if (c.Width != w || c.Height != h) sizes = false;
                foreach (byte b in c.Pixels) if (b != 0 && b != 255) { pure = false; break; }
                // outermost pixel ring stays white so the tracer sees closed shapes
                for (int x = 0; x < w; x++) if (c[x, 0] != 255 || c[x, h - 1] != 255) marginClear = false;
                for (int y = 0; y < h; y++) if (c[0, y] != 255 || c[w - 1, y] != 255) marginClear = false;
                if (k >= 2)
                {
                    bool[] up = r.CutMasks[k].Bits, down = r.CutMasks[k - 1].Bits;
                    for (int p = 0; p < up.Length; p++) if (up[p] && !down[p]) { nested = false; break; }
                }
                GrayImage e = r.Engraves[k];
                if (e != null)
                {
                    if (e.Width != w || e.Height != h) sizes = false;
                    // engraving only where layer k has material
                    for (int p = 0; p < e.Pixels.Length; p++) if (e.Pixels[p] != 255 && r.LevelMap[p] < k) { engraveOk = false; break; }
                }
                if ((e != null) != r.LayerHasEngrave[k]) engraveOk = false;
            }
            t.Check(r.Engraves[0] == null, tag + ": no engrave image at index 0");
            t.Check(sizes, tag + ": every output has the canvas size");
            t.Check(pure, tag + ": cutouts are pure black/white");
            t.Check(nested, tag + ": each layer sits on the layer below");
            t.Check(engraveOk, tag + ": engraving stays inside its layer");
            t.Check(marginClear, tag + ": canvas edge stays white");
        }
    }
}
