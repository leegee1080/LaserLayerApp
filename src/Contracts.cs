// Contracts.cs - shared types for LaserLayer. FROZEN: only the lead agent edits this file.
//
// Conventions (every module relies on these):
//  * All images are row-major: index = y * Width + x. (0,0) is the top-left pixel.
//  * GrayImage: 0 = black, 255 = white.
//  * Mask: meaning is stated at each use. For the thresholded source, true = ink (dark).
//    For cut masks, true = material (rendered black in cut PNGs).
//  * Connectivity: ink (true) is 8-connected, paper (false) is 4-connected.
//  * Every canvas has a white (paper) margin, so pixel (0,0) is always paper / outside.
//  * Physical lengths are stored in millimetres everywhere. Units only affect display.
//  * C# 5 only (built with the csc.exe that ships with Windows / .NET Framework 4.8).
using System;
using System.Collections.Generic;
using System.Drawing;

namespace LaserLayer
{
    public enum Units { Millimeters = 0, Inches = 1 }

    /// <summary>8-bit greyscale image. 0 = black, 255 = white.</summary>
    public sealed class GrayImage
    {
        public readonly int Width;
        public readonly int Height;
        public readonly byte[] Pixels;

        public GrayImage(int width, int height)
            : this(width, height, new byte[checked(Math.Max(width, 0) * Math.Max(height, 0))])
        {
        }

        public GrayImage(int width, int height, byte[] pixels)
        {
            if (width <= 0 || height <= 0) throw new ArgumentException("Image size must be positive.");
            if (pixels == null || pixels.Length != width * height) throw new ArgumentException("Pixel buffer size mismatch.");
            Width = width;
            Height = height;
            Pixels = pixels;
        }

        public byte this[int x, int y]
        {
            get { return Pixels[y * Width + x]; }
            set { Pixels[y * Width + x] = value; }
        }

        public GrayImage Clone()
        {
            return new GrayImage(Width, Height, (byte[])Pixels.Clone());
        }

        public static GrayImage Filled(int width, int height, byte value)
        {
            GrayImage g = new GrayImage(width, height);
            if (value != 0) for (int i = 0; i < g.Pixels.Length; i++) g.Pixels[i] = value;
            return g;
        }
    }

    /// <summary>Binary image. Meaning of true depends on use (see conventions above).</summary>
    public sealed class Mask
    {
        public readonly int Width;
        public readonly int Height;
        public readonly bool[] Bits;

        public Mask(int width, int height)
            : this(width, height, new bool[checked(Math.Max(width, 0) * Math.Max(height, 0))])
        {
        }

        public Mask(int width, int height, bool[] bits)
        {
            if (width <= 0 || height <= 0) throw new ArgumentException("Mask size must be positive.");
            if (bits == null || bits.Length != width * height) throw new ArgumentException("Mask buffer size mismatch.");
            Width = width;
            Height = height;
            Bits = bits;
        }

        public bool this[int x, int y]
        {
            get { return Bits[y * Width + x]; }
            set { Bits[y * Width + x] = value; }
        }

        public Mask Clone()
        {
            return new Mask(Width, Height, (bool[])Bits.Clone());
        }

        public int Count()
        {
            int n = 0;
            for (int i = 0; i < Bits.Length; i++) if (Bits[i]) n++;
            return n;
        }
    }

    /// <summary>One connected region (ink or paper) of a thresholded image.</summary>
    public sealed class RegionInfo
    {
        public int Id;
        public bool IsInk;
        /// <summary>0 = outside background, 1 = outermost ink silhouette, 2 = paper inside it, ...</summary>
        public int Depth;
        /// <summary>Id of the enclosing region (the neighbour with Depth - 1). -1 for region 0.</summary>
        public int ParentId;
        /// <summary>Pixel count.</summary>
        public int Area;
        /// <summary>Bounding box: X, Y = min pixel, Width/Height = max - min + 1.</summary>
        public Rectangle Bounds;
        /// <summary>A pixel of this region as far as possible from its border (used as a stable anchor).</summary>
        public Point Interior;
        /// <summary>Grey tone of the region (grey-tones mode; 0 for ink, 255 for paper in black-and-white mode).</summary>
        public byte Tone;
        /// <summary>Approximate width (px) of the region at its widest point (grey-tones mode; 0 = not measured).</summary>
        public float MaxWidthPx;
        public List<int> Children = new List<int>();
    }

    public sealed class RegionMap
    {
        public int Width;
        public int Height;
        /// <summary>Region id per pixel, row-major.</summary>
        public int[] Labels;
        /// <summary>Regions[i].Id == i. Regions[0] is the outside background (paper touching pixel 0,0).</summary>
        public List<RegionInfo> Regions;
        public int MaxDepth;

        public int LabelAt(int x, int y) { return Labels[y * Width + x]; }
    }

    public enum EditKind
    {
        /// <summary>Force the region to Level (0 = through-hole, 1..4 = layer).</summary>
        SetLevel = 0,
        /// <summary>Absorb the region into the region around it (not a separate piece).</summary>
        Merge = 1,
        /// <summary>Keep the region as its own piece (cancels the automatic tiny-piece merge).</summary>
        Keep = 2,
        /// <summary>Engrave the region (the original artwork, exactly as in the image) on layer Level.</summary>
        Engrave = 3,
        /// <summary>Do not engrave the region on layer Level (the default).</summary>
        NoEngrave = 4,
        /// <summary>Use Effect when the region is engraved on layer Level.</summary>
        Effect = 5,
        /// <summary>Darkness (Strength, 0-100 %) of the region's engraving on layer Level.</summary>
        Darkness = 6
    }

    /// <summary>How an engraved region is burned. Original copies the picture exactly (the default).</summary>
    public enum EngraveEffect
    {
        Original = 0,
        Solid = 1,
        HalfShade = 2,
        Halftone = 3,
        DiagonalLines = 4,
        CrossHatch = 5,
        HorizontalLines = 6,
        WavyLines = 7,
        ContourRings = 8,
        Outline = 9,
        Stipple = 10,
        Dither = 11,
        Checkerboard = 12,
        Inverted = 13,
        Fade = 14
    }

    /// <summary>Colours of the Layers-page legend (user-defined in Preferences).</summary>
    public sealed class LegendColors
    {
        public Color CutLine = Color.Black;
        /// <summary>Colour engraving darkens the wood towards (full burn).</summary>
        public Color Engraved = Color.FromArgb(38, 24, 14);
        public Color ThroughHole = Color.FromArgb(220, 40, 40);
        /// <summary>Hatch colour of merged (not cut) pieces: bright green by default.</summary>
        public Color Merged = Color.FromArgb(0, 230, 0);
        public Color Selected = Color.FromArgb(0, 120, 215);

        public LegendColors Clone()
        {
            LegendColors c = new LegendColors();
            c.CutLine = CutLine; c.Engraved = Engraved; c.ThroughHole = ThroughHole; c.Merged = Merged; c.Selected = Selected;
            return c;
        }
    }

    /// <summary>What the selected regions already have on one layer page (drives the pressed state of the
    /// toggle buttons). "All" = every selected region has it; with nothing selected everything is false.</summary>
    public sealed class ToolState
    {
        public int Count;
        public bool AllOnLayer;
        public bool AllHole;
        public bool AllMerged;
        public bool AllJoined;
        public bool AllEngraved;
        public bool AnyEngraved;
        /// <summary>The effect shared by every engraved selected region, or -1 if mixed / none engraved.</summary>
        public int CommonEffect = -1;
        /// <summary>The darkness (0-100) shared by every engraved selected region, or -1 if mixed / none engraved.</summary>
        public int CommonDarkness = -1;
    }

    /// <summary>How shapes are found in the image.</summary>
    public enum ShapeMode
    {
        /// <summary>Threshold into black and white; every black or white area is a shape (the original mode).</summary>
        BlackWhite = 0,
        /// <summary>Every flat grey tone is its own shape, even where tones touch; fine texture (dithering,
        /// patterns, shading) inside a shape is ignored when finding shapes.</summary>
        Tones = 1,
        /// <summary>Every colour is its own shape; the user picks the grey each colour engraves as.</summary>
        Colors = 2
    }

    /// <summary>24-bit colour image: Rgb holds R, G, B per pixel, row-major.</summary>
    public sealed class ColorImage
    {
        public readonly int Width;
        public readonly int Height;
        public readonly byte[] Rgb;

        public ColorImage(int width, int height)
        {
            if (width <= 0 || height <= 0) throw new ArgumentException("Image size must be positive.");
            Width = width; Height = height; Rgb = new byte[checked(width * height * 3)];
        }

        public Color this[int x, int y]
        {
            get { int i = (y * Width + x) * 3; return Color.FromArgb(Rgb[i], Rgb[i + 1], Rgb[i + 2]); }
        }
    }

    /// <summary>One colour of a colour-mode image and the grey it engraves as.</summary>
    public sealed class ColorEntry
    {
        public Color Color;
        /// <summary>Engrave grey: 0 = black (full burn), 255 = white (no burn).</summary>
        public byte Gray;
        /// <summary>Share of the image's pixels (0..1), for display.</summary>
        public double Share;
    }

    /// <summary>Settings of the colour shape mode.</summary>
    public sealed class ColorOptions
    {
        /// <summary>Colours closer than this (RGB distance) count as one colour when the palette is found.</summary>
        public int ColorDifference = 60;
        /// <summary>The image's colours (background first) and their greys. Found once per image, then edited.</summary>
        public List<ColorEntry> Palette = new List<ColorEntry>();

        public ColorOptions Clone()
        {
            ColorOptions c = new ColorOptions();
            c.ColorDifference = ColorDifference;
            foreach (ColorEntry e in Palette)
            {
                ColorEntry n = new ColorEntry();
                n.Color = e.Color; n.Gray = e.Gray; n.Share = e.Share;
                c.Palette.Add(n);
            }
            return c;
        }
    }

    /// <summary>Settings of the grey-tones shape mode.</summary>
    public sealed class ToneOptions
    {
        /// <summary>Tones closer than this (0-255 grey levels) count as the same tone.</summary>
        public int ToneDifference = 8;
        /// <summary>Texture finer than this (mm) - dither dots, hatching, thin shading lines - is smoothed away
        /// before shapes are found (it is still engraved exactly as in the image).</summary>
        public double TextureMm = 0.3;
        /// <summary>Shapes thinner than this (mm) at their widest point are line drawings: they are merged into the
        /// shape around them (engraved detail) instead of being cut as pieces.</summary>
        public double MinWidthMm = 0.8;

        public ToneOptions Clone()
        {
            ToneOptions c = new ToneOptions();
            c.ToneDifference = ToneDifference; c.TextureMm = TextureMm; c.MinWidthMm = MinWidthMm;
            return c;
        }
    }

    public enum ExportMode
    {
        /// <summary>One cutout PNG (+ one engrave PNG if anything is engraved) per layer.</summary>
        Layers = 0,
        /// <summary>All layers side by side on one sheet (e.g. 12 x 12 in): one engrave PNG + one cutout PNG per sheet.</summary>
        Sheet = 1
    }

    /// <summary>
    /// Internal layer levels are 1..N (0 = no material). The user sees them as layer 0 (the background) .. N-1.
    /// </summary>
    public static class LayerNaming
    {
        /// <summary>Level 1 -> 0, level 2 -> 1, ...</summary>
        public static int Index(int level) { return level - 1; }

        /// <summary>"Background" for level 1, otherwise "Layer 1", "Layer 2", ...</summary>
        public static string Name(int level) { return level <= 1 ? "Background" : "Layer " + (level - 1); }

        /// <summary>"Background (layer 0)", "Layer 1", ...</summary>
        public static string LongName(int level) { return level <= 1 ? "Background (layer 0)" : "Layer " + (level - 1); }

        /// <summary>File-name tag: "L0", "L1", ...</summary>
        public static string Tag(int level) { return "L" + (level - 1); }
    }

    /// <summary>A user edit on one region. Anchored by a normalised point so it survives re-processing.</summary>
    public sealed class RegionEdit
    {
        public EditKind Kind;
        public int Level;
        /// <summary>Normalised design position (0..1 across the design, margin excluded) of a pixel inside the
        /// region. See LayerBuilder.ToNormalized.</summary>
        public PointF Anchor;
        /// <summary>Region polarity when the edit was made; the edit is dropped if a re-map lands on the other polarity.</summary>
        public bool IsInk;
        /// <summary>The layer page (level) the edit was made on; "Reset this layer" removes that page's edits.
        /// 0 = not tied to a page.</summary>
        public int Page;
        /// <summary>For EditKind.Effect: the effect to use.</summary>
        public EngraveEffect Effect;
        /// <summary>For EditKind.Darkness: how dark the engraving burns, 0-100 % (100 = the effect at full strength).</summary>
        public int Strength = 100;
    }

    /// <summary>Pieces joined into one: the convex hull of the selected pieces, filled on Level.</summary>
    public sealed class JoinShape
    {
        /// <summary>Hull polygon in normalised design coordinates (see LayerBuilder.ToNormalized).</summary>
        public List<PointF> Polygon = new List<PointF>();
        public int Level;
        /// <summary>The layer page the join was made on (see RegionEdit.Page).</summary>
        public int Page;
        /// <summary>Normalised anchors of the regions that were joined (to show / undo the join per region).</summary>
        public List<PointF> Members = new List<PointF>();
    }

    /// <summary>Everything the user decided on the Layers page.</summary>
    public sealed class LayerPlan
    {
        public int LayerCount = 2;          // 1..4 (background + up to 3 layers)
        public double TinyAreaMm2 = 3.0;    // regions smaller than this are auto-merged; 0 disables
        public double KerfMm = 0.2;         // cut masks grow by KerfMm / 2
        public List<RegionEdit> Edits = new List<RegionEdit>();   // applied in order, later wins
        public List<JoinShape> Joins = new List<JoinShape>();
    }

    /// <summary>The source after cropping, scaling, margin and thresholding: the shared canvas of every output.</summary>
    public sealed class ProcessedSource
    {
        public GrayImage Gray;     // canvas greyscale (design scaled to the chosen width + white margin)
        public Mask Ink;           // Gray thresholded, true = ink
        public RegionMap Map;      // regions of Ink
        public double PxPerMm;
        public int MarginPx;
        public int Threshold;
        public double DesignWidthMm;
        public double DesignHeightMm;
        /// <summary>How the shapes were found.</summary>
        public ShapeMode Mode = ShapeMode.BlackWhite;
        /// <summary>Grey-tones settings (null in black-and-white mode).</summary>
        public ToneOptions Tones;
        /// <summary>Colour-mode settings (null in the other modes).</summary>
        public ColorOptions Colors;

        public int CanvasWidthPx { get { return Gray.Width; } }
        public int CanvasHeightPx { get { return Gray.Height; } }
        public double CanvasWidthMm { get { return Gray.Width / PxPerMm; } }
        public double CanvasHeightMm { get { return Gray.Height / PxPerMm; } }
        public double Dpi { get { return PxPerMm * 25.4; } }
    }

    /// <summary>Result of applying a LayerPlan to a ProcessedSource.</summary>
    public sealed class LayerResult
    {
        public int LayerCount;
        /// <summary>Effective level per region id (0 = no material: background or through-hole).</summary>
        public int[] RegionLevel;
        /// <summary>True if the region was merged into the region around it (auto or manual).</summary>
        public bool[] RegionMerged;
        /// <summary>True if the region is smaller than the tiny-piece size.</summary>
        public bool[] RegionTiny;
        /// <summary>True if the user made the region a through-hole.</summary>
        public bool[] RegionHole;
        /// <summary>Effective level per pixel 0..4 (after joins, before kerf).</summary>
        public byte[] LevelMap;
        /// <summary>[1..LayerCount], index 0 unused. true = material, after kerf growth. Null in levels-only results.</summary>
        public Mask[] CutMasks;
        /// <summary>[1..LayerCount] cut PNG content: material = 0, else 255. Null in levels-only results.</summary>
        public GrayImage[] Cutouts;
        /// <summary>[1..LayerCount] engrave PNG content: the original greyscale inside the regions the user chose
        /// to engrave on that layer (clipped to the layer's material), white elsewhere. Null for a layer with
        /// nothing engraved, and [0] is always null. The array itself is null in levels-only results.</summary>
        public GrayImage[] Engraves;
        /// <summary>[1..LayerCount] number of separate pieces in each layer (before kerf).</summary>
        public int[] PieceCounts;
        /// <summary>Per region id: bit k set = the region is engraved on level k (after merges are applied).</summary>
        public int[] RegionEngrave;
        /// <summary>[1..LayerCount] true if anything is engraved on that layer.</summary>
        public bool[] LayerHasEngrave;
        /// <summary>Per region id: true if the region is a member of a join.</summary>
        public bool[] RegionJoined;
        /// <summary>[level][region id] engrave effect of the region on that layer (Original by default).</summary>
        public EngraveEffect[][] RegionEffect;
        /// <summary>[level][region id] engraving darkness 0-100 (100 by default).</summary>
        public int[][] RegionDarkness;
        /// <summary>[level] engrave value per pixel with effects applied (255 = no burn); null if the layer has no
        /// engraving. Filled by BuildLevels too, so the layer pages can show the effects.</summary>
        public byte[][] EngraveMaps;
    }

    /// <summary>Everything needed to rebuild one design exactly: the image and every choice made for it.</summary>
    public sealed class DesignRecipe
    {
        /// <summary>Design name (image file name without extension), used for file names.</summary>
        public string Name;
        /// <summary>Where the image came from (for information and the default output folder; may no longer exist).</summary>
        public string SourcePath;
        /// <summary>The image as loaded (greyscale, before Invert). Saved inside the project file.</summary>
        public GrayImage SourceGray;
        public bool Invert;
        public bool AutoThreshold = true;
        public int Threshold = 128;
        public double WidthMm = 80.0;
        /// <summary>Layer count, kerf, tiny-piece size, every edit and join.</summary>
        public LayerPlan Plan = new LayerPlan();
        /// <summary>How shapes are found (projects from before 1.4 are black and white).</summary>
        public ShapeMode Mode = ShapeMode.BlackWhite;
        /// <summary>Grey-tones settings (used when Mode is Tones).</summary>
        public ToneOptions Tones = new ToneOptions();
        /// <summary>The image in colour (colour mode only; saved inside the project file). Null otherwise.</summary>
        public ColorImage SourceColor;
        /// <summary>Colour-mode settings: the palette and each colour's grey.</summary>
        public ColorOptions Colors = new ColorOptions();
    }

    /// <summary>A saved LaserLayer project (.laserlayer file).</summary>
    public sealed class LaserLayerProject
    {
        /// <summary>The design being edited.</summary>
        public DesignRecipe Current;
        /// <summary>Designs waiting on the sheet, in the order they were added.</summary>
        public List<DesignRecipe> Tray = new List<DesignRecipe>();
        /// <summary>Cell of every sheet item (items of Tray designs in order, then of Current); null = default.</summary>
        public int[] SheetCells;
        /// <summary>Per design (Tray in order, then Current): ticked = exported on the sheet; null = all.</summary>
        public bool[] SheetInclude;
        public ExportMode ExportMode = ExportMode.Layers;
        /// <summary>Wizard step to reopen at (1 = Import).</summary>
        public int Step = 1;
        /// <summary>Resolution the project was made at (informational; the current preference is used).</summary>
        public double PxPerMm = 10.0;
    }

    /// <summary>One layer of one design, to be placed on a sheet.</summary>
    public sealed class SheetItem
    {
        /// <summary>Design name (the image file name without extension).</summary>
        public string Name;
        public int Level;
        public ProcessedSource Src;
        /// <summary>Full Build result of the design.</summary>
        public LayerResult Result;
        /// <summary>"Axel - Background", "Axel - Layer 1", ...</summary>
        public string Label { get { return Name + " - " + LayerNaming.Name(Level); } }
    }

    /// <summary>The cell grid of a sheet: every cell is as big as the largest layer canvas on it.</summary>
    public sealed class SheetGrid
    {
        public double PxPerMm;
        public int SheetWidthPx;
        public int SheetHeightPx;
        public int CellWidthPx;
        public int CellHeightPx;
        public int Cols;
        public int Rows;
        /// <summary>Cells per sheet (Cols x Rows); 0 if a canvas is larger than the sheet.</summary>
        public int PerSheet { get { return Cols * Rows; } }
    }

    /// <summary>Where one layer sits on a sheet.</summary>
    public sealed class SheetPlacement
    {
        public int Level;      // internal level 1..N
        public int Sheet;      // 0-based sheet number
        public int X;          // top-left of the layer's canvas on the sheet, in pixels
        public int Y;
        public int Width;      // canvas size on the sheet, in pixels
        public int Height;
        public int Cell;       // global cell index (sheet * PerSheet + row * Cols + col)
        public int Item;       // index into the item list given to SheetBuilder
        public string Label;   // "Axel - Background"
    }

    /// <summary>All layers laid out side by side on one or more sheets (same resolution as the canvas).</summary>
    public sealed class SheetResult
    {
        public double SheetWidthMm;
        public double SheetHeightMm;
        public int SheetWidthPx;
        public int SheetHeightPx;
        public int SheetCount;
        public List<SheetPlacement> Placements = new List<SheetPlacement>();
        /// <summary>[sheet] engrave PNG content, null for a sheet with nothing engraved.</summary>
        public GrayImage[] EngraveSheets;
        /// <summary>[sheet] cutout PNG content (solid black pieces with kerf, white elsewhere).</summary>
        public GrayImage[] CutSheets;
        /// <summary>[sheet] exact piece shapes without kerf (true = material), for the marching-ants preview.</summary>
        public Mask[] ExactMasks;
        public SheetGrid Grid;
    }

    /// <summary>One file the exporter will write.</summary>
    public sealed class ExportFile
    {
        public string FileName;     // file name only, no folder
        public GrayImage Image;
        public string Description;  // e.g. "Layer 2 - engrave (LaserGRBL: Line To Line, Grayscale)"
    }
}
