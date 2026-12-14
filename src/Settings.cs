// Settings.cs - OWNER: agent C. Preferences (saved to an .ini file) and unit conversion helpers.
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace LaserLayer
{
    /// <summary>
    /// User preferences plus remembered values. Public fields with these exact defaults.
    /// File format: UTF-8 text, one "Key=Value" per line, keys exactly the field names, '#' lines are comments.
    /// Save writes "SettingsVersion=2" (CurrentVersion). Numbers use CultureInfo.InvariantCulture. Units saved as
    /// "mm" or "in". WoodColor (the one colour every layer is shown in) as "#RRGGBB"; the old per-layer keys
    /// WoodColor1..WoodColor4 of version 1 are ignored. LastExportMode saved as "layers" or "sheet".
    /// Unknown keys ignored; missing/invalid values keep the default; numbers are clamped: KerfMm 0..2,
    /// PxPerMm 2..40, TinyAreaMm2 0..100, LastWidthMm 5..2000, SheetWidthMm/SheetHeightMm 50..2000, LastLayerCount 1..4.
    /// Migration: a file without SettingsVersion, or with one below 2, was written by version 1 whose LastLayerCount
    /// default was 3, so its LastLayerCount is forced to 2 on load.
    /// Legend colours (Legend.CutLine, Engraved, ThroughHole, Merged, Selected) saved as LegendCutLine, LegendEngraved,
    /// LegendThroughHole, LegendMerged, LegendSelected, each "#RRGGBB". A missing or invalid one keeps its default; the
    /// keys were added within version 2, so no version bump. Clone deep-copies the legend.
    /// </summary>
    public sealed class AppSettings
    {
        public Units Units = Units.Millimeters;
        public double KerfMm = 0.2;
        public double PxPerMm = 10.0;
        public double TinyAreaMm2 = 3.0;
        public string DefaultOutputFolder = "";              // "" = next to the source image
        public double LastWidthMm = 80.0;
        public int LastLayerCount = 2;                       // background + layer 1
        public string LastOpenFolder = "";
        /// <summary>Every layer is shown in this one wood colour (engraving darkens it). Default #E3C79A.</summary>
        public Color WoodColor = Color.FromArgb(0xE3, 0xC7, 0x9A);
        /// <summary>Sheet size for the "one sheet" export, default 12 x 12 in.</summary>
        public double SheetWidthMm = 304.8;
        public double SheetHeightMm = 304.8;
        /// <summary>Last export choice: separate files per layer, or one sheet.</summary>
        public ExportMode LastExportMode = ExportMode.Layers;
        /// <summary>Colours of the Layers-page legend (cut line, engraved, through-hole, merged, selected).</summary>
        public LegendColors Legend = new LegendColors();
        /// <summary>File format version written by Save; files without it (version 1) had LastLayerCount default 3.</summary>
        public const int CurrentVersion = 2;
        /// <summary>SettingsVersion read by the last Load (0 = absent). Not copied by Clone.</summary>
        private int _fileVersion = 0;

        /// <summary>%APPDATA%\LaserLayer\settings.ini</summary>
        public static string DefaultPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "LaserLayer", "settings.ini");
        }

        public static AppSettings Load()
        {
            return Load(DefaultPath());
        }

        /// <summary>Never throws: a missing or unreadable file gives defaults.</summary>
        public static AppSettings Load(string path)
        {
            AppSettings s = new AppSettings();
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return s;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    try { ApplyLine(s, lines[i]); }
                    catch (Exception) { /* one bad line never spoils the rest */ }
                }
                // Version 1 files saved the old LastLayerCount default (3); force 2 for them.
                if (s._fileVersion < 2) s.LastLayerCount = 2;
                return s;
            }
            catch (Exception)
            {
                return new AppSettings();
            }
        }

        public bool Save()
        {
            return Save(DefaultPath());
        }

        /// <summary>Creates the folder if needed. Returns false (never throws) on any IO error.</summary>
        public bool Save(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                string dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                StringBuilder sb = new StringBuilder();
                sb.Append("# LaserLayer settings\r\n");
                sb.Append("SettingsVersion=" + CurrentVersion.ToString(CultureInfo.InvariantCulture) + "\r\n");
                sb.Append("Units=" + (Units == LaserLayer.Units.Inches ? "in" : "mm") + "\r\n");
                sb.Append("KerfMm=" + Num(KerfMm) + "\r\n");
                sb.Append("PxPerMm=" + Num(PxPerMm) + "\r\n");
                sb.Append("TinyAreaMm2=" + Num(TinyAreaMm2) + "\r\n");
                sb.Append("WoodColor=" + ColorText(WoodColor) + "\r\n");
                sb.Append("SheetWidthMm=" + Num(Clamp(SheetWidthMm, 50.0, 2000.0)) + "\r\n");
                sb.Append("SheetHeightMm=" + Num(Clamp(SheetHeightMm, 50.0, 2000.0)) + "\r\n");
                sb.Append("LastExportMode=" + (LastExportMode == ExportMode.Sheet ? "sheet" : "layers") + "\r\n");
                sb.Append("DefaultOutputFolder=" + (DefaultOutputFolder ?? "") + "\r\n");
                sb.Append("LastWidthMm=" + Num(LastWidthMm) + "\r\n");
                sb.Append("LastLayerCount=" + LastLayerCount.ToString(CultureInfo.InvariantCulture) + "\r\n");
                sb.Append("LastOpenFolder=" + (LastOpenFolder ?? "") + "\r\n");
                LegendColors lg = Legend ?? new LegendColors();
                sb.Append("LegendCutLine=" + ColorText(lg.CutLine) + "\r\n");
                sb.Append("LegendEngraved=" + ColorText(lg.Engraved) + "\r\n");
                sb.Append("LegendThroughHole=" + ColorText(lg.ThroughHole) + "\r\n");
                sb.Append("LegendMerged=" + ColorText(lg.Merged) + "\r\n");
                sb.Append("LegendSelected=" + ColorText(lg.Selected) + "\r\n");

                File.WriteAllText(full, sb.ToString(), new UTF8Encoding(false));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Copy of every setting.</summary>
        public AppSettings Clone()
        {
            AppSettings c = new AppSettings();
            c.Units = Units;
            c.KerfMm = KerfMm;
            c.PxPerMm = PxPerMm;
            c.TinyAreaMm2 = TinyAreaMm2;
            c.DefaultOutputFolder = DefaultOutputFolder;
            c.LastWidthMm = LastWidthMm;
            c.LastLayerCount = LastLayerCount;
            c.LastOpenFolder = LastOpenFolder;
            c.WoodColor = WoodColor;
            c.SheetWidthMm = SheetWidthMm;
            c.SheetHeightMm = SheetHeightMm;
            c.LastExportMode = LastExportMode;
            c.Legend = Legend == null ? new LegendColors() : Legend.Clone();
            return c;
        }

        // ---- helpers ----

        private static void ApplyLine(AppSettings s, string raw)
        {
            if (raw == null) return;
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') return;
            int eq = line.IndexOf('=');
            if (eq <= 0) return;
            string key = line.Substring(0, eq).Trim().ToLowerInvariant();
            string value = line.Substring(eq + 1).Trim();
            double d;
            int n;
            Color col;

            switch (key)
            {
                case "units":
                    string u = value.ToLowerInvariant();
                    if (u == "in" || u == "inches") s.Units = LaserLayer.Units.Inches;
                    else if (u == "mm" || u == "millimeters" || u == "millimetres") s.Units = LaserLayer.Units.Millimeters;
                    break;
                case "kerfmm":
                    if (TryNum(value, out d)) s.KerfMm = Clamp(d, 0.0, 2.0);
                    break;
                case "pxpermm":
                    if (TryNum(value, out d)) s.PxPerMm = Clamp(d, 2.0, 40.0);
                    break;
                case "tinyareamm2":
                    if (TryNum(value, out d)) s.TinyAreaMm2 = Clamp(d, 0.0, 100.0);
                    break;
                case "woodcolor":
                    if (TryParseColor(value, out col)) s.WoodColor = col;
                    break;
                case "sheetwidthmm":
                    if (TryNum(value, out d)) s.SheetWidthMm = Clamp(d, 50.0, 2000.0);
                    break;
                case "sheetheightmm":
                    if (TryNum(value, out d)) s.SheetHeightMm = Clamp(d, 50.0, 2000.0);
                    break;
                case "lastexportmode":
                    string m = value.ToLowerInvariant();
                    if (m == "layers") s.LastExportMode = ExportMode.Layers;
                    else if (m == "sheet") s.LastExportMode = ExportMode.Sheet;
                    break;
                case "settingsversion":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s._fileVersion = n;
                    break;
                case "defaultoutputfolder":
                    s.DefaultOutputFolder = value;
                    break;
                case "lastwidthmm":
                    if (TryNum(value, out d)) s.LastWidthMm = Clamp(d, 5.0, 2000.0);
                    break;
                case "lastlayercount":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                        s.LastLayerCount = Math.Min(4, Math.Max(1, n));
                    break;
                case "lastopenfolder":
                    s.LastOpenFolder = value;
                    break;
                case "legendcutline":
                    if (TryParseColor(value, out col)) s.Legend.CutLine = col;
                    break;
                case "legendengraved":
                    if (TryParseColor(value, out col)) s.Legend.Engraved = col;
                    break;
                case "legendthroughhole":
                    if (TryParseColor(value, out col)) s.Legend.ThroughHole = col;
                    break;
                case "legendmerged":
                    if (TryParseColor(value, out col)) s.Legend.Merged = col;
                    break;
                case "legendselected":
                    if (TryParseColor(value, out col)) s.Legend.Selected = col;
                    break;
            }
        }

        private static bool TryNum(string text, out double v)
        {
            v = 0.0;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static bool TryParseColor(string text, out Color color)
        {
            color = Color.Empty;
            if (text == null || text.Length != 7 || text[0] != '#') return false;
            int r, g, b;
            if (!int.TryParse(text.Substring(1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out r)) return false;
            if (!int.TryParse(text.Substring(3, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out g)) return false;
            if (!int.TryParse(text.Substring(5, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out b)) return false;
            color = Color.FromArgb(r, g, b);
            return true;
        }

        private static string ColorText(Color c)
        {
            return "#" + c.R.ToString("X2", CultureInfo.InvariantCulture)
                       + c.G.ToString("X2", CultureInfo.InvariantCulture)
                       + c.B.ToString("X2", CultureInfo.InvariantCulture);
        }

        private static string Num(double d)
        {
            return d.ToString("R", CultureInfo.InvariantCulture);
        }

        private static double Clamp(double v, double lo, double hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }

    /// <summary>Millimetre &lt;-&gt; display-unit helpers. All text uses InvariantCulture.</summary>
    public static class UnitConv
    {
        public const double MmPerInch = 25.4;

        public static double ToDisplay(double mm, Units u)
        {
            return u == Units.Inches ? mm / MmPerInch : mm;
        }

        public static double FromDisplay(double value, Units u)
        {
            return u == Units.Inches ? value * MmPerInch : value;
        }

        /// <summary>"mm" or "in".</summary>
        public static string Suffix(Units u)
        {
            return u == Units.Inches ? "in" : "mm";
        }

        /// <summary>Length text: mm -> "80.0 mm" (format "0.0#"), in -> "3.150 in" (format "0.000").</summary>
        public static string Format(double mm, Units u)
        {
            if (u == Units.Inches)
                return ToDisplay(mm, u).ToString("0.000", CultureInfo.InvariantCulture) + " in";
            return mm.ToString("0.0#", CultureInfo.InvariantCulture) + " mm";
        }

        public static double AreaToDisplay(double mm2, Units u)
        {
            return u == Units.Inches ? mm2 / (MmPerInch * MmPerInch) : mm2;
        }

        public static double AreaFromDisplay(double value, Units u)
        {
            return u == Units.Inches ? value * MmPerInch * MmPerInch : value;
        }

        /// <summary>mm -> "3.0 mm²" (format "0.0#"), in -> "0.0047 in²" (format "0.0000").</summary>
        public static string FormatArea(double mm2, Units u)
        {
            if (u == Units.Inches)
                return AreaToDisplay(mm2, u).ToString("0.0000", CultureInfo.InvariantCulture) + " in²";
            return mm2.ToString("0.0#", CultureInfo.InvariantCulture) + " mm²";
        }

        /// <summary>mm -> "10.0 px/mm (254 DPI)", in -> "254 DPI (10.0 px/mm)". DPI = pxPerMm * 25.4 rounded to integer.</summary>
        public static string FormatResolution(double pxPerMm, Units u)
        {
            string dpi = ((int)Math.Round(pxPerMm * MmPerInch)).ToString(CultureInfo.InvariantCulture);
            string px = pxPerMm.ToString("0.0#", CultureInfo.InvariantCulture);
            if (u == Units.Inches) return dpi + " DPI (" + px + " px/mm)";
            return px + " px/mm (" + dpi + " DPI)";
        }
    }
}
