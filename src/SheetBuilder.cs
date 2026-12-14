// SheetBuilder.cs - OWNER: lead (Opus). Lays layers of one or more designs out on sheets (e.g. 12 x 12 in).
//
// The sheet is split into a grid of equal cells, each as big as the largest layer canvas on it (design +
// 2 mm margin), so neighbouring pieces are always at least 4 mm apart. Every item (one layer of one design)
// goes into the cell the user picked (default: in order, left to right, then top to bottom); cells beyond
// one sheet continue on sheet 2, 3, ... An item is centred in its cell. Engrave and cut sheets are built at
// one resolution; items made at another resolution are resampled, so the two files stay registered.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LaserLayer
{
    public static class SheetBuilder
    {
        /// <summary>Largest sheet image side in pixels (a 12 in sheet at 10 px/mm is 3048 px).</summary>
        public const int MaxSheetPx = 16000;

        // ------------------------------------------------------------------ grid

        /// <summary>One item per layer of a design (level 1..N), background first.</summary>
        public static List<SheetItem> ItemsFor(string name, ProcessedSource src, LayerResult result)
        {
            List<SheetItem> items = new List<SheetItem>();
            int n = result != null ? result.LayerCount : 0;
            for (int k = 1; k <= n; k++)
            {
                SheetItem it = new SheetItem();
                it.Name = name;
                it.Level = k;
                it.Src = src;
                it.Result = result;
                items.Add(it);
            }
            return items;
        }

        /// <summary>Cell grid for these items on a sheet at pxPerMm. PerSheet is 0 if a canvas is larger than the sheet.</summary>
        public static SheetGrid Grid(IList<SheetItem> items, double sheetWidthMm, double sheetHeightMm, double pxPerMm)
        {
            SheetGrid g = new SheetGrid();
            g.PxPerMm = pxPerMm;
            g.SheetWidthPx = Math.Max(1, (int)Math.Round(sheetWidthMm * pxPerMm));
            g.SheetHeightPx = Math.Max(1, (int)Math.Round(sheetHeightMm * pxPerMm));
            int cw = 1, ch = 1;
            foreach (SheetItem it in items)
            {
                Size s = TileSize(it.Src, pxPerMm);
                cw = Math.Max(cw, s.Width);
                ch = Math.Max(ch, s.Height);
            }
            g.CellWidthPx = cw;
            g.CellHeightPx = ch;
            g.Cols = g.SheetWidthPx / cw;
            g.Rows = g.SheetHeightPx / ch;
            if (g.Cols < 1 || g.Rows < 1) { g.Cols = 0; g.Rows = 0; }
            return g;
        }

        /// <summary>Default cells: item i in cell i.</summary>
        public static int[] DefaultCells(int count)
        {
            int[] c = new int[count];
            for (int i = 0; i < count; i++) c[i] = i;
            return c;
        }

        /// <summary>Number of sheets the cells need (at least 1).</summary>
        public static int SheetsNeeded(SheetGrid grid, int[] cellOfItem)
        {
            int max = -1;
            foreach (int c in cellOfItem) if (c > max) max = c;
            if (grid.PerSheet <= 0 || max < 0) return 1;
            return max / grid.PerSheet + 1;
        }

        /// <summary>Rectangle (sheet pixels) of a global cell index, and the sheet it is on.</summary>
        public static Rectangle CellRect(SheetGrid grid, int cell, out int sheet)
        {
            sheet = grid.PerSheet > 0 ? cell / grid.PerSheet : 0;
            int slot = grid.PerSheet > 0 ? cell % grid.PerSheet : 0;
            int cols = Math.Max(1, grid.Cols);
            return new Rectangle((slot % cols) * grid.CellWidthPx, (slot / cols) * grid.CellHeightPx, grid.CellWidthPx, grid.CellHeightPx);
        }

        private static Size TileSize(ProcessedSource src, double pxPerMm)
        {
            if (Math.Abs(src.PxPerMm - pxPerMm) < 1e-9) return new Size(src.CanvasWidthPx, src.CanvasHeightPx);
            return new Size(Math.Max(1, (int)Math.Round(src.CanvasWidthMm * pxPerMm)),
                            Math.Max(1, (int)Math.Round(src.CanvasHeightMm * pxPerMm)));
        }

        // ------------------------------------------------------------------ one design (1.1 API)

        /// <summary>
        /// How many layer canvases of this design fit on one sheet. 0 if one canvas is larger than the sheet.
        /// </summary>
        public static int Capacity(ProcessedSource src, double sheetWidthMm, double sheetHeightMm)
        {
            List<SheetItem> one = new List<SheetItem>();
            SheetItem it = new SheetItem();
            it.Src = src;
            one.Add(it);
            return Grid(one, sheetWidthMm, sheetHeightMm, src.PxPerMm).PerSheet;
        }

        /// <summary>All layers of one design, in order, at the design's resolution.</summary>
        public static SheetResult Build(ProcessedSource src, LayerResult result, double sheetWidthMm, double sheetHeightMm)
        {
            List<SheetItem> items = ItemsFor("design", src, result);
            return Build(items, DefaultCells(items.Count), sheetWidthMm, sheetHeightMm, src.PxPerMm);
        }

        // ------------------------------------------------------------------ several designs

        /// <summary>
        /// Place every item in its cell (cellOfItem[i] = global cell index, -1 = leave it off the sheet) and
        /// build the sheet images at pxPerMm: cutout sheets (solid black pieces with kerf), engrave sheets (null
        /// when a sheet has no engraving) and exact masks for the preview. Throws InvalidOperationException with a
        /// user-readable message if a canvas is larger than the sheet, and ArgumentException if two items share
        /// a cell.
        /// </summary>
        public static SheetResult Build(IList<SheetItem> items, int[] cellOfItem, double sheetWidthMm, double sheetHeightMm, double pxPerMm)
        {
            if (items == null || cellOfItem == null || cellOfItem.Length != items.Count)
                throw new ArgumentException("Every sheet item needs a cell.");
            SheetGrid g = Grid(items, sheetWidthMm, sheetHeightMm, pxPerMm);
            if (g.PerSheet <= 0)
                throw new InvalidOperationException(String.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "A design ({0:0.0} x {1:0.0} mm with its margin) is larger than the sheet ({2:0.0} x {3:0.0} mm). " +
                    "Make the design smaller, change the sheet size in Preferences, or save separate files.",
                    g.CellWidthPx / pxPerMm, g.CellHeightPx / pxPerMm, sheetWidthMm, sheetHeightMm));
            if (g.SheetWidthPx > MaxSheetPx || g.SheetHeightPx > MaxSheetPx)
                throw new InvalidOperationException("The sheet image would be too large at this resolution. Lower the resolution in Preferences.");
            HashSet<int> used = new HashSet<int>();
            foreach (int c in cellOfItem)
                if (c >= 0 && !used.Add(c)) throw new ArgumentException("Two pieces are in the same cell of the sheet.");

            int sheets = SheetsNeeded(g, cellOfItem);
            SheetResult s = new SheetResult();
            s.Grid = g;
            s.SheetWidthMm = sheetWidthMm;
            s.SheetHeightMm = sheetHeightMm;
            s.SheetWidthPx = g.SheetWidthPx;
            s.SheetHeightPx = g.SheetHeightPx;
            s.SheetCount = sheets;
            s.CutSheets = new GrayImage[sheets];
            s.EngraveSheets = new GrayImage[sheets];
            s.ExactMasks = new Mask[sheets];
            for (int i = 0; i < sheets; i++)
            {
                s.CutSheets[i] = GrayImage.Filled(g.SheetWidthPx, g.SheetHeightPx, 255);
                s.ExactMasks[i] = new Mask(g.SheetWidthPx, g.SheetHeightPx);
            }

            for (int i = 0; i < items.Count; i++)
            {
                int c = cellOfItem[i];
                if (c < 0) continue;
                SheetItem it = items[i];
                int sheet;
                Rectangle cellRect = CellRect(g, c, out sheet);
                GrayImage cut, eng;
                Mask exact;
                TileImages(it, pxPerMm, out cut, out eng, out exact);
                SheetPlacement pl = new SheetPlacement();
                pl.Level = it.Level;
                pl.Sheet = sheet;
                pl.Cell = c;
                pl.Item = i;
                pl.Label = it.Label;
                pl.Width = cut.Width;
                pl.Height = cut.Height;
                pl.X = cellRect.X + (cellRect.Width - cut.Width) / 2;
                pl.Y = cellRect.Y + (cellRect.Height - cut.Height) / 2;
                s.Placements.Add(pl);

                if (eng != null && s.EngraveSheets[sheet] == null)
                    s.EngraveSheets[sheet] = GrayImage.Filled(g.SheetWidthPx, g.SheetHeightPx, 255);
                byte[] sc = s.CutSheets[sheet].Pixels;
                byte[] se = eng != null ? s.EngraveSheets[sheet].Pixels : null;
                bool[] sm = s.ExactMasks[sheet].Bits;
                int tw = cut.Width;
                for (int y = 0; y < cut.Height; y++)
                {
                    int dy = pl.Y + y;
                    if (dy < 0 || dy >= g.SheetHeightPx) continue;
                    int srcRow = y * tw, dstRow = dy * g.SheetWidthPx + pl.X;
                    int len = Math.Min(tw, g.SheetWidthPx - pl.X);
                    if (len <= 0) continue;
                    Buffer.BlockCopy(cut.Pixels, srcRow, sc, dstRow, len);
                    if (se != null) Buffer.BlockCopy(eng.Pixels, srcRow, se, dstRow, len);
                    for (int x = 0; x < len; x++) if (exact.Bits[srcRow + x]) sm[dstRow + x] = true;
                }
            }
            s.Placements.Sort(delegate(SheetPlacement a, SheetPlacement b) { return a.Cell.CompareTo(b.Cell); });
            return s;
        }

        /// <summary>The cut, engrave and exact images of one item at the sheet resolution.</summary>
        private static void TileImages(SheetItem it, double pxPerMm, out GrayImage cut, out GrayImage eng, out Mask exact)
        {
            LayerResult r = it.Result;
            int k = it.Level;
            int w = it.Src.CanvasWidthPx, h = it.Src.CanvasHeightPx;
            cut = r.Cutouts[k];
            eng = (r.Engraves != null && k < r.Engraves.Length) ? r.Engraves[k] : null;
            exact = new Mask(w, h);
            for (int p = 0; p < exact.Bits.Length; p++) exact.Bits[p] = r.LevelMap[p] >= k;
            Size t = TileSize(it.Src, pxPerMm);
            if (t.Width == w && t.Height == h) return;
            // different resolution: resample, keeping cut / exact masks pure black and white
            cut = Rethreshold(ImageOps.Resize(cut, t.Width, t.Height));
            if (eng != null) eng = ImageOps.Resize(eng, t.Width, t.Height);
            GrayImage ex = new GrayImage(w, h);
            for (int p = 0; p < ex.Pixels.Length; p++) ex.Pixels[p] = exact.Bits[p] ? (byte)0 : (byte)255;
            exact = ImageOps.Threshold(ImageOps.Resize(ex, t.Width, t.Height), 128);
        }

        private static GrayImage Rethreshold(GrayImage g)
        {
            for (int p = 0; p < g.Pixels.Length; p++) g.Pixels[p] = g.Pixels[p] < 128 ? (byte)0 : (byte)255;
            return g;
        }

        // ------------------------------------------------------------------ preview

        /// <summary>Picture of one sheet: wood where there are pieces, engraving darkened, white elsewhere,
        /// and a thin grey border around the sheet. Caller disposes. Draw the cut lines with
        /// Contours.Trace(sheet.ExactMasks[sheetIndex]).</summary>
        public static Bitmap RenderPreview(SheetResult sheet, int sheetIndex, Color wood)
        {
            return RenderPreview(sheet, sheetIndex, wood, new LegendColors());
        }

        /// <summary>Same, with the user's legend colours (engraving darkens towards legend.Engraved).</summary>
        public static Bitmap RenderPreview(SheetResult sheet, int sheetIndex, Color wood, LegendColors legend)
        {
            int w = sheet.SheetWidthPx, h = sheet.SheetHeightPx;
            bool[] m = sheet.ExactMasks[sheetIndex].Bits;
            GrayImage eng = sheet.EngraveSheets[sheetIndex];
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try
            {
                int stride = data.Stride;
                byte[] row = new byte[stride];
                int border = Math.Max(1, w / 600);
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int p = y * w + x;
                        float r = 255, g = 255, b = 255;
                        if (m[p])
                        {
                            r = wood.R; g = wood.G; b = wood.B;
                            if (eng != null) StackPreview.Burn(eng.Pixels[p], ref r, ref g, ref b, legend.Engraved);
                        }
                        if (x < border || y < border || x >= w - border || y >= h - border) { r = 150; g = 150; b = 150; }
                        int o = x * 3;
                        row[o] = (byte)b; row[o + 1] = (byte)g; row[o + 2] = (byte)r;
                    }
                    Marshal.Copy(row, 0, new IntPtr(data.Scan0.ToInt64() + (long)y * stride), stride);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            return bmp;
        }
    }
}
