// TestSettings.cs - OWNER: agent C. Tests for AppSettings, UnitConv and Exporter.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace LaserLayer.Tests
{
    public static class SettingsTests
    {
        public static void Run(T t)
        {
            RunDefaults(t);
            RunRoundTrip(t);
            RunLoadEdgeCases(t);
            RunVersionMigration(t);
            RunSheetAndModeLoad(t);
            RunClone(t);
            RunUnitConv(t);
            RunExporterNames(t);
            RunExporterPlan(t);
            RunSheetPlan(t);
            RunSizesAndWrite(t);
            RunMultiDesignSheet(t);
            RunFindStale(t);
            RunLegend(t);
        }

        private static void RunLegend(T t)
        {
            t.Section("Settings legend colours");
            LegendColors ld = new LegendColors();
            t.Equal(Color.FromArgb(0, 230, 0), ld.Merged, "default legend Merged bright green 0,230,0");
            t.Equal(Color.Black, ld.CutLine, "default legend CutLine black");
            t.Equal(Color.FromArgb(38, 24, 14), ld.Engraved, "default legend Engraved");
            t.Equal(Color.FromArgb(220, 40, 40), ld.ThroughHole, "default legend ThroughHole");
            t.Equal(Color.FromArgb(0, 120, 215), ld.Selected, "default legend Selected");
            t.Equal(new LegendColors().Merged, new AppSettings().Legend.Merged, "AppSettings legend defaults match");

            string path = Path.Combine(t.OutDir, "legend.ini");
            AppSettings c = new AppSettings();
            c.Legend.CutLine = Color.FromArgb(1, 2, 3);
            c.Legend.Engraved = Color.FromArgb(10, 20, 30);
            c.Legend.ThroughHole = Color.FromArgb(200, 0, 100);
            c.Legend.Merged = Color.FromArgb(5, 250, 5);
            c.Legend.Selected = Color.FromArgb(9, 8, 7);
            t.Check(c.Save(path), "save legend colours");
            string text = File.ReadAllText(path);
            t.Check(text.Contains("LegendCutLine=#010203"), "save writes LegendCutLine");
            t.Check(text.Contains("LegendMerged=#05FA05"), "save writes LegendMerged as #RRGGBB");
            AppSettings back = AppSettings.Load(path);
            SameSettings(t, c, back, "legend round trip");
            t.Equal(c.Legend.CutLine, back.Legend.CutLine, "round trip CutLine");
            t.Equal(c.Legend.Engraved, back.Legend.Engraved, "round trip Engraved");
            t.Equal(c.Legend.ThroughHole, back.Legend.ThroughHole, "round trip ThroughHole");
            t.Equal(c.Legend.Merged, back.Legend.Merged, "round trip Merged");
            t.Equal(c.Legend.Selected, back.Legend.Selected, "round trip Selected");

            string bad = Path.Combine(t.OutDir, "legend_bad.ini");
            File.WriteAllText(bad,
                "SettingsVersion=2\r\n" +
                "LegendMerged=#zz0000\r\n" +
                "LegendCutLine=#12345\r\n" +
                "LegendEngraved=red\r\n" +
                "LegendThroughHole=#ABCDEF\r\n", new System.Text.UTF8Encoding(false));
            AppSettings b = AppSettings.Load(bad);
            t.Equal(Color.FromArgb(0, 230, 0), b.Legend.Merged, "invalid LegendMerged keeps default");
            t.Equal(Color.Black, b.Legend.CutLine, "short LegendCutLine keeps default");
            t.Equal(Color.FromArgb(38, 24, 14), b.Legend.Engraved, "named colour LegendEngraved keeps default");
            t.Equal(Color.FromArgb(0xAB, 0xCD, 0xEF), b.Legend.ThroughHole, "valid LegendThroughHole loads");

            AppSettings a = new AppSettings();
            a.Legend.Merged = Color.FromArgb(1, 1, 1);
            AppSettings k = a.Clone();
            t.Check(!ReferenceEquals(a.Legend, k.Legend), "clone makes a new legend object");
            t.Equal(Color.FromArgb(1, 1, 1), k.Legend.Merged, "clone copies Merged");
            k.Legend.Merged = Color.Black;
            t.Equal(Color.FromArgb(1, 1, 1), a.Legend.Merged, "clone legend change does not leak");
        }

        private static ProcessedSource MakeSource(double widthMm, double heightMm)
        {
            ProcessedSource src = new ProcessedSource();
            src.Gray = new GrayImage(8, 8);
            src.PxPerMm = 10;
            src.DesignWidthMm = widthMm;
            src.DesignHeightMm = heightMm;
            return src;
        }

        private static LayerResult MakeLayers(int count)
        {
            LayerResult r = new LayerResult();
            r.LayerCount = count;
            r.Cutouts = new GrayImage[count + 1];
            for (int k = 1; k <= count; k++) r.Cutouts[k] = GrayImage.Filled(8, 8, 255);
            return r;
        }

        private static void RunMultiDesignSheet(T t)
        {
            t.Section("Exporter multi-design sheet note");
            ProcessedSource axelSrc = MakeSource(80.0, 91.1);
            ProcessedSource ornSrc = MakeSource(60.0, 40.0);
            List<SheetItem> items = new List<SheetItem>();
            items.AddRange(SheetBuilder.ItemsFor("Axel", axelSrc, MakeLayers(2)));
            items.AddRange(SheetBuilder.ItemsFor("Ornament", ornSrc, MakeLayers(1)));
            t.Equal(3, items.Count, "2 Axel layers + 1 Ornament layer = 3 items");

            SheetResult sheet = MakeSheet(1, new bool[] { true });
            sheet.Grid = new SheetGrid();
            sheet.Grid.PxPerMm = 10;
            sheet.Grid.SheetWidthPx = 3048;
            sheet.Grid.SheetHeightPx = 3048;
            sheet.Grid.CellWidthPx = 840;
            sheet.Grid.CellHeightPx = 870;
            sheet.Grid.Cols = 3;
            sheet.Grid.Rows = 3;
            sheet.Placements.Add(new SheetPlacement { Level = 1, Sheet = 0, X = 0, Y = 0, Cell = 0, Item = 0, Label = items[0].Label });
            sheet.Placements.Add(new SheetPlacement { Level = 2, Sheet = 0, X = 840, Y = 0, Cell = 1, Item = 1, Label = items[1].Label });
            sheet.Placements.Add(new SheetPlacement { Level = 1, Sheet = 0, X = 1680, Y = 0, Cell = 2, Item = 2, Label = items[2].Label });
            List<ExportFile> files = Exporter.PlanSheetFiles("sheet_art", sheet);

            string mm = Exporter.BuildSheetSizesText("sheet_art", items, sheet, files, Units.Millimeters, 0.2);
            t.Check(mm.Contains("Sheet 1: Axel - Background at 0.0 mm, 0.0 mm; Axel - Layer 1 at 84.0 mm, 0.0 mm; "
                                + "Ornament - Background at 168.0 mm, 0.0 mm from the top-left of the sheet"),
                "two-design placement line uses labels and mm positions");
            t.Check(mm.Contains("Import BOTH files of each sheet at exactly: 304.8 mm x 304.8 mm"), "two-design import size line");
            t.Check(mm.Contains("Designs:\r\n"), "Designs section present");
            t.Check(mm.Contains("Axel: 80.0 mm x 91.1 mm, 2 layers\r\n"), "Axel design line with 2 layers");
            t.Check(mm.Contains("Ornament: 60.0 mm x 40.0 mm, 1 layer\r\n"), "Ornament design line with 1 layer");
            int first = mm.IndexOf("Axel: 80.0 mm", StringComparison.Ordinal);
            t.Check(first >= 0 && mm.IndexOf("Axel: 80.0 mm", first + 1, StringComparison.Ordinal) < 0,
                "Axel listed once (layers grouped by design)");
            t.Check(mm.IndexOf("Axel: 80.0 mm", StringComparison.Ordinal) < mm.IndexOf("Ornament: 60.0 mm", StringComparison.Ordinal),
                "designs in first-appearance order");
            t.Check(mm.Contains("Resolution: 10.0 px/mm (254 DPI)"), "two-design resolution from Grid");
            t.Check(mm.Contains("Cells: 3 x 3 per sheet, each 84.0 mm x 87.0 mm"), "Cells line");
            t.Check(mm.Contains("Kerf compensation: 0.2 mm"), "kerf line");
            t.Check(mm.Contains("Do not press AutoTrim"), "AutoTrim line kept");
            t.Check(mm.Contains("Run the engrave file first, then the cutout file, without moving the material."), "engrave-first line kept");
            t.Check(mm.Contains("Assembly: for each design, glue layer 1 on its background, layer 2 on layer 1, ... "
                                + "Edges line up with the layer below."), "multi-design assembly line");
            foreach (ExportFile f in files)
                t.Check(mm.Contains(f.FileName + "  -  " + f.Description), "two-design lists " + f.FileName);

            string inch = Exporter.BuildSheetSizesText("sheet_art", items, sheet, files, Units.Inches, 0.2);
            t.Check(inch.Contains("Axel: 3.150 in x 3.587 in, 2 layers"), "Axel design line in inches");
            t.Check(inch.Contains("Layer 1 at 3.307 in, 0.000 in"), "placement position in inches");
        }

        private static void RunDefaults(T t)
        {
            t.Section("Settings defaults");
            AppSettings d = new AppSettings();
            t.Equal(Units.Millimeters, d.Units, "default units mm");
            t.Near(0.2, d.KerfMm, 1e-9, "default KerfMm 0.2");
            t.Near(10.0, d.PxPerMm, 1e-9, "default PxPerMm 10");
            t.Near(3.0, d.TinyAreaMm2, 1e-9, "default TinyAreaMm2 3");
            t.Equal(Color.FromArgb(0xE3, 0xC7, 0x9A), d.WoodColor, "default wood colour maple #E3C79A");
            t.Equal("", d.DefaultOutputFolder, "default output folder blank");
            t.Near(80.0, d.LastWidthMm, 1e-9, "default LastWidthMm 80");
            t.Equal(2, d.LastLayerCount, "default LastLayerCount 2");
            t.Equal("", d.LastOpenFolder, "default open folder blank");
            t.Equal(Color.FromArgb(0xE3, 0xC7, 0x9A), d.WoodColor, "default WoodColor #E3C79A");
            t.Near(304.8, d.SheetWidthMm, 1e-9, "default SheetWidthMm 304.8 (12 in)");
            t.Near(304.8, d.SheetHeightMm, 1e-9, "default SheetHeightMm 304.8 (12 in)");
            t.Equal(ExportMode.Layers, d.LastExportMode, "default LastExportMode layers");
            t.Equal(2, AppSettings.CurrentVersion, "CurrentVersion 2");
            t.Check(AppSettings.DefaultPath().EndsWith("LaserLayer\\settings.ini"), "default path ends LaserLayer\\settings.ini");
        }

        private static void RunRoundTrip(T t)
        {
            t.Section("Settings round trip");
            string path = Path.Combine(t.OutDir, "s.ini");

            AppSettings a = new AppSettings();
            t.Check(a.Save(path), "save defaults");
            SameSettings(t, new AppSettings(), AppSettings.Load(path), "defaults round trip");

            AppSettings c = new AppSettings();
            c.Units = Units.Inches;
            c.KerfMm = 0.35;
            c.PxPerMm = 12.5;
            c.TinyAreaMm2 = 7.25;
            c.WoodColor = Color.FromArgb(0x12, 0x34, 0x56);
            c.DefaultOutputFolder = @"C:\Laser Out\My Folder";
            c.LastWidthMm = 123.5;
            c.LastLayerCount = 3;
            c.LastOpenFolder = @"D:\Art Work";
            c.WoodColor = Color.FromArgb(0x10, 0x20, 0x30);
            c.SheetWidthMm = 600.0;
            c.SheetHeightMm = 1200.5;
            c.LastExportMode = ExportMode.Sheet;
            t.Check(c.Save(path), "save non-default");
            string text = File.ReadAllText(path);
            t.Check(text.Contains("SettingsVersion=2"), "save writes SettingsVersion=2");
            t.Check(text.Contains("WoodColor=#102030"), "save writes WoodColor as #RRGGBB");
            t.Check(text.Contains("LastExportMode=sheet"), "save writes LastExportMode=sheet");
            SameSettings(t, c, AppSettings.Load(path), "non-default round trip");

            AppSettings m = new AppSettings();
            m.LastExportMode = ExportMode.Layers;
            t.Check(m.Save(path), "save layers mode");
            t.Equal(ExportMode.Layers, AppSettings.Load(path).LastExportMode, "layers mode round trip");
            t.Check(File.ReadAllText(path).Contains("LastExportMode=layers"), "save writes LastExportMode=layers");

            string nested = Path.Combine(t.OutDir, "sub dir", "s.ini");
            t.Check(c.Save(nested), "save creates missing folder");
            t.Check(File.Exists(nested), "nested file exists");

            t.Check(!c.Save("bad:<>|path\0.ini"), "save to invalid path returns false, no throw");
        }

        private static void RunLoadEdgeCases(T t)
        {
            t.Section("Settings load edge cases");
            AppSettings missing = AppSettings.Load(Path.Combine(t.OutDir, "no_such_file_xyz.ini"));
            SameSettings(t, new AppSettings(), missing, "missing file gives defaults");

            string bad = Path.Combine(t.OutDir, "bad.ini");
            File.WriteAllText(bad,
                "SettingsVersion=2\r\n" +
                "this is garbage\r\n" +
                "# a comment\r\n" +
                "\r\n" +
                "KerfMm=99\r\n" +
                "LastLayerCount=9\r\n" +
                "PxPerMm=abc\r\n" +
                "NoSuchKey=5\r\n" +
                "TinyAreaMm2=-4\r\n" +
                "LastWidthMm=1\r\n" +
                "WoodColor1=#zzzzzz\r\n" +
                "Units=weird\r\n" +
                "KerfMm=NaN\r\n", new System.Text.UTF8Encoding(false));
            AppSettings g = AppSettings.Load(bad);
            t.Near(2.0, g.KerfMm, 1e-9, "KerfMm 99 clamped to 2 (NaN line ignored)");
            t.Equal(4, g.LastLayerCount, "LastLayerCount 9 clamped to 4 (version 2 file)");
            t.Near(10.0, g.PxPerMm, 1e-9, "PxPerMm abc keeps default");
            t.Near(0.0, g.TinyAreaMm2, 1e-9, "TinyAreaMm2 -4 clamped to 0");
            t.Near(5.0, g.LastWidthMm, 1e-9, "LastWidthMm 1 clamped to 5");
            t.Equal(new AppSettings().WoodColor, g.WoodColor, "invalid colour keeps default");
            t.Equal(Units.Millimeters, g.Units, "invalid units keeps default");

            string upper = Path.Combine(t.OutDir, "upper.ini");
            File.WriteAllText(upper, "SettingsVersion=2\r\nKerfMm=1.5\r\nLastLayerCount=0\r\nPxPerMm=40\r\n", new System.Text.UTF8Encoding(false));
            AppSettings u = AppSettings.Load(upper);
            t.Near(1.5, u.KerfMm, 1e-9, "KerfMm 1.5 kept");
            t.Equal(1, u.LastLayerCount, "LastLayerCount 0 clamped to 1");
            t.Near(40.0, u.PxPerMm, 1e-9, "PxPerMm 40 kept");
        }

        private static void RunVersionMigration(T t)
        {
            t.Section("Settings version migration");
            string noVersion = Path.Combine(t.OutDir, "v_none.ini");
            File.WriteAllText(noVersion, "KerfMm=0.3\r\nLastLayerCount=3\r\n", new System.Text.UTF8Encoding(false));
            t.Equal(2, AppSettings.Load(noVersion).LastLayerCount, "no SettingsVersion + LastLayerCount=3 loads as 2");
            t.Near(0.3, AppSettings.Load(noVersion).KerfMm, 1e-9, "migration keeps other values");

            string v1 = Path.Combine(t.OutDir, "v_one.ini");
            File.WriteAllText(v1, "SettingsVersion=1\r\nLastLayerCount=4\r\n", new System.Text.UTF8Encoding(false));
            t.Equal(2, AppSettings.Load(v1).LastLayerCount, "SettingsVersion=1 + LastLayerCount=4 loads as 2");

            string v2 = Path.Combine(t.OutDir, "v_two.ini");
            File.WriteAllText(v2, "SettingsVersion=2\r\nLastLayerCount=3\r\n", new System.Text.UTF8Encoding(false));
            t.Equal(3, AppSettings.Load(v2).LastLayerCount, "SettingsVersion=2 + LastLayerCount=3 loads as 3");

            string v2Low = Path.Combine(t.OutDir, "v_two_low.ini");
            File.WriteAllText(v2Low, "SettingsVersion=2\r\nLastLayerCount=0\r\n", new System.Text.UTF8Encoding(false));
            t.Equal(1, AppSettings.Load(v2Low).LastLayerCount, "SettingsVersion=2 + LastLayerCount=0 clamps to 1");
        }

        private static void RunSheetAndModeLoad(T t)
        {
            t.Section("Settings sheet, colour and mode load");
            string path = Path.Combine(t.OutDir, "sheet_load.ini");
            File.WriteAllText(path,
                "SettingsVersion=2\r\n" +
                "SheetWidthMm=10\r\n" +
                "SheetHeightMm=5000\r\n" +
                "WoodColor=#ABCDEF\r\n" +
                "LastExportMode=SHEET\r\n", new System.Text.UTF8Encoding(false));
            AppSettings s = AppSettings.Load(path);
            t.Near(50.0, s.SheetWidthMm, 1e-9, "SheetWidthMm 10 clamped to 50");
            t.Near(2000.0, s.SheetHeightMm, 1e-9, "SheetHeightMm 5000 clamped to 2000");
            t.Equal(Color.FromArgb(0xAB, 0xCD, 0xEF), s.WoodColor, "WoodColor #ABCDEF loads");
            t.Equal(ExportMode.Sheet, s.LastExportMode, "LastExportMode SHEET (any case) loads as Sheet");

            string bad = Path.Combine(t.OutDir, "sheet_bad.ini");
            File.WriteAllText(bad,
                "SettingsVersion=2\r\n" +
                "SheetWidthMm=abc\r\n" +
                "WoodColor=#12345\r\n" +
                "LastExportMode=weird\r\n", new System.Text.UTF8Encoding(false));
            AppSettings b = AppSettings.Load(bad);
            t.Near(304.8, b.SheetWidthMm, 1e-9, "bad SheetWidthMm keeps default");
            t.Equal(Color.FromArgb(0xE3, 0xC7, 0x9A), b.WoodColor, "bad WoodColor keeps default");
            t.Equal(ExportMode.Layers, b.LastExportMode, "bad LastExportMode keeps Layers");
        }

        private static void RunClone(T t)
        {
            t.Section("Settings clone");
            AppSettings c = new AppSettings();
            c.Units = Units.Inches;
            c.DefaultOutputFolder = @"C:\Laser Out";
            c.WoodColor = Color.FromArgb(0x11, 0x22, 0x33);
            c.SheetWidthMm = 500;
            c.SheetHeightMm = 600;
            c.LastExportMode = ExportMode.Sheet;
            AppSettings k = c.Clone();
            SameSettings(t, c, k, "clone equal to original");
            t.Equal(Color.FromArgb(0x11, 0x22, 0x33), k.WoodColor, "clone copies WoodColor");
            t.Near(500, k.SheetWidthMm, 1e-9, "clone copies SheetWidthMm");
            t.Near(600, k.SheetHeightMm, 1e-9, "clone copies SheetHeightMm");
            t.Equal(ExportMode.Sheet, k.LastExportMode, "clone copies LastExportMode");

            k.WoodColor = Color.Black;
            t.Check(c.WoodColor != Color.Black, "clone colour change does not leak");
            k.DefaultOutputFolder = "changed";
            t.Equal(@"C:\Laser Out", c.DefaultOutputFolder, "clone string change does not leak");
            k.Units = Units.Millimeters;
            t.Equal(Units.Inches, c.Units, "clone units change does not leak");
            k.SheetWidthMm = 90;
            t.Near(500, c.SheetWidthMm, 1e-9, "clone sheet size change does not leak");
        }

        private static void RunUnitConv(T t)
        {
            t.Section("UnitConv");
            t.Near(1.0, UnitConv.ToDisplay(25.4, Units.Inches), 1e-12, "25.4 mm -> 1 in");
            t.Near(25.4, UnitConv.FromDisplay(1.0, Units.Inches), 1e-12, "1 in -> 25.4 mm");
            t.Near(80.0, UnitConv.FromDisplay(UnitConv.ToDisplay(80.0, Units.Inches), Units.Inches), 1e-9, "round trip inches");
            t.Near(12.34, UnitConv.FromDisplay(UnitConv.ToDisplay(12.34, Units.Millimeters), Units.Millimeters), 1e-12, "round trip mm");
            t.Equal("80.0 mm", UnitConv.Format(80, Units.Millimeters), "Format 80 mm");
            t.Equal("1.000 in", UnitConv.Format(25.4, Units.Inches), "Format 25.4 in");
            t.Equal("mm", UnitConv.Suffix(Units.Millimeters), "suffix mm");
            t.Equal("in", UnitConv.Suffix(Units.Inches), "suffix in");
            t.Equal("3.0 mm\u00b2", UnitConv.FormatArea(3, Units.Millimeters), "FormatArea mm");
            t.Near(3.0 / 645.16, UnitConv.AreaToDisplay(3, Units.Inches), 1e-12, "area to in2");
            t.Near(3.0, UnitConv.AreaFromDisplay(UnitConv.AreaToDisplay(3, Units.Inches), Units.Inches), 1e-9, "area round trip");
            t.Equal("10.0 px/mm (254 DPI)", UnitConv.FormatResolution(10, Units.Millimeters), "FormatResolution mm");
            t.Equal("254 DPI (10.0 px/mm)", UnitConv.FormatResolution(10, Units.Inches), "FormatResolution in");
        }

        private static void RunExporterNames(T t)
        {
            t.Section("Exporter names");
            t.Equal(@"C:\x\My_Art_layers", Exporter.OutputFolderFor(@"C:\x\My Art.png", ""), "output folder next to source");
            t.Equal(@"C:\x\My_Art_layers", Exporter.OutputFolderFor(@"C:\x\My Art.png", "   "), "blank-space default means next to source");
            t.Equal(@"D:\Out\My_Art_layers", Exporter.OutputFolderFor(@"C:\x\My Art.png", @"D:\Out"), "default folder used");
            t.Equal("a_b__c", Exporter.SafeName("a<b>:c"), "SafeName invalid chars");
            t.Equal("design", Exporter.SafeName("  "), "SafeName blank -> design");
            t.Equal("My_Art", Exporter.SafeName("My Art"), "SafeName spaces");
            t.Equal("art_sizes.txt", Exporter.SizesFileName("art"), "sizes file name");
        }

        private static void RunExporterPlan(T t)
        {
            t.Section("Exporter plan");
            LayerResult r = new LayerResult();
            r.LayerCount = 3;
            r.Cutouts = new GrayImage[4];
            r.Engraves = new GrayImage[4];
            for (int k = 1; k <= 3; k++) r.Cutouts[k] = GrayImage.Filled(4, 4, 255);
            for (int k = 2; k <= 3; k++) r.Engraves[k] = GrayImage.Filled(4, 4, 255);

            List<ExportFile> files = Exporter.PlanFiles("art", r);
            t.Equal(5, files.Count, "3 layers with engraving on L1, L2 -> 5 files");
            if (files.Count == 5)
            {
                string[] names = { "art_L0_cutout.png", "art_L1_engrave.png", "art_L1_cutout.png", "art_L2_engrave.png", "art_L2_cutout.png" };
                for (int i = 0; i < 5; i++) t.Equal(names[i], files[i].FileName, "file order " + i);
                t.Equal("Background (layer 0) - cutout (LaserGRBL: Vectorize)", files[0].Description, "L0 cutout description");
                t.Equal("Layer 1 - engrave (LaserGRBL: Line To Line, Grayscale)", files[1].Description, "L1 engrave description");
                t.Equal("Layer 1 - cutout (LaserGRBL: Vectorize)", files[2].Description, "L1 cutout description");
                t.Equal("Layer 2 - engrave (LaserGRBL: Line To Line, Grayscale)", files[3].Description, "L2 engrave description");
                t.Equal("Layer 2 - cutout (LaserGRBL: Vectorize)", files[4].Description, "L2 cutout description");
                t.Check(ReferenceEquals(files[0].Image, r.Cutouts[1]), "L0 cutout uses Cutouts[1]");
                t.Check(ReferenceEquals(files[1].Image, r.Engraves[2]), "L1 engrave uses Engraves[2]");
                t.Check(ReferenceEquals(files[4].Image, r.Cutouts[3]), "L2 cutout uses Cutouts[3]");
            }

            // Nothing engraved: null array and all-null entries both give cutouts only.
            LayerResult two = new LayerResult();
            two.LayerCount = 2;
            two.Cutouts = new GrayImage[3];
            two.Cutouts[1] = GrayImage.Filled(4, 4, 255);
            two.Cutouts[2] = GrayImage.Filled(4, 4, 255);
            two.Engraves = null;
            List<ExportFile> twoFiles = Exporter.PlanFiles("art", two);
            t.Equal(2, twoFiles.Count, "2 layers, Engraves null -> 2 files");
            if (twoFiles.Count == 2)
            {
                t.Equal("art_L0_cutout.png", twoFiles[0].FileName, "2 layers first name L0 cutout");
                t.Equal("art_L1_cutout.png", twoFiles[1].FileName, "2 layers second name L1 cutout");
            }
            two.Engraves = new GrayImage[3];
            t.Equal(2, Exporter.PlanFiles("art", two).Count, "2 layers, all-null engraves skipped");

            // Engrave on the background (level 1) comes before its cutout.
            LayerResult bg = new LayerResult();
            bg.LayerCount = 1;
            bg.Cutouts = new GrayImage[2];
            bg.Engraves = new GrayImage[2];
            bg.Cutouts[1] = GrayImage.Filled(4, 4, 255);
            bg.Engraves[1] = GrayImage.Filled(4, 4, 200);
            List<ExportFile> bgFiles = Exporter.PlanFiles("art", bg);
            t.Equal(2, bgFiles.Count, "1 layer with engraving -> 2 files");
            if (bgFiles.Count == 2)
            {
                t.Equal("art_L0_engrave.png", bgFiles[0].FileName, "background engrave first");
                t.Equal("art_L0_cutout.png", bgFiles[1].FileName, "background cutout second");
                t.Equal("Background (layer 0) - engrave (LaserGRBL: Line To Line, Grayscale)", bgFiles[0].Description, "background engrave description");
            }

            LayerResult one = new LayerResult();
            one.LayerCount = 1;
            one.Cutouts = new GrayImage[2];
            one.Cutouts[1] = GrayImage.Filled(4, 4, 255);
            List<ExportFile> oneFiles = Exporter.PlanFiles("art", one);
            t.Equal(1, oneFiles.Count, "1 layer -> 1 file");
            t.Equal("art_L0_cutout.png", oneFiles[0].FileName, "1 layer file name");
        }

        private static SheetResult MakeSheet(int count, bool[] engraveOn)
        {
            SheetResult s = new SheetResult();
            s.SheetWidthMm = 304.8;
            s.SheetHeightMm = 304.8;
            s.SheetWidthPx = 3048;
            s.SheetHeightPx = 3048;
            s.SheetCount = count;
            s.CutSheets = new GrayImage[count];
            s.EngraveSheets = new GrayImage[count];
            for (int i = 0; i < count; i++)
            {
                s.CutSheets[i] = GrayImage.Filled(4, 4, 255);
                if (engraveOn != null && engraveOn[i]) s.EngraveSheets[i] = GrayImage.Filled(4, 4, 128);
            }
            return s;
        }

        private static void RunSheetPlan(T t)
        {
            t.Section("Exporter sheet plan");
            SheetResult one = MakeSheet(1, null);
            List<ExportFile> oneFiles = Exporter.PlanSheetFiles("art", one);
            t.Equal(1, oneFiles.Count, "1 sheet, no engraving -> 1 file");
            if (oneFiles.Count == 1)
            {
                t.Equal("art_sheet_cutout.png", oneFiles[0].FileName, "1 sheet cutout name");
                t.Equal("Sheet 1 - cutout, all layers (LaserGRBL: Vectorize)", oneFiles[0].Description, "1 sheet cutout description");
                t.Check(ReferenceEquals(oneFiles[0].Image, one.CutSheets[0]), "1 sheet cutout uses CutSheets[0]");
            }

            SheetResult oneEng = MakeSheet(1, new bool[] { true });
            List<ExportFile> oneEngFiles = Exporter.PlanSheetFiles("art", oneEng);
            t.Equal(2, oneEngFiles.Count, "1 sheet with engraving -> 2 files");
            if (oneEngFiles.Count == 2)
            {
                t.Equal("art_sheet_engrave.png", oneEngFiles[0].FileName, "1 sheet engrave first");
                t.Equal("art_sheet_cutout.png", oneEngFiles[1].FileName, "1 sheet cutout second");
                t.Equal("Sheet 1 - engrave, all layers (LaserGRBL: Line To Line, Grayscale)", oneEngFiles[0].Description, "sheet engrave description");
                t.Check(ReferenceEquals(oneEngFiles[0].Image, oneEng.EngraveSheets[0]), "sheet engrave uses EngraveSheets[0]");
            }

            SheetResult two = MakeSheet(2, new bool[] { false, true });
            List<ExportFile> twoFiles = Exporter.PlanSheetFiles("art", two);
            t.Equal(3, twoFiles.Count, "2 sheets, engraving on sheet 2 only -> 3 files");
            if (twoFiles.Count == 3)
            {
                t.Equal("art_sheet1_cutout.png", twoFiles[0].FileName, "sheet 1 cutout (no engrave)");
                t.Equal("art_sheet2_engrave.png", twoFiles[1].FileName, "sheet 2 engrave");
                t.Equal("art_sheet2_cutout.png", twoFiles[2].FileName, "sheet 2 cutout");
                t.Equal("Sheet 2 - cutout, all layers (LaserGRBL: Vectorize)", twoFiles[2].Description, "sheet 2 cutout description");
            }
        }

        private static void RunSizesAndWrite(T t)
        {
            t.Section("Exporter sizes text and writing");
            LayerResult r = new LayerResult();
            r.LayerCount = 3;
            r.Cutouts = new GrayImage[4];
            r.Engraves = new GrayImage[4];
            for (int k = 1; k <= 3; k++) r.Cutouts[k] = GrayImage.Filled(4, 4, 255);
            for (int k = 2; k <= 3; k++) r.Engraves[k] = GrayImage.Filled(4, 4, 255);
            List<ExportFile> files = Exporter.PlanFiles("art", r);

            ProcessedSource src = new ProcessedSource();
            src.Gray = new GrayImage(840, 870);
            src.PxPerMm = 10;
            src.DesignWidthMm = 80;
            src.DesignHeightMm = 83;

            string mm = Exporter.BuildSizesText("art", src, r, files, Units.Millimeters, 0.2);
            t.Check(mm.Contains("LaserLayer - art"), "sizes title line");
            t.Check(mm.Contains("Import EVERY file at exactly: 84.0 mm x 87.0 mm"), "sizes W x H line in mm");
            t.Check(mm.Contains("Do not press AutoTrim"), "sizes AutoTrim warning");
            t.Check(mm.Contains("For each layer, run the engrave file first (if there is one), then the cutout file, without moving the material."),
                "sizes engrave-first line after AutoTrim line");
            t.Check(mm.Contains("840 x 870 px"), "sizes canvas pixels");
            t.Check(mm.Contains("Assembly: glue layer 1 on the background, layer 2 on layer 1. Edges line up with the layer below."),
                "sizes assembly line for 3 layers");
            foreach (ExportFile f in files)
                t.Check(mm.Contains(f.FileName + "  -  " + f.Description), "sizes lists " + f.FileName);

            string inch = Exporter.BuildSizesText("art", src, r, files, Units.Inches, 0.2);
            t.Check(inch.Contains("3.307 in x 3.425 in  [84.0 mm x 87.0 mm]"), "sizes W x H line in inches with mm brackets");

            LayerResult one = new LayerResult();
            one.LayerCount = 1;
            one.Cutouts = new GrayImage[2];
            one.Cutouts[1] = GrayImage.Filled(4, 4, 255);
            string oneText = Exporter.BuildSizesText("art", src, one, Exporter.PlanFiles("art", one), Units.Millimeters, 0.2);
            t.Check(oneText.Contains("Assembly: one layer, nothing to glue."), "sizes one-layer assembly line");

            // Sheet sizes text
            SheetResult sheet = MakeSheet(1, new bool[] { true });
            sheet.Placements.Add(new SheetPlacement { Level = 1, Sheet = 0, X = 0, Y = 0, Label = "art - Background" });
            sheet.Placements.Add(new SheetPlacement { Level = 2, Sheet = 0, X = 840, Y = 0, Label = "art - Layer 1" });
            sheet.Placements.Add(new SheetPlacement { Level = 3, Sheet = 0, X = 840, Y = 870, Label = "art - Layer 2" });
            List<ExportFile> sheetFiles = Exporter.PlanSheetFiles("art", sheet);
            string sm = Exporter.BuildSheetSizesText("art", src, r, sheet, sheetFiles, Units.Millimeters, 0.2);
            t.Check(sm.Contains("LaserLayer - art"), "sheet sizes title");
            t.Check(sm.Contains("304.8 mm x 304.8 mm"), "sheet sizes contain sheet size");
            t.Check(sm.Contains("Run the engrave file first, then the cutout file, without moving the material."), "sheet sizes engrave-first line");
            t.Check(sm.Contains("Layer 1 at 84.0 mm, 0.0 mm"), "sheet sizes Layer 1 position");
            t.Check(sm.Contains("Background at 0.0 mm, 0.0 mm"), "sheet sizes Background position");
            t.Check(sm.Contains("Layer 2 at 84.0 mm, 87.0 mm"), "sheet sizes Layer 2 position");
            t.Check(sm.Contains("Do not press AutoTrim"), "sheet sizes keeps the AutoTrim warning");
            foreach (ExportFile f in sheetFiles)
                t.Check(sm.Contains(f.FileName + "  -  " + f.Description), "sheet sizes lists " + f.FileName);

            string smIn = Exporter.BuildSheetSizesText("art", src, r, sheet, sheetFiles, Units.Inches, 0.2);
            t.Check(smIn.Contains("12.000 in x 12.000 in  [304.8 mm x 304.8 mm]"), "sheet sizes inches with mm brackets");
            t.Check(smIn.Contains("Layer 1 at 3.307 in, 0.000 in"), "sheet sizes Layer 1 position in inches");

            string folder = Path.Combine(t.OutDir, "wa_out");
            try
            {
                Exporter.WriteAll(folder, "art", files, 254, mm);
            }
            catch (NotImplementedException)
            {
                // PngWriter is a stub in this isolated build; only the folder creation is checked.
            }
            t.Check(Directory.Exists(folder), "WriteAll creates folder");

            File.WriteAllText(Path.Combine(t.OutDir, "fe_here.png"), "x");
            List<string> found = Exporter.FindExisting(t.OutDir, new string[] { "fe_here.png", "fe_missing.png" });
            t.Equal(1, found.Count, "FindExisting finds one of two");
            if (found.Count == 1) t.Equal(Path.Combine(t.OutDir, "fe_here.png"), found[0], "FindExisting full path");
        }

        private static void RunFindStale(T t)
        {
            t.Section("Exporter stale files");
            string folder = Path.Combine(t.OutDir, "stale_test");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            string[] onDisk = { "art_L0_cutout.png", "art_L1_cutout.png", "art_L3_cutout.png",
                                "art_sheet2_cutout.png", "art_sheet_engrave.png", "other_L3_cutout.png", "art_sizes.txt" };
            foreach (string name in onDisk) File.WriteAllText(Path.Combine(folder, name), "x");

            List<ExportFile> keep = new List<ExportFile>();
            keep.Add(new ExportFile { FileName = "art_L0_cutout.png" });
            keep.Add(new ExportFile { FileName = "art_L1_cutout.png" });

            List<string> stale = Exporter.FindStale(folder, "art", keep);
            List<string> staleNames = new List<string>();
            foreach (string p in stale) staleNames.Add(Path.GetFileName(p));
            t.Equal(3, stale.Count, "3 stale files found");
            t.Check(staleNames.Contains("art_L3_cutout.png"), "stale old layer name art_L3_cutout.png");
            t.Check(staleNames.Contains("art_sheet2_cutout.png"), "stale old sheet name art_sheet2_cutout.png");
            t.Check(staleNames.Contains("art_sheet_engrave.png"), "stale sheet engrave name");
            t.Check(!staleNames.Contains("art_L1_cutout.png"), "kept file not stale");
            t.Check(!staleNames.Contains("other_L3_cutout.png"), "other design not stale");
            t.Check(!staleNames.Contains("art_sizes.txt"), "sizes file not stale");

            t.Equal(0, Exporter.FindStale(Path.Combine(t.OutDir, "no_such_folder_xyz"), "art", keep).Count, "missing folder -> none");
        }

        private static void SameSettings(T t, AppSettings x, AppSettings y, string tag)
        {
            t.Equal(x.Units, y.Units, tag + ": Units");
            t.Near(x.KerfMm, y.KerfMm, 1e-9, tag + ": KerfMm");
            t.Near(x.PxPerMm, y.PxPerMm, 1e-9, tag + ": PxPerMm");
            t.Near(x.TinyAreaMm2, y.TinyAreaMm2, 1e-9, tag + ": TinyAreaMm2");
            t.Equal(x.DefaultOutputFolder, y.DefaultOutputFolder, tag + ": DefaultOutputFolder");
            t.Near(x.LastWidthMm, y.LastWidthMm, 1e-9, tag + ": LastWidthMm");
            t.Equal(x.LastLayerCount, y.LastLayerCount, tag + ": LastLayerCount");
            t.Equal(x.LastOpenFolder, y.LastOpenFolder, tag + ": LastOpenFolder");
            t.Equal(x.WoodColor, y.WoodColor, tag + ": WoodColor");
            t.Near(x.SheetWidthMm, y.SheetWidthMm, 1e-9, tag + ": SheetWidthMm");
            t.Near(x.SheetHeightMm, y.SheetHeightMm, 1e-9, tag + ": SheetHeightMm");
            t.Equal(x.LastExportMode, y.LastExportMode, tag + ": LastExportMode");
        }
    }
}
