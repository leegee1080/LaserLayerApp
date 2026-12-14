// Exporter.cs - OWNER: agent C. Output folder, file names, sizes note and writing files.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace LaserLayer
{
    public static class Exporter
    {
        /// <summary>
        /// Folder the files go to: (defaultFolder if not blank, else the source image's folder) + "\" +
        /// SafeName(source file name without extension) + "_layers".
        /// </summary>
        public static string OutputFolderFor(string sourcePath, string defaultFolder)
        {
            string baseName = SafeName(Path.GetFileNameWithoutExtension(sourcePath ?? ""));
            string parent = string.IsNullOrWhiteSpace(defaultFolder)
                ? Path.GetDirectoryName(sourcePath ?? "")
                : defaultFolder;
            return Path.Combine(parent ?? "", baseName + "_layers");
        }

        /// <summary>
        /// Base name of a sheet export: the first 3 letters of each design on it (after SafeName), in sheet order,
        /// each design once, joined with '-': e.g. "ori-Axe". A name shorter than 3 letters is used whole.
        /// No designs -> "sheet".
        /// </summary>
        public static string SheetBaseName(IEnumerable<string> designNames)
        {
            List<string> parts = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (designNames != null)
            {
                foreach (string raw in designNames)
                {
                    string n = SafeName(raw);
                    if (!seen.Add(n)) continue;
                    parts.Add(n.Length > 3 ? n.Substring(0, 3) : n);
                }
            }
            return parts.Count == 0 ? "sheet" : string.Join("-", parts.ToArray());
        }

        /// <summary>Folder of a sheet export: (defaultFolder if not blank, else the source image's folder) + "\" +
        /// sheetBaseName + "_sheet".</summary>
        public static string SheetOutputFolderFor(string sourcePath, string defaultFolder, string sheetBaseName)
        {
            string parent = string.IsNullOrWhiteSpace(defaultFolder)
                ? Path.GetDirectoryName(sourcePath ?? "")
                : defaultFolder;
            return Path.Combine(parent ?? "", (string.IsNullOrEmpty(sheetBaseName) ? "sheet" : sheetBaseName) + "_sheet");
        }

        /// <summary>Replace characters from Path.GetInvalidFileNameChars() and spaces with '_', trim;
        /// empty -> "design".</summary>
        public static string SafeName(string baseName)
        {
            string s = (baseName ?? "").Trim();
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c == ' ' || Array.IndexOf(invalid, c) >= 0) sb.Append('_');
                else sb.Append(c);
            }
            string result = sb.ToString();
            return result.Length == 0 ? "design" : result;
        }

        /// <summary>
        /// Files in cut order. For level k = 1..LayerCount (layer tag Lk-1, see LayerNaming.Tag): if
        /// Engraves[k] is not null, "{base}_{Tag}_engrave.png" first (Description "{LongName} - engrave
        /// (LaserGRBL: Line To Line, Grayscale)"), then always "{base}_{Tag}_cutout.png" (Description
        /// "{LongName} - cutout (LaserGRBL: Vectorize)"). Images = Engraves[k] / Cutouts[k].
        /// E.g. 2 layers with nothing engraved: "{base}_L0_cutout.png", "{base}_L1_cutout.png".
        /// </summary>
        public static List<ExportFile> PlanFiles(string baseName, LayerResult result)
        {
            List<ExportFile> files = new List<ExportFile>();
            for (int k = 1; k <= result.LayerCount; k++)
            {
                string tag = LayerNaming.Tag(k);
                string longName = LayerNaming.LongName(k);
                GrayImage engrave = (result.Engraves != null && k < result.Engraves.Length) ? result.Engraves[k] : null;
                if (engrave != null)
                {
                    files.Add(new ExportFile
                    {
                        FileName = baseName + "_" + tag + "_engrave.png",
                        Image = engrave,
                        Description = longName + " - engrave (LaserGRBL: Line To Line, Grayscale)"
                    });
                }
                files.Add(new ExportFile
                {
                    FileName = baseName + "_" + tag + "_cutout.png",
                    Image = result.Cutouts != null && k < result.Cutouts.Length ? result.Cutouts[k] : null,
                    Description = longName + " - cutout (LaserGRBL: Vectorize)"
                });
            }
            return files;
        }

        /// <summary>
        /// Sheet export files, per sheet: engrave (only if the sheet has engraving) then cutout.
        /// One sheet: "{base}_sheet_engrave.png", "{base}_sheet_cutout.png".
        /// Several: "{base}_sheet1_engrave.png", "{base}_sheet1_cutout.png", "{base}_sheet2_..." ...
        /// Descriptions: "Sheet 1 - engrave, all layers (LaserGRBL: Line To Line, Grayscale)",
        ///               "Sheet 1 - cutout, all layers (LaserGRBL: Vectorize)".
        /// </summary>
        public static List<ExportFile> PlanSheetFiles(string baseName, SheetResult sheet)
        {
            List<ExportFile> files = new List<ExportFile>();
            for (int s = 0; s < sheet.SheetCount; s++)
            {
                string stem = sheet.SheetCount == 1 ? "sheet" : "sheet" + (s + 1).ToString(CultureInfo.InvariantCulture);
                string number = (s + 1).ToString(CultureInfo.InvariantCulture);
                GrayImage engrave = (sheet.EngraveSheets != null && s < sheet.EngraveSheets.Length) ? sheet.EngraveSheets[s] : null;
                if (engrave != null)
                {
                    files.Add(new ExportFile
                    {
                        FileName = baseName + "_" + stem + "_engrave.png",
                        Image = engrave,
                        Description = "Sheet " + number + " - engrave, all layers (LaserGRBL: Line To Line, Grayscale)"
                    });
                }
                files.Add(new ExportFile
                {
                    FileName = baseName + "_" + stem + "_cutout.png",
                    Image = sheet.CutSheets != null && s < sheet.CutSheets.Length ? sheet.CutSheets[s] : null,
                    Description = "Sheet " + number + " - cutout, all layers (LaserGRBL: Vectorize)"
                });
            }
            return files;
        }

        /// <summary>
        /// Sizes note for the sheet export (Windows line endings): title, "Import BOTH files of each sheet at
        /// exactly: W x H" (sheet size; mm in brackets when units are inches), the same-offset line without the
        /// AutoTrim line, "Run the engrave file first, then the cutout file, without moving the material.", where each
        /// layer sits on each sheet ("Sheet 1: Background at 0.0 mm, 0.0 mm; Layer 1 at 84.0 mm, 0.0 mm; ..."
        /// measured from the top-left of the sheet), design size, resolution, kerf, layer count, the file list and
        /// the assembly line.
        /// </summary>
        public static string BuildSheetSizesText(string baseName, ProcessedSource src, LayerResult result, SheetResult sheet,
            List<ExportFile> files, Units units, double kerfMm)
        {
            return BuildSheetSizesText(baseName, SheetBuilder.ItemsFor(baseName, src, result), sheet, files, units, kerfMm);
        }

        /// <summary>
        /// Sizes note for a sheet that holds one or more designs (Windows line endings): title, the import size
        /// line, the same-offset and AutoTrim lines, the engrave-first line, "Sheets: N", then per sheet the label
        /// and position of every placement ("Sheet 1: Axel - Background at 0.0 mm, 0.0 mm; Axel - Layer 1 at 84.0 mm,
        /// 0.0 mm; ... from the top-left of the sheet"), a "Designs:" section with one line per design
        /// ("Axel: 80.0 mm x 91.1 mm, 2 layers"), resolution, cell grid, kerf, the file list and the assembly line.
        /// Positions are placement pixels divided by sheet.Grid.PxPerMm (items' resolution if Grid is null).
        /// </summary>
        public static string BuildSheetSizesText(string baseName, IList<SheetItem> items, SheetResult sheet,
            List<ExportFile> files, Units units, double kerfMm)
        {
            double pxPerMm = SheetPxPerMm(items, sheet);
            StringBuilder sb = new StringBuilder();
            sb.Append("LaserLayer - " + baseName + "\r\n\r\n");

            string size = UnitConv.Format(sheet.SheetWidthMm, units) + " x " + UnitConv.Format(sheet.SheetHeightMm, units);
            if (units == Units.Inches)
            {
                size += "  [" + UnitConv.Format(sheet.SheetWidthMm, Units.Millimeters) + " x "
                        + UnitConv.Format(sheet.SheetHeightMm, Units.Millimeters) + "]";
            }
            sb.Append("Import BOTH files of each sheet at exactly: " + size + "\r\n");
            sb.Append("Use the same X/Y offset for both files of a sheet. Do not press AutoTrim.\r\n");
            sb.Append("Run the engrave file first, then the cutout file, without moving the material.\r\n");
            sb.Append("Sheets: " + sheet.SheetCount.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n");

            for (int s = 0; s < sheet.SheetCount; s++)
            {
                StringBuilder line = new StringBuilder();
                foreach (SheetPlacement p in sheet.Placements)
                {
                    if (p.Sheet != s) continue;
                    if (line.Length > 0) line.Append("; ");
                    double xMm = p.X / pxPerMm;
                    double yMm = p.Y / pxPerMm;
                    line.Append(p.Label + " at " + UnitConv.Format(xMm, units) + ", "
                                + UnitConv.Format(yMm, units));
                }
                sb.Append("Sheet " + (s + 1).ToString(CultureInfo.InvariantCulture) + ": " + line.ToString()
                          + " from the top-left of the sheet\r\n");
            }
            sb.Append("\r\n");

            // Designs in first-appearance order, one line each (layers of one design are grouped).
            List<string> designOrder = new List<string>();
            Dictionary<string, SheetItem> firstOf = new Dictionary<string, SheetItem>();
            Dictionary<string, int> layersOf = new Dictionary<string, int>();
            if (items != null)
            {
                foreach (SheetItem it in items)
                {
                    if (!firstOf.ContainsKey(it.Name))
                    {
                        designOrder.Add(it.Name);
                        firstOf[it.Name] = it;
                        layersOf[it.Name] = it.Result != null ? it.Result.LayerCount : 0;
                    }
                }
            }
            sb.Append("Designs:\r\n");
            foreach (string name in designOrder)
            {
                SheetItem it = firstOf[name];
                int layers = layersOf[name];
                sb.Append(name + ": " + UnitConv.Format(it.Src.DesignWidthMm, units) + " x "
                          + UnitConv.Format(it.Src.DesignHeightMm, units) + ", "
                          + layers.ToString(CultureInfo.InvariantCulture) + (layers == 1 ? " layer" : " layers") + "\r\n");
            }
            sb.Append("\r\n");

            sb.Append("Resolution: " + UnitConv.FormatResolution(pxPerMm, units) + "\r\n");
            if (sheet.Grid != null)
            {
                SheetGrid g = sheet.Grid;
                sb.Append("Cells: " + g.Cols.ToString(CultureInfo.InvariantCulture) + " x "
                          + g.Rows.ToString(CultureInfo.InvariantCulture) + " per sheet, each "
                          + UnitConv.Format(g.CellWidthPx / pxPerMm, units) + " x "
                          + UnitConv.Format(g.CellHeightPx / pxPerMm, units) + "\r\n");
            }
            sb.Append("Kerf compensation: " + UnitConv.Format(kerfMm, units) + "\r\n\r\n");

            foreach (ExportFile f in files)
                sb.Append(f.FileName + "  -  " + f.Description + "\r\n");
            sb.Append("\r\n");

            sb.Append("Assembly: for each design, glue layer 1 on its background, layer 2 on layer 1, ... "
                      + "Edges line up with the layer below.\r\n");
            return sb.ToString();
        }

        /// <summary>Pixels per mm of the sheet: sheet.Grid if present, else the first item's design resolution.</summary>
        private static double SheetPxPerMm(IList<SheetItem> items, SheetResult sheet)
        {
            if (sheet.Grid != null && sheet.Grid.PxPerMm > 0) return sheet.Grid.PxPerMm;
            if (items != null)
            {
                foreach (SheetItem it in items)
                    if (it.Src != null && it.Src.PxPerMm > 0) return it.Src.PxPerMm;
            }
            return 10.0;   // AppSettings default resolution
        }

        /// <summary>"{base}_sizes.txt"</summary>
        public static string SizesFileName(string baseName)
        {
            return baseName + "_sizes.txt";
        }

        /// <summary>
        /// Plain-text note (Windows line endings) containing, in this order:
        ///  - title line "LaserLayer - {base}" and a blank line
        ///  - "Import EVERY file at exactly: W x H" using UnitConv.Format in the chosen units; when units are
        ///    inches also add the millimetre values in brackets (LaserGRBL's dialog uses mm)
        ///  - "Use the same X/Y offset for every file. Do not press AutoTrim."
        ///  - "For each layer, run the engrave file first (if there is one), then the cutout file, without moving the material."
        ///  - design size (DesignWidthMm x DesignHeightMm), canvas pixels (W x H px), resolution
        ///    (UnitConv.FormatResolution), kerf compensation (UnitConv.Format(kerfMm)), layer count
        ///  - one line per file: "{FileName}  -  {Description}"
        ///  - a short "Assembly" line (see AssemblyLine)
        /// </summary>
        public static string BuildSizesText(string baseName, ProcessedSource src, LayerResult result,
            List<ExportFile> files, Units units, double kerfMm)
        {
            StringBuilder sb = new StringBuilder();
            double w = src.CanvasWidthMm;
            double h = src.CanvasHeightMm;

            sb.Append("LaserLayer - " + baseName + "\r\n\r\n");

            string size = UnitConv.Format(w, units) + " x " + UnitConv.Format(h, units);
            if (units == Units.Inches)
            {
                size += "  [" + UnitConv.Format(w, Units.Millimeters) + " x "
                        + UnitConv.Format(h, Units.Millimeters) + "]";
            }
            sb.Append("Import EVERY file at exactly: " + size + "\r\n");
            sb.Append("Use the same X/Y offset for every file. Do not press AutoTrim.\r\n");
            sb.Append("For each layer, run the engrave file first (if there is one), then the cutout file, without moving the material.\r\n\r\n");

            sb.Append("Design size: " + UnitConv.Format(src.DesignWidthMm, units) + " x "
                      + UnitConv.Format(src.DesignHeightMm, units) + "\r\n");
            sb.Append("Canvas: " + src.CanvasWidthPx.ToString(CultureInfo.InvariantCulture) + " x "
                      + src.CanvasHeightPx.ToString(CultureInfo.InvariantCulture) + " px\r\n");
            sb.Append("Resolution: " + UnitConv.FormatResolution(src.PxPerMm, units) + "\r\n");
            sb.Append("Kerf compensation: " + UnitConv.Format(kerfMm, units) + "\r\n");
            sb.Append("Layers: " + result.LayerCount.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n");

            foreach (ExportFile f in files)
                sb.Append(f.FileName + "  -  " + f.Description + "\r\n");
            sb.Append("\r\n");

            sb.Append(AssemblyLine(result.LayerCount) + "\r\n");
            return sb.ToString();
        }

        /// <summary>
        /// PNGs from an earlier export of the same design that this export will not overwrite, both the old
        /// (L1..L9) and the current (L0..L9, sheet, sheetN) names, e.g. "{base}_L3_cutout.png" or
        /// "{base}_sheet2_cutout.png". Full paths; empty if the folder is missing.
        /// </summary>
        public static List<string> FindStale(string folder, string baseName, List<ExportFile> files)
        {
            List<string> stale = new List<string>();
            if (!Directory.Exists(folder)) return stale;
            HashSet<string> keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ExportFile f in files) keep.Add(f.FileName);
            System.Text.RegularExpressions.Regex pattern = new System.Text.RegularExpressions.Regex(
                "^" + System.Text.RegularExpressions.Regex.Escape(baseName) + "_(L[0-9]|sheet[0-9]*)_(cutout|engrave)\\.png$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            foreach (string path in Directory.GetFiles(folder, baseName + "_*.png"))
            {
                string name = Path.GetFileName(path);
                if (pattern.IsMatch(name) && !keep.Contains(name)) stale.Add(path);
            }
            stale.Sort(StringComparer.OrdinalIgnoreCase);
            return stale;
        }

        /// <summary>Full paths of files (fileNames inside folder) that already exist.</summary>
        public static List<string> FindExisting(string folder, IEnumerable<string> fileNames)
        {
            List<string> found = new List<string>();
            foreach (string name in fileNames)
            {
                string path = Path.Combine(folder, name);
                if (File.Exists(path)) found.Add(path);
            }
            return found;
        }

        /// <summary>
        /// Create folder if needed, write each file with PngWriter.WriteGray8(path, image, dpi), then write
        /// sizesText to SizesFileName(baseName) as UTF-8. Overwrites existing files. Exceptions propagate.
        /// </summary>
        public static void WriteAll(string folder, string baseName, List<ExportFile> files, double dpi, string sizesText)
        {
            Directory.CreateDirectory(folder);
            foreach (ExportFile f in files)
                PngWriter.WriteGray8(Path.Combine(folder, f.FileName), f.Image, dpi);
            File.WriteAllText(Path.Combine(folder, SizesFileName(baseName)), sizesText ?? "", new UTF8Encoding(false));
        }

        /// <summary>
        /// "Assembly: glue layer 1 on the background, layer 2 on layer 1, ... Edges line up with the layer below."
        /// or "Assembly: one layer, nothing to glue." when there is only the background.
        /// </summary>
        private static string AssemblyLine(int layerCount)
        {
            if (layerCount <= 1) return "Assembly: one layer, nothing to glue.";
            StringBuilder sb = new StringBuilder();
            for (int k = 2; k <= layerCount; k++)
            {
                if (k > 2) sb.Append(", ");
                string below = k == 2 ? "the background" : "layer " + (k - 2).ToString(CultureInfo.InvariantCulture);
                sb.Append("layer " + (k - 1).ToString(CultureInfo.InvariantCulture) + " on " + below);
            }
            return "Assembly: glue " + sb.ToString() + ". Edges line up with the layer below.";
        }
    }
}
