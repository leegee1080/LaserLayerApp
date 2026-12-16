// ProjectFile.cs - OWNER: lead (Opus). Saves and loads a whole LaserLayer project (.laserlayer).
//
// Format: UTF-8 XML. The source image of every design is embedded as an 8-bit greyscale PNG (base64), so a
// project still opens when the original image file has moved; the greyscale values are exactly the ones the
// app works with, so nothing is lost. Numbers use the invariant culture. Edits and joins are stored with their
// normalised anchors, so they land on the same artwork after reloading (even at another resolution).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;

namespace LaserLayer
{
    public static class ProjectFile
    {
        public const string Extension = ".laserlayer";
        public const string Filter = "LaserLayer project (*.laserlayer)|*.laserlayer";
        public const int Version = 1;

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ------------------------------------------------------------------ save

        /// <summary>Write the project to path (via a temporary file, so a failed save never destroys the old one).</summary>
        public static void Save(string path, LaserLayerProject project)
        {
            if (project == null || project.Current == null) throw new ArgumentException("Nothing to save.");
            string full = Path.GetFullPath(path);
            string tmp = full + ".tmp";
            using (FileStream fs = File.Create(tmp)) Save(fs, project);
            if (File.Exists(full)) File.Delete(full);
            File.Move(tmp, full);
        }

        public static void Save(Stream stream, LaserLayerProject project)
        {
            XmlWriterSettings ws = new XmlWriterSettings();
            ws.Indent = true;
            ws.Encoding = new UTF8Encoding(false);
            using (XmlWriter w = XmlWriter.Create(stream, ws))
            {
                w.WriteStartDocument();
                w.WriteStartElement("LaserLayerProject");
                w.WriteAttributeString("version", Version.ToString(Inv));
                w.WriteAttributeString("exportMode", project.ExportMode == ExportMode.Sheet ? "sheet" : "layers");
                w.WriteAttributeString("step", project.Step.ToString(Inv));
                w.WriteAttributeString("pxPerMm", Num(project.PxPerMm));
                foreach (DesignRecipe d in project.Tray) WriteDesign(w, d, "tray");
                WriteDesign(w, project.Current, "current");
                w.WriteStartElement("Sheet");
                if (project.SheetCells != null) w.WriteAttributeString("cells", JoinInts(project.SheetCells));
                if (project.SheetInclude != null)
                {
                    string[] inc = new string[project.SheetInclude.Length];
                    for (int i = 0; i < inc.Length; i++) inc[i] = project.SheetInclude[i] ? "1" : "0";
                    w.WriteAttributeString("include", string.Join(",", inc));
                }
                w.WriteEndElement();
                w.WriteEndElement();
                w.WriteEndDocument();
            }
        }

        private static void WriteDesign(XmlWriter w, DesignRecipe d, string role)
        {
            w.WriteStartElement("Design");
            w.WriteAttributeString("role", role);
            w.WriteAttributeString("name", d.Name ?? "design");
            w.WriteAttributeString("sourcePath", d.SourcePath ?? "");
            w.WriteAttributeString("invert", d.Invert ? "1" : "0");
            w.WriteAttributeString("autoThreshold", d.AutoThreshold ? "1" : "0");
            w.WriteAttributeString("threshold", d.Threshold.ToString(Inv));
            w.WriteAttributeString("widthMm", Num(d.WidthMm));
            LayerPlan p = d.Plan ?? new LayerPlan();
            w.WriteAttributeString("layerCount", p.LayerCount.ToString(Inv));
            w.WriteAttributeString("kerfMm", Num(p.KerfMm));
            w.WriteAttributeString("tinyAreaMm2", Num(p.TinyAreaMm2));
            w.WriteAttributeString("shapeMode", d.Mode == ShapeMode.Tones ? "tones" : (d.Mode == ShapeMode.Colors ? "colors" : "bw"));
            ToneOptions to = d.Tones ?? new ToneOptions();
            w.WriteAttributeString("toneDifference", to.ToneDifference.ToString(Inv));
            w.WriteAttributeString("textureMm", Num(to.TextureMm));
            w.WriteAttributeString("minWidthMm", Num(to.MinWidthMm));

            w.WriteStartElement("Image");
            w.WriteAttributeString("width", d.SourceGray.Width.ToString(Inv));
            w.WriteAttributeString("height", d.SourceGray.Height.ToString(Inv));
            w.WriteAttributeString("encoding", "png-gray8-base64");
            w.WriteString(Convert.ToBase64String(PngWriter.EncodeGray8(d.SourceGray, 254.0)));
            w.WriteEndElement();
            if (d.SourceColor != null)
            {
                w.WriteStartElement("ColorImage");
                w.WriteAttributeString("encoding", "png-rgb-base64");
                w.WriteString(Convert.ToBase64String(ColorSegmenter.EncodePng(d.SourceColor)));
                w.WriteEndElement();
            }
            if (d.Colors != null && d.Colors.Palette.Count > 0)
            {
                w.WriteStartElement("Colors");
                w.WriteAttributeString("difference", d.Colors.ColorDifference.ToString(Inv));
                foreach (ColorEntry ce in d.Colors.Palette)
                {
                    w.WriteStartElement("Color");
                    w.WriteAttributeString("rgb", String.Format("#{0:X2}{1:X2}{2:X2}", ce.Color.R, ce.Color.G, ce.Color.B));
                    w.WriteAttributeString("gray", ce.Gray.ToString(Inv));
                    w.WriteAttributeString("share", Num(ce.Share));
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }

            foreach (RegionEdit e in p.Edits)
            {
                if (e == null) continue;
                w.WriteStartElement("Edit");
                w.WriteAttributeString("kind", e.Kind.ToString());
                w.WriteAttributeString("level", e.Level.ToString(Inv));
                w.WriteAttributeString("page", e.Page.ToString(Inv));
                w.WriteAttributeString("x", e.Anchor.X.ToString("R", Inv));
                w.WriteAttributeString("y", e.Anchor.Y.ToString("R", Inv));
                w.WriteAttributeString("ink", e.IsInk ? "1" : "0");
                if (e.Kind == EditKind.Effect) w.WriteAttributeString("effect", e.Effect.ToString());
                if (e.Kind == EditKind.Darkness) w.WriteAttributeString("strength", e.Strength.ToString(Inv));
                w.WriteEndElement();
            }
            foreach (JoinShape j in p.Joins)
            {
                if (j == null) continue;
                w.WriteStartElement("Join");
                w.WriteAttributeString("level", j.Level.ToString(Inv));
                w.WriteAttributeString("page", j.Page.ToString(Inv));
                foreach (PointF pt in j.Polygon) WritePoint(w, "P", pt);
                foreach (PointF pt in j.Members) WritePoint(w, "M", pt);
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }

        private static void WritePoint(XmlWriter w, string name, PointF p)
        {
            w.WriteStartElement(name);
            w.WriteAttributeString("x", p.X.ToString("R", Inv));
            w.WriteAttributeString("y", p.Y.ToString("R", Inv));
            w.WriteEndElement();
        }

        // ------------------------------------------------------------------ load

        /// <summary>Read a project. Throws InvalidDataException with a user-readable message if the file is not a
        /// LaserLayer project or is damaged.</summary>
        public static LaserLayerProject Load(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path)) return Load(fs);
            }
            catch (InvalidDataException) { throw; }
            catch (IOException ex) { throw new InvalidDataException("Could not read the project file: " + ex.Message, ex); }
            catch (UnauthorizedAccessException ex) { throw new InvalidDataException("Could not read the project file: " + ex.Message, ex); }
        }

        public static LaserLayerProject Load(Stream stream)
        {
            XmlDocument doc = new XmlDocument();
            try
            {
                XmlReaderSettings rs = new XmlReaderSettings();
                rs.DtdProcessing = DtdProcessing.Prohibit;
                rs.XmlResolver = null;
                using (XmlReader r = XmlReader.Create(stream, rs)) doc.Load(r);
            }
            catch (XmlException ex)
            {
                throw new InvalidDataException("This file is not a LaserLayer project (or it is damaged).", ex);
            }
            XmlElement root = doc.DocumentElement;
            if (root == null || root.Name != "LaserLayerProject")
                throw new InvalidDataException("This file is not a LaserLayer project.");
            int version = Int(root, "version", 0);
            if (version > Version)
                throw new InvalidDataException("This project was saved by a newer LaserLayer. Please update the app to open it.");

            try
            {
                LaserLayerProject p = new LaserLayerProject();
                p.ExportMode = Attr(root, "exportMode", "layers") == "sheet" ? ExportMode.Sheet : ExportMode.Layers;
                p.Step = Math.Max(1, Int(root, "step", 1));
                p.PxPerMm = Dbl(root, "pxPerMm", 10.0);
                foreach (XmlNode n in root.ChildNodes)
                {
                    XmlElement e = n as XmlElement;
                    if (e == null) continue;
                    if (e.Name == "Design")
                    {
                        DesignRecipe d = ReadDesign(e);
                        if (Attr(e, "role", "tray") == "current") p.Current = d;
                        else p.Tray.Add(d);
                    }
                    else if (e.Name == "Sheet")
                    {
                        string cells = Attr(e, "cells", null);
                        if (!string.IsNullOrEmpty(cells)) p.SheetCells = SplitInts(cells);
                        string inc = Attr(e, "include", null);
                        if (!string.IsNullOrEmpty(inc))
                        {
                            string[] parts = inc.Split(',');
                            p.SheetInclude = new bool[parts.Length];
                            for (int i = 0; i < parts.Length; i++) p.SheetInclude[i] = parts[i].Trim() == "1";
                        }
                    }
                }
                if (p.Current == null) throw new InvalidDataException("The project has no design in it.");
                return p;
            }
            catch (InvalidDataException) { throw; }
            catch (Exception ex)
            {
                throw new InvalidDataException("The project file is damaged: " + ex.Message, ex);
            }
        }

        private static DesignRecipe ReadDesign(XmlElement e)
        {
            DesignRecipe d = new DesignRecipe();
            d.Name = Attr(e, "name", "design");
            d.SourcePath = Attr(e, "sourcePath", "");
            d.Invert = Attr(e, "invert", "0") == "1";
            d.AutoThreshold = Attr(e, "autoThreshold", "1") == "1";
            d.Threshold = Math.Max(1, Math.Min(254, Int(e, "threshold", 128)));
            d.WidthMm = Dbl(e, "widthMm", 80.0);
            d.Plan = new LayerPlan();
            d.Plan.LayerCount = Math.Max(1, Math.Min(4, Int(e, "layerCount", 2)));
            d.Plan.KerfMm = Dbl(e, "kerfMm", 0.2);
            d.Plan.TinyAreaMm2 = Dbl(e, "tinyAreaMm2", 3.0);
            string mode = Attr(e, "shapeMode", "bw");
            d.Mode = mode == "tones" ? ShapeMode.Tones : (mode == "colors" ? ShapeMode.Colors : ShapeMode.BlackWhite);
            d.Tones = new ToneOptions();
            d.Tones.ToneDifference = Math.Max(2, Math.Min(64, Int(e, "toneDifference", d.Tones.ToneDifference)));
            d.Tones.TextureMm = Math.Max(0.0, Math.Min(2.0, Dbl(e, "textureMm", d.Tones.TextureMm)));
            d.Tones.MinWidthMm = Math.Max(0.0, Math.Min(5.0, Dbl(e, "minWidthMm", d.Tones.MinWidthMm)));
            foreach (XmlNode n in e.ChildNodes)
            {
                XmlElement c = n as XmlElement;
                if (c == null) continue;
                if (c.Name == "Image")
                {
                    byte[] png = Convert.FromBase64String(c.InnerText.Trim());
                    using (MemoryStream ms = new MemoryStream(png))
                    using (Bitmap bmp = new Bitmap(ms))
                        d.SourceGray = ImageOps.FromBitmap(bmp);
                }
                else if (c.Name == "ColorImage")
                {
                    d.SourceColor = ColorSegmenter.DecodePng(Convert.FromBase64String(c.InnerText.Trim()));
                }
                else if (c.Name == "Colors")
                {
                    d.Colors = new ColorOptions();
                    d.Colors.ColorDifference = Math.Max(5, Math.Min(200, Int(c, "difference", d.Colors.ColorDifference)));
                    foreach (XmlNode cn in c.ChildNodes)
                    {
                        XmlElement ce = cn as XmlElement;
                        if (ce == null || ce.Name != "Color") continue;
                        ColorEntry entry = new ColorEntry();
                        entry.Color = ColorTranslator.FromHtml(Attr(ce, "rgb", "#FFFFFF"));
                        entry.Gray = (byte)Math.Max(0, Math.Min(255, Int(ce, "gray", 255)));
                        entry.Share = Dbl(ce, "share", 0);
                        d.Colors.Palette.Add(entry);
                    }
                }
                else if (c.Name == "Edit")
                {
                    RegionEdit ed = new RegionEdit();
                    ed.Kind = (EditKind)Enum.Parse(typeof(EditKind), Attr(c, "kind", "SetLevel"));
                    ed.Level = Int(c, "level", 0);
                    ed.Page = Int(c, "page", 0);
                    ed.Anchor = new PointF((float)Dbl(c, "x", 0), (float)Dbl(c, "y", 0));
                    ed.IsInk = Attr(c, "ink", "0") == "1";
                    string fx = Attr(c, "effect", null);
                    if (!string.IsNullOrEmpty(fx)) ed.Effect = (EngraveEffect)Enum.Parse(typeof(EngraveEffect), fx);
                    ed.Strength = Math.Max(0, Math.Min(100, Int(c, "strength", 100)));
                    d.Plan.Edits.Add(ed);
                }
                else if (c.Name == "Join")
                {
                    JoinShape j = new JoinShape();
                    j.Level = Int(c, "level", 1);
                    j.Page = Int(c, "page", 0);
                    foreach (XmlNode pn in c.ChildNodes)
                    {
                        XmlElement pe = pn as XmlElement;
                        if (pe == null) continue;
                        PointF pt = new PointF((float)Dbl(pe, "x", 0), (float)Dbl(pe, "y", 0));
                        if (pe.Name == "P") j.Polygon.Add(pt);
                        else if (pe.Name == "M") j.Members.Add(pt);
                    }
                    d.Plan.Joins.Add(j);
                }
            }
            if (d.SourceGray == null) throw new InvalidDataException("A design in the project has no image.");
            return d;
        }

        // ------------------------------------------------------------------ rebuild

        /// <summary>Rebuild a design from its recipe at pxPerMm: the working (inverted) greyscale, the threshold
        /// used, the processed canvas and the full layer result.</summary>
        public static void Rebuild(DesignRecipe r, double pxPerMm, out GrayImage workGray, out int threshold,
            out ProcessedSource src, out LayerResult result)
        {
            workGray = r.Invert ? ImageOps.Invert(r.SourceGray) : r.SourceGray;
            if (r.Mode == ShapeMode.Colors && r.SourceColor != null)
            {
                threshold = 0;
                src = Pipeline.PrepareColors(r.SourceColor, r.Colors, r.WidthMm, pxPerMm);
            }
            else if (r.Mode == ShapeMode.Tones)
            {
                threshold = 0;
                src = Pipeline.PrepareTones(workGray, r.Tones, r.WidthMm, pxPerMm);
            }
            else
            {
                threshold = r.AutoThreshold ? ImageOps.OtsuThreshold(workGray) : r.Threshold;
                src = Pipeline.Prepare(workGray, threshold, r.WidthMm, pxPerMm);
            }
            result = LayerBuilder.Build(src, r.Plan);
        }

        // ------------------------------------------------------------------ helpers

        private static string Num(double v) { return v.ToString("R", Inv); }

        private static string Attr(XmlElement e, string name, string def)
        {
            return e.HasAttribute(name) ? e.GetAttribute(name) : def;
        }

        private static int Int(XmlElement e, string name, int def)
        {
            int v;
            return int.TryParse(Attr(e, name, ""), NumberStyles.Integer, Inv, out v) ? v : def;
        }

        private static double Dbl(XmlElement e, string name, double def)
        {
            double v;
            return double.TryParse(Attr(e, name, ""), NumberStyles.Float, Inv, out v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : def;
        }

        private static string JoinInts(int[] a)
        {
            string[] s = new string[a.Length];
            for (int i = 0; i < a.Length; i++) s[i] = a[i].ToString(Inv);
            return string.Join(",", s);
        }

        private static int[] SplitInts(string s)
        {
            string[] parts = s.Split(',');
            int[] a = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                a[i] = int.Parse(parts[i].Trim(), NumberStyles.Integer, Inv);
            return a;
        }
    }
}
