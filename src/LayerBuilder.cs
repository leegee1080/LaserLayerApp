// LayerBuilder.cs - OWNER: lead (Opus). Applies a LayerPlan to a ProcessedSource.
//
// Model: every region gets an effective level (0 = no material, 1..N = top layer it reaches).
//   * Automatic: level = min(parent level + 1, N) (= nesting depth when nothing was edited), so a shape
//     always sits one layer above the shape around it.
//   * Tiny regions (area < TinyAreaMm2) are merged: they take their parent's level, i.e. they are not cut
//     as pieces and show up as engraved detail on that layer. Tiny ink outside the design (depth 1) is dropped.
//   * Edits (last one per region wins): SetLevel k (0 = through-hole), Merge, Keep (= automatic, never merged).
//   * Joins raise every pixel inside the hull to the join level (pixels outside the design only for level 1).
// Layer k material = pixels with level >= k (so every piece is supported by the layer below it).
// Engraving is opt-in: the user marks regions to engrave on a given layer (Engrave / NoEngrave edits, last one
// wins). Engrave k = the original greyscale, exactly as in the image, inside the regions marked for layer k and
// inside layer k's material; white everywhere else. A merged region follows the region it was merged into
// unless it has its own engrave edit. A layer with nothing engraved has no engrave image (null).
using System;
using System.Collections.Generic;
using System.Drawing;

namespace LaserLayer
{
    public static class LayerBuilder
    {
        private const int StateAuto = 0, StateLevel = 1, StateMerge = 2, StateKeep = 3;

        /// <summary>
        /// Fast pass for the Layers page: RegionLevel, RegionMerged, RegionTiny, RegionHole, LevelMap and
        /// PieceCounts. CutMasks, Cutouts and Engraves are null.
        /// </summary>
        public static LayerResult BuildLevels(ProcessedSource src, LayerPlan plan)
        {
            if (src == null) throw new ArgumentNullException("src");
            if (plan == null) throw new ArgumentNullException("plan");
            RegionMap map = src.Map;
            List<RegionInfo> regions = map.Regions;
            int n = regions.Count;
            int layers = ClampLayers(plan.LayerCount);

            // 1. Resolve edits to per-region states (later edits win).
            int[] state = new int[n];
            int[] stateLevel = new int[n];
            int[] engOn = new int[n];     // bit k: engrave on level k
            int[] engSet = new int[n];    // bit k: the user decided engraving on level k for this region
            EngraveEffect[][] effects = new EngraveEffect[5][];
            for (int k = 0; k < 5; k++) effects[k] = new EngraveEffect[n];
            int[][] dark = new int[5][];
            bool[][] darkSet = new bool[5][];
            for (int k = 0; k < 5; k++) { dark[k] = new int[n]; darkSet[k] = new bool[n]; for (int i = 0; i < n; i++) dark[k][i] = 100; }
            foreach (RegionEdit e in plan.Edits)
            {
                if (e == null) continue;
                int id = RegionAtNormalized(src, e.Anchor);
                if (id <= 0 || id >= n) continue;
                if (regions[id].IsInk != e.IsInk) continue;
                int bit = (e.Level >= 1 && e.Level <= 4) ? (1 << e.Level) : 0;
                switch (e.Kind)
                {
                    case EditKind.SetLevel: state[id] = StateLevel; stateLevel[id] = Math.Max(0, e.Level); break;
                    case EditKind.Merge: state[id] = StateMerge; break;
                    case EditKind.Keep: state[id] = StateKeep; break;
                    case EditKind.Engrave: engOn[id] |= bit; engSet[id] |= bit; break;
                    case EditKind.NoEngrave: engOn[id] &= ~bit; engSet[id] |= bit; break;
                    case EditKind.Effect: if (bit != 0) effects[e.Level][id] = e.Effect; break;
                    case EditKind.Darkness: if (bit != 0) { dark[e.Level][id] = Math.Max(0, Math.Min(100, e.Strength)); darkSet[e.Level][id] = true; } break;
                }
            }

            // 2. Effective levels, parents before children (breadth-first down the region tree).
            double tinyPx = Math.Max(0.0, plan.TinyAreaMm2) * src.PxPerMm * src.PxPerMm;
            LayerResult r = new LayerResult();
            r.LayerCount = layers;
            r.RegionLevel = new int[n];
            r.RegionMerged = new bool[n];
            r.RegionTiny = new bool[n];
            r.RegionHole = new bool[n];
            r.RegionEngrave = new int[n];
            r.LayerHasEngrave = new bool[layers + 1];
            r.RegionEffect = effects;
            r.RegionDarkness = dark;
            r.RegionJoined = new bool[n];
            foreach (JoinShape j in plan.Joins)
            {
                if (j == null) continue;
                foreach (PointF a in j.Members)
                {
                    int jid = RegionAtNormalized(src, a);
                    if (jid > 0 && jid < n) r.RegionJoined[jid] = true;
                }
            }

            int[] order = TreeOrder(map);
            for (int oi = 0; oi < order.Length; oi++)
            {
                int id = order[oi];
                if (id == 0) { r.RegionLevel[0] = 0; continue; }
                RegionInfo info = regions[id];
                int parentLevel = info.ParentId >= 0 ? r.RegionLevel[info.ParentId] : 0;
                int auto = Math.Min(parentLevel + 1, layers);
                bool tiny = tinyPx > 0 && info.Area < tinyPx;
                // grey-tones mode: line drawings (thinner than MinWidthMm at their widest) are detail, not pieces
                double minWidthMm = src.Mode == ShapeMode.Tones && src.Tones != null ? src.Tones.MinWidthMm
                                  : (src.Mode == ShapeMode.Colors ? new ToneOptions().MinWidthMm : 0.0);
                if (minWidthMm > 0 && info.MaxWidthPx > 0 && info.MaxWidthPx < minWidthMm * src.PxPerMm) tiny = true;
                r.RegionTiny[id] = tiny;
                int level;
                switch (state[id])
                {
                    case StateLevel:
                        level = Math.Min(stateLevel[id], layers);
                        if (level == 0) r.RegionHole[id] = true;
                        break;
                    case StateMerge:
                        level = parentLevel;
                        r.RegionMerged[id] = true;
                        break;
                    case StateKeep:
                        level = auto;
                        break;
                    default:
                        if (tiny) { level = parentLevel; r.RegionMerged[id] = true; }
                        else level = auto;
                        break;
                }
                r.RegionLevel[id] = level;

                // engraving: own decisions, merged regions inherit the rest from the region around them
                int eng = engOn[id];
                if (r.RegionMerged[id] && info.ParentId >= 0)
                {
                    int inherited = r.RegionEngrave[info.ParentId] & ~engSet[id];
                    eng |= inherited;
                    for (int k = 1; k <= 4; k++)
                        if ((inherited & (1 << k)) != 0)
                        {
                            effects[k][id] = effects[k][info.ParentId];
                            if (!darkSet[k][id]) dark[k][id] = dark[k][info.ParentId];
                        }
                }
                int valid = (1 << (level + 1)) - 2;      // levels 1..level
                eng &= valid;
                r.RegionEngrave[id] = eng;
                for (int k = 1; k <= layers; k++) if ((eng & (1 << k)) != 0) r.LayerHasEngrave[k] = true;
            }

            // 3. Per-pixel level map, then joins.
            int w = map.Width, h = map.Height;
            byte[] lm = new byte[w * h];
            int[] labels = map.Labels;
            for (int p = 0; p < lm.Length; p++) lm[p] = (byte)r.RegionLevel[labels[p]];
            foreach (JoinShape j in plan.Joins)
            {
                if (j == null || j.Polygon == null || j.Polygon.Count == 0) continue;
                int k = Math.Max(1, Math.Min(j.Level, layers));
                Mask hull = Morphology.RasterizePolygon(w, h, ToPixels(src, j.Polygon));
                bool[] hb = hull.Bits;
                for (int p = 0; p < lm.Length; p++)
                {
                    if (!hb[p] || lm[p] >= k) continue;
                    if (lm[p] == 0 && k > 1) continue;   // do not fill holes / outside for upper layers
                    lm[p] = (byte)k;
                }
            }
            r.LevelMap = lm;

            // 4. Piece counts (from the region tree: a piece starts where a region reaches k but its parent does not).
            r.PieceCounts = new int[layers + 1];
            if (plan.Joins.Count == 0)
            {
                for (int id = 1; id < n; id++)
                {
                    int lv = r.RegionLevel[id];
                    int pl = regions[id].ParentId >= 0 ? r.RegionLevel[regions[id].ParentId] : 0;
                    for (int k = pl + 1; k <= lv; k++) r.PieceCounts[k]++;
                }
            }
            else
            {
                for (int k = 1; k <= layers; k++) r.PieceCounts[k] = Regions.CountComponents(LevelMask(lm, w, h, k));
            }

            // 5. Engrave values with effects, per layer (255 = no burn); null where nothing burns.
            r.EngraveMaps = new byte[layers + 1][];
            for (int k = 1; k <= layers; k++)
            {
                r.EngraveMaps[k] = r.LayerHasEngrave[k] ? EngraveEffects.Render(src, r, k) : null;
                r.LayerHasEngrave[k] = r.EngraveMaps[k] != null;
            }
            return r;
        }

        /// <summary>Everything, including cut masks (with kerf), cut PNG images and engrave PNG images.</summary>
        public static LayerResult Build(ProcessedSource src, LayerPlan plan)
        {
            LayerResult r = BuildLevels(src, plan);
            int layers = r.LayerCount;
            int w = src.Map.Width, h = src.Map.Height;
            byte[] lm = r.LevelMap;
            double kerfRadiusPx = Math.Max(0.0, plan.KerfMm) * 0.5 * src.PxPerMm;
            r.CutMasks = new Mask[layers + 1];
            r.Cutouts = new GrayImage[layers + 1];
            r.Engraves = new GrayImage[layers + 1];
            for (int k = 1; k <= layers; k++)
            {
                Mask exact = LevelMask(lm, w, h, k);
                r.PieceCounts[k] = Regions.CountComponents(exact);
                Mask cut = kerfRadiusPx > 0.0 ? Morphology.Dilate(exact, kerfRadiusPx) : exact;
                r.CutMasks[k] = cut;
                GrayImage cimg = new GrayImage(w, h);
                bool[] cb = cut.Bits;
                byte[] cp = cimg.Pixels;
                for (int p = 0; p < cp.Length; p++) cp[p] = cb[p] ? (byte)0 : (byte)255;
                r.Cutouts[k] = cimg;

                // engraving (with effects) was computed by BuildLevels
                byte[] map = r.EngraveMaps[k];
                if (map != null) r.Engraves[k] = new GrayImage(w, h, (byte[])map.Clone());
            }
            return r;
        }


        /// <summary>Make an edit for region regionId (anchored at its Interior point).</summary>
        public static RegionEdit MakeEdit(ProcessedSource src, int regionId, EditKind kind, int level)
        {
            RegionInfo info = src.Map.Regions[regionId];
            RegionEdit e = new RegionEdit();
            e.Kind = kind;
            e.Level = level;
            e.IsInk = info.IsInk;
            e.Anchor = Normalize(src, info.Interior);
            return e;
        }

        /// <summary>Join shape = convex hull of all pixels of the given regions, on the given level.</summary>
        public static JoinShape MakeJoin(ProcessedSource src, IList<int> regionIds, int level)
        {
            RegionMap map = src.Map;
            HashSet<int> ids = new HashSet<int>();
            foreach (int id in regionIds) if (id > 0 && id < map.Regions.Count) ids.Add(id);
            List<Point> pts = new List<Point>();
            foreach (int id in ids)
            {
                Rectangle b = map.Regions[id].Bounds;
                for (int y = b.Top; y < b.Bottom; y++)
                {
                    int minX = -1, maxX = -1;
                    int row = y * map.Width;
                    for (int x = b.Left; x < b.Right; x++)
                    {
                        if (map.Labels[row + x] != id) continue;
                        if (minX < 0) minX = x;
                        maxX = x;
                    }
                    if (minX < 0) continue;
                    // pixel corners, so the hull covers whole pixels
                    pts.Add(new Point(minX, y)); pts.Add(new Point(minX, y + 1));
                    pts.Add(new Point(maxX + 1, y)); pts.Add(new Point(maxX + 1, y + 1));
                }
            }
            JoinShape j = new JoinShape();
            j.Level = level;
            foreach (int id in ids) j.Members.Add(Normalize(src, map.Regions[id].Interior));
            if (pts.Count == 0) return j;
            List<Point> hull = Morphology.ConvexHull(pts);
            foreach (Point p in hull)
                j.Polygon.Add(ToNormalized(src, new PointF(p.X, p.Y)));
            return j;
        }

        /// <summary>Remove the edits whose anchor falls in any of the given regions (back to automatic), and the
        /// joins that cover the interior point of any of them.</summary>
        public static void ResetRegions(ProcessedSource src, LayerPlan plan, ICollection<int> regionIds)
        {
            HashSet<int> ids = new HashSet<int>(regionIds);
            plan.Edits.RemoveAll(delegate(RegionEdit e) { return e == null || ids.Contains(RegionAtNormalized(src, e.Anchor)); });
            int w = src.Map.Width, h = src.Map.Height;
            plan.Joins.RemoveAll(delegate(JoinShape j)
            {
                if (j == null || j.Polygon == null || j.Polygon.Count == 0) return true;
                Mask hull = Morphology.RasterizePolygon(w, h, ToPixels(src, j.Polygon));
                foreach (int id in ids)
                {
                    if (id <= 0 || id >= src.Map.Regions.Count) continue;
                    Point ip = src.Map.Regions[id].Interior;
                    if (hull[ip.X, ip.Y]) return true;
                }
                return false;
            });
        }

        /// <summary>Exact material of one layer (level &gt;= level, no kerf), e.g. for the marching-ants outline.</summary>
        public static Mask LayerMask(LayerResult levels, int width, int height, int level)
        {
            return LevelMask(levels.LevelMap, width, height, level);
        }

        /// <summary>Layers page "Add to this layer": every given region that is below level is raised to it.</summary>
        public static void AddToLayer(ProcessedSource src, LayerPlan plan, LayerResult levels, IEnumerable<int> regionIds, int level)
        {
            foreach (int id in regionIds)
            {
                if (id <= 0 || id >= levels.RegionLevel.Length) continue;
                if (levels.RegionLevel[id] < level) plan.Edits.Add(MakeEdit(src, id, EditKind.SetLevel, level, level));
            }
        }

        /// <summary>Layers page "Remove from this layer": every given region on this layer (or above) is lowered
        /// to the layer below. On the background (level 1) that leaves no material: the region becomes a hole.</summary>
        public static void RemoveFromLayer(ProcessedSource src, LayerPlan plan, LayerResult levels, IEnumerable<int> regionIds, int level)
        {
            foreach (int id in regionIds)
            {
                if (id <= 0 || id >= levels.RegionLevel.Length) continue;
                if (levels.RegionLevel[id] >= level) plan.Edits.Add(MakeEdit(src, id, EditKind.SetLevel, level - 1, level));
            }
        }

        /// <summary>Engrave (on = true) or stop engraving the given regions on one layer.</summary>
        public static void SetEngrave(ProcessedSource src, LayerPlan plan, IEnumerable<int> regionIds, int level, bool on)
        {
            foreach (int id in regionIds)
            {
                if (id <= 0 || id >= src.Map.Regions.Count) continue;
                plan.Edits.Add(MakeEdit(src, id, on ? EditKind.Engrave : EditKind.NoEngrave, level, level));
            }
        }

        // ------------------------------------------------------------------ 1.2: toggle tools and page reset

        /// <summary>Make an edit tied to a layer page (for "Reset this layer").</summary>
        public static RegionEdit MakeEdit(ProcessedSource src, int regionId, EditKind kind, int level, int page)
        {
            RegionEdit e = MakeEdit(src, regionId, kind, level);
            e.Page = page;
            return e;
        }

        /// <summary>What the selected regions already have on layer `level` (pressed state of the toggles).</summary>
        public static ToolState GetToolState(LayerResult levels, ICollection<int> regionIds, int level)
        {
            ToolState s = new ToolState();
            bool onLayer = true, hole = true, merged = true, joined = true, engraved = true;
            int effect = -2, darkness = -2;
            int bit = 1 << level;
            foreach (int id in regionIds)
            {
                if (id <= 0 || id >= levels.RegionLevel.Length) continue;
                s.Count++;
                if (levels.RegionLevel[id] < level) onLayer = false;
                if (!levels.RegionHole[id]) hole = false;
                if (!levels.RegionMerged[id]) merged = false;
                if (levels.RegionJoined == null || !levels.RegionJoined[id]) joined = false;
                bool eng = (levels.RegionEngrave[id] & bit) != 0;
                if (!eng) engraved = false;
                else
                {
                    s.AnyEngraved = true;
                    int e = (levels.RegionEffect != null && level < levels.RegionEffect.Length && levels.RegionEffect[level] != null)
                        ? (int)levels.RegionEffect[level][id] : 0;
                    if (effect == -2) effect = e;
                    else if (effect != e) effect = -1;
                    int dk = (levels.RegionDarkness != null && level < levels.RegionDarkness.Length && levels.RegionDarkness[level] != null)
                        ? levels.RegionDarkness[level][id] : 100;
                    if (darkness == -2) darkness = dk;
                    else if (darkness != dk) darkness = -1;
                }
            }
            if (s.Count == 0) return s;
            s.AllOnLayer = onLayer; s.AllHole = hole; s.AllMerged = merged; s.AllJoined = joined; s.AllEngraved = engraved;
            s.CommonEffect = effect < 0 ? -1 : effect;
            s.CommonDarkness = darkness < 0 ? -1 : darkness;
            return s;
        }

        /// <summary>"Cut on this layer" toggle: on = Add to this layer, off = Remove from this layer.</summary>
        public static void SetOnLayer(ProcessedSource src, LayerPlan plan, LayerResult levels, IEnumerable<int> regionIds, int level, bool on)
        {
            foreach (int id in regionIds)
            {
                if (id <= 0 || id >= levels.RegionLevel.Length) continue;
                if (on && levels.RegionLevel[id] < level) plan.Edits.Add(MakeEdit(src, id, EditKind.SetLevel, level, level));
                if (!on && levels.RegionLevel[id] >= level) plan.Edits.Add(MakeEdit(src, id, EditKind.SetLevel, level - 1, level));
            }
        }

        /// <summary>"Through-hole" toggle. Off removes the through-hole edits of those regions (from any page), so
        /// each region goes back to what it was before.</summary>
        public static void SetHole(ProcessedSource src, LayerPlan plan, LayerResult levels, IEnumerable<int> regionIds, int page, bool on)
        {
            HashSet<int> ids = new HashSet<int>(regionIds);
            if (on)
            {
                foreach (int id in ids) if (id > 0 && id < levels.RegionLevel.Length) plan.Edits.Add(MakeEdit(src, id, EditKind.SetLevel, 0, page));
                return;
            }
            plan.Edits.RemoveAll(delegate(RegionEdit e)
            {
                return e != null && e.Kind == EditKind.SetLevel && e.Level == 0 && ids.Contains(RegionAtNormalized(src, e.Anchor));
            });
        }

        /// <summary>"Merge into surrounding" toggle. Off removes Merge edits and, for pieces merged automatically
        /// because they are tiny, adds a Keep edit (this replaces the old "Keep as piece" button).</summary>
        public static void SetMerged(ProcessedSource src, LayerPlan plan, LayerResult levels, IEnumerable<int> regionIds, int page, bool on)
        {
            HashSet<int> ids = new HashSet<int>(regionIds);
            plan.Edits.RemoveAll(delegate(RegionEdit e)
            {
                return e != null && (e.Kind == EditKind.Merge || e.Kind == EditKind.Keep) && ids.Contains(RegionAtNormalized(src, e.Anchor));
            });
            foreach (int id in ids)
            {
                if (id <= 0 || id >= levels.RegionLevel.Length) continue;
                if (on) plan.Edits.Add(MakeEdit(src, id, EditKind.Merge, 0, page));
                else if (levels.RegionTiny[id]) plan.Edits.Add(MakeEdit(src, id, EditKind.Keep, 0, page));
            }
        }

        /// <summary>"Join together" toggle. On (needs 2+ regions) adds one join of all of them on `level`;
        /// off removes every join that any of the regions belongs to.</summary>
        public static void SetJoined(ProcessedSource src, LayerPlan plan, IList<int> regionIds, int level, bool on)
        {
            if (on)
            {
                if (regionIds.Count < 2) return;
                JoinShape j = MakeJoin(src, regionIds, level);
                j.Page = level;
                plan.Joins.Add(j);
                return;
            }
            HashSet<int> ids = new HashSet<int>(regionIds);
            plan.Joins.RemoveAll(delegate(JoinShape j)
            {
                if (j == null) return true;
                foreach (PointF a in j.Members) if (ids.Contains(RegionAtNormalized(src, a))) return true;
                return false;
            });
        }

        /// <summary>Set how dark the regions' engraving burns on one layer (0-100 %; 100 = full strength).</summary>
        public static void SetDarkness(ProcessedSource src, LayerPlan plan, IEnumerable<int> regionIds, int level, int strength)
        {
            int s = Math.Max(0, Math.Min(100, strength));
            HashSet<int> ids = new HashSet<int>(regionIds);
            // replace earlier darkness edits of these regions on this layer, so dragging the slider does not pile up edits
            plan.Edits.RemoveAll(delegate(RegionEdit e)
            {
                return e != null && e.Kind == EditKind.Darkness && e.Level == level && ids.Contains(RegionAtNormalized(src, e.Anchor));
            });
            foreach (int id in ids)
            {
                if (id <= 0 || id >= src.Map.Regions.Count) continue;
                RegionEdit e = MakeEdit(src, id, EditKind.Darkness, level, level);
                e.Strength = s;
                plan.Edits.Add(e);
            }
        }

        /// <summary>Set the engrave effect of the regions on one layer (and engrave them on that layer).</summary>
        public static void SetEffect(ProcessedSource src, LayerPlan plan, IEnumerable<int> regionIds, int level, EngraveEffect effect)
        {
            foreach (int id in regionIds)
            {
                if (id <= 0 || id >= src.Map.Regions.Count) continue;
                plan.Edits.Add(MakeEdit(src, id, EditKind.Engrave, level, level));
                RegionEdit e = MakeEdit(src, id, EditKind.Effect, level, level);
                e.Effect = effect;
                plan.Edits.Add(e);
            }
        }

        /// <summary>"Reset this layer": remove every edit and join made on this layer page.</summary>
        public static void ResetPage(LayerPlan plan, int level)
        {
            plan.Edits.RemoveAll(delegate(RegionEdit e) { return e == null || e.Page == level; });
            plan.Joins.RemoveAll(delegate(JoinShape j) { return j == null || j.Page == level; });
        }

        /// <summary>Ids of every region that has material on the given layer (for "Select all").</summary>
        public static List<int> RegionsOnLayer(LayerResult levels, int level)
        {
            List<int> ids = new List<int>();
            for (int id = 1; id < levels.RegionLevel.Length; id++) if (levels.RegionLevel[id] >= level) ids.Add(id);
            return ids;
        }

        /// <summary>Deep copy of a plan (for undo).</summary>
        public static LayerPlan ClonePlan(LayerPlan plan)
        {
            LayerPlan c = new LayerPlan();
            c.LayerCount = plan.LayerCount;
            c.TinyAreaMm2 = plan.TinyAreaMm2;
            c.KerfMm = plan.KerfMm;
            foreach (RegionEdit e in plan.Edits)
            {
                if (e == null) continue;
                RegionEdit ce = new RegionEdit();
                ce.Kind = e.Kind; ce.Level = e.Level; ce.Anchor = e.Anchor; ce.IsInk = e.IsInk; ce.Page = e.Page; ce.Effect = e.Effect; ce.Strength = e.Strength;
                c.Edits.Add(ce);
            }
            foreach (JoinShape j in plan.Joins)
            {
                if (j == null) continue;
                JoinShape cj = new JoinShape();
                cj.Level = j.Level;
                cj.Page = j.Page;
                cj.Polygon.AddRange(j.Polygon);
                cj.Members.AddRange(j.Members);
                c.Joins.Add(cj);
            }
            return c;
        }

        /// <summary>Region id under a normalised design point (0 if outside the canvas).</summary>
        public static int RegionAtNormalized(ProcessedSource src, PointF p)
        {
            RegionMap map = src.Map;
            if (float.IsNaN(p.X) || float.IsNaN(p.Y)) return 0;
            PointF c = FromNormalized(src, p);
            int x = (int)Math.Floor(c.X);
            int y = (int)Math.Floor(c.Y);
            if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) return 0;
            return map.Labels[y * map.Width + x];
        }

        /// <summary>
        /// Canvas pixel coordinates -> normalised design coordinates: 0..1 across the design itself, the white
        /// margin excluded. Anchors stored this way stay on the same spot of the artwork when the width or the
        /// resolution changes (the margin is a fixed number of millimetres, so it is not a fixed fraction).
        /// </summary>
        public static PointF ToNormalized(ProcessedSource src, PointF canvasPx)
        {
            int m = src.MarginPx;
            return new PointF((canvasPx.X - m) / DesignPxW(src), (canvasPx.Y - m) / DesignPxH(src));
        }

        /// <summary>Normalised design coordinates -> canvas pixel coordinates.</summary>
        public static PointF FromNormalized(ProcessedSource src, PointF n)
        {
            int m = src.MarginPx;
            return new PointF(m + n.X * DesignPxW(src), m + n.Y * DesignPxH(src));
        }

        /// <summary>Normalised design position of the centre of a canvas pixel.</summary>
        public static PointF NormalizePixel(ProcessedSource src, Point pixel)
        {
            return ToNormalized(src, new PointF(pixel.X + 0.5f, pixel.Y + 0.5f));
        }

        // ---------------------------------------------------------------- helpers

        private static int ClampLayers(int n)
        {
            return Math.Max(1, Math.Min(4, n));
        }

        private static float DesignPxW(ProcessedSource src)
        {
            return Math.Max(1, src.Map.Width - 2 * src.MarginPx);
        }

        private static float DesignPxH(ProcessedSource src)
        {
            return Math.Max(1, src.Map.Height - 2 * src.MarginPx);
        }

        private static PointF Normalize(ProcessedSource src, Point p)
        {
            return NormalizePixel(src, p);
        }

        private static List<PointF> ToPixels(ProcessedSource src, List<PointF> normalized)
        {
            List<PointF> pts = new List<PointF>(normalized.Count);
            foreach (PointF p in normalized) pts.Add(FromNormalized(src, p));
            return pts;
        }

        private static Mask LevelMask(byte[] lm, int w, int h, int k)
        {
            Mask m = new Mask(w, h);
            bool[] b = m.Bits;
            for (int p = 0; p < lm.Length; p++) b[p] = lm[p] >= k;
            return m;
        }

        /// <summary>Region ids with every parent before its children.</summary>
        private static int[] TreeOrder(RegionMap map)
        {
            int n = map.Regions.Count;
            int[] order = new int[n];
            bool[] seen = new bool[n];
            int count = 0;
            Queue<int> q = new Queue<int>();
            q.Enqueue(0);
            seen[0] = true;
            while (q.Count > 0)
            {
                int id = q.Dequeue();
                order[count++] = id;
                foreach (int c in map.Regions[id].Children)
                {
                    if (c < 0 || c >= n || seen[c]) continue;
                    seen[c] = true;
                    q.Enqueue(c);
                }
            }
            // regions not reachable through Children (should not happen): append by depth order
            if (count < n)
            {
                List<int> rest = new List<int>();
                for (int i = 0; i < n; i++) if (!seen[i]) rest.Add(i);
                rest.Sort(delegate(int a, int b) { return map.Regions[a].Depth.CompareTo(map.Regions[b].Depth); });
                foreach (int i in rest) order[count++] = i;
            }
            return order;
        }
    }
}
