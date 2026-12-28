using System;
using System.Collections.Generic;
using System.Linq;

namespace SilksongCollectibleMap
{
    internal static partial class TerrainCacheBuilder
    {
        private static double Median(List<double> vals)
        {
            vals.Sort();
            int n = vals.Count;
            if (n == 0) return 0.0;
            return (n & 1) == 1 ? vals[n / 2] : 0.5 * (vals[n / 2 - 1] + vals[n / 2]);
        }

        /// <summary>
        /// Solves the least-squares room layout system via sparse Conjugate Gradient on A^T A x = A^T b.
        /// Converges to &lt; 1e-10 in &lt; 5ms for 450+ rooms with zero dense matrix allocation.
        /// </summary>
        private static Dictionary<string, (double x, double y)> SolveComponent(
            List<string> comp,
            Dictionary<(string, string), List<(double dx, double dy)>> pairEdges)
        {
            int n = comp.Count;
            if (n == 1) return new Dictionary<string, (double, double)>(StringComparer.Ordinal) { [comp[0]] = (0.0, 0.0) };

            var idx = new Dictionary<string, int>(n, StringComparer.Ordinal);
            for (int i = 0; i < n; i++) idx[comp[i]] = i;

            var edges = new List<(int a, int b, double dx, double dy)>();
            foreach (var kv in pairEdges)
            {
                if (!idx.TryGetValue(kv.Key.Item1, out int ia) || !idx.TryGetValue(kv.Key.Item2, out int ib)) continue;
                var dxs = new List<double>(kv.Value.Count);
                var dys = new List<double>(kv.Value.Count);
                foreach (var e in kv.Value) { dxs.Add(e.dx); dys.Add(e.dy); }
                edges.Add((ia, ib, Median(dxs), Median(dys)));
            }

            string anchorName = idx.ContainsKey("bonetown") ? "bonetown" : comp.OrderBy(s => s, StringComparer.Ordinal).First();
            int anchor = idx[anchorName];

            // Build sparse A^T b for X and Y
            double[] rhsX = new double[n];
            double[] rhsY = new double[n];
            foreach (var e in edges)
            {
                rhsX[e.b] += e.dx;
                rhsX[e.a] -= e.dx;
                rhsY[e.b] += e.dy;
                rhsY[e.a] -= e.dy;
            }

            double[] xs = SolveLaplacianCG(n, edges, anchor, rhsX);
            double[] ys = SolveLaplacianCG(n, edges, anchor, rhsY);

            var res = new Dictionary<string, (double, double)>(n, StringComparer.Ordinal);
            for (int i = 0; i < n; i++) res[comp[i]] = (xs[i], ys[i]);
            return res;
        }

        private static double[] SolveLaplacianCG(int n, List<(int a, int b, double dx, double dy)> edges, int anchor, double[] rhs)
        {
            // Diagonal preconditioner for fast convergence
            double[] invDiag = new double[n];
            foreach (var e in edges) { invDiag[e.a] += 1.0; invDiag[e.b] += 1.0; }
            invDiag[anchor] += 100.0;
            for (int i = 0; i < n; i++) invDiag[i] = invDiag[i] > 0 ? 1.0 / invDiag[i] : 1.0;

            double[] x = new double[n];
            double[] r = (double[])rhs.Clone();
            double[] z = new double[n];
            double[] p = new double[n];
            double[] Ap = new double[n];

            double rzOld = 0;
            for (int i = 0; i < n; i++)
            {
                z[i] = r[i] * invDiag[i];
                p[i] = z[i];
                rzOld += r[i] * z[i];
            }

            int maxIter = Math.Max(n * 20, 1000);
            for (int iter = 0; iter < maxIter; iter++)
            {
                if (rzOld < 1e-28) break;
                Array.Clear(Ap, 0, n);
                foreach (var e in edges)
                {
                    double diff = p[e.b] - p[e.a];
                    Ap[e.b] += diff;
                    Ap[e.a] -= diff;
                }
                Ap[anchor] += 100.0 * p[anchor];

                double pAp = 0;
                for (int i = 0; i < n; i++) pAp += p[i] * Ap[i];
                if (pAp <= 1e-34) break;

                double alpha = rzOld / pAp;
                double rzNew = 0;
                for (int i = 0; i < n; i++)
                {
                    x[i] += alpha * p[i];
                    r[i] -= alpha * Ap[i];
                    z[i] = r[i] * invDiag[i];
                    rzNew += r[i] * z[i];
                }
                if (rzNew < 1e-28) break;
                double beta = rzNew / rzOld;
                for (int i = 0; i < n; i++) p[i] = z[i] + beta * p[i];
                rzOld = rzNew;
            }
            return x;
        }

        private static void CompBbox(Dictionary<string, ExtractedRoom> rooms, Dictionary<string, (double x, double y)> pos,
            out double minX, out double minY, out double maxX, out double maxY)
        {
            minX = double.MaxValue; minY = double.MaxValue; maxX = double.MinValue; maxY = double.MinValue;
            foreach (var kv in pos)
            {
                var r = rooms[kv.Key];
                if (kv.Value.x < minX) minX = kv.Value.x;
                if (kv.Value.y < minY) minY = kv.Value.y;
                if (kv.Value.x + r.TmW > maxX) maxX = kv.Value.x + r.TmW;
                if (kv.Value.y + r.TmH > maxY) maxY = kv.Value.y + r.TmH;
            }
        }

        private static IntCrop AirTightBbox(ExtractedRoom r, int pad)
        {
            int w = r.TmW, h = r.TmH;
            int minX = w, minY = h, maxX = -1, maxY = -1;
            byte[] air = r.AirGrid;
            for (int y = 0; y < h; y++)
            {
                int off = y * w;
                for (int x = 0; x < w; x++)
                {
                    if (air[off + x] != 0)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            if (maxX < 0) return new IntCrop(0, 0, w, h);
            return new IntCrop(
                Math.Max(0, minX - pad),
                Math.Max(0, minY - pad),
                Math.Min(w, maxX + 1 + pad),
                Math.Min(h, maxY + 1 + pad));
        }

        private static Dictionary<string, (int lx, int ly)> PackShelf(
            List<(string key, int w, int h)> items,
            int maxRowW, int gapX, int gapY,
            out int totalW, out int totalH)
        {
            items.Sort((a, b) =>
            {
                int c = b.h.CompareTo(a.h);
                if (c != 0) return c;
                c = b.w.CompareTo(a.w);
                if (c != 0) return c;
                return string.CompareOrdinal(a.key, b.key);
            });

            var rows = new List<(List<(string key, int w, int h)> items, int rw, int rh)>();
            var curRow = new List<(string key, int w, int h)>();
            int curW = 0, curH = 0;
            foreach (var it in items)
            {
                int needW = curRow.Count == 0 ? it.w : curW + gapX + it.w;
                if (curRow.Count > 0 && needW > maxRowW)
                {
                    rows.Add((curRow, curW, curH));
                    curRow = new List<(string, int, int)> { it };
                    curW = it.w;
                    curH = it.h;
                }
                else
                {
                    curRow.Add(it);
                    curW = needW;
                    if (it.h > curH) curH = it.h;
                }
            }
            if (curRow.Count > 0) rows.Add((curRow, curW, curH));

            totalW = rows.Count > 0 ? rows.Max(r => r.rw) : 100;
            totalH = rows.Sum(r => r.rh) + gapY * Math.Max(0, rows.Count - 1);

            var placements = new Dictionary<string, (int, int)>(items.Count, StringComparer.Ordinal);
            int yTop = totalH;
            foreach (var row in rows)
            {
                int x = 0;
                foreach (var it in row.items)
                {
                    int ly = yTop - row.rh + (row.rh - it.h) / 2;
                    placements[it.key] = (x, ly);
                    x += it.w + gapX;
                }
                yTop -= row.rh + gapY;
            }
            return placements;
        }

        internal const int MaxCanvasAxis = 16384;
        internal const long MaxCanvasArea = 64L * 1024 * 1024;
        internal const long MaxScaledTilePixels = 360L * 1024 * 1024;

        /// <summary>
        /// Validates that the 1x logical terrain canvas fits within GPU texture dimension limits
        /// and total memory budget (Alpha8 FogMask + temporary owner/pixel buffers).
        /// </summary>
        internal static bool ValidateCanvasBudget(int width, int height, out string reason, int maxTextureSize = MaxCanvasAxis)
        {
            int axisLimit = Math.Min(MaxCanvasAxis, maxTextureSize > 0 ? maxTextureSize : MaxCanvasAxis);
            if (width <= 0 || height <= 0)
            {
                reason = $"生成的地形画布尺寸无效: {width}x{height}";
                return false;
            }
            if (width > axisLimit || height > axisLimit)
            {
                reason = $"生成的地形画布单边超限: {width}x{height}（单边上限 {axisLimit}）";
                return false;
            }
            long area = (long)width * height;
            if (area > MaxCanvasArea)
            {
                reason = $"生成的地形画布总面积超限: {width}x{height}（{area:N0} 格，上限 {MaxCanvasArea:N0}）";
                return false;
            }
            reason = null;
            return true;
        }

        /// <summary>
        /// Packs inset sub-area and atlas panels around the stitched main map in a single unified FFD 2D layout:
        /// fills right-side columns up to an old-GPU-safe width cap (&lt;= 8192px) before overflowing neatly
        /// into horizontal shelves below the main map.
        /// </summary>
        internal static List<(int X0, int Y0, int X1, int Y1)> PackInsetPanels(
            int mainMinX,
            int mainMinY,
            int mainMaxX,
            int mainMaxY,
            IReadOnlyList<(int W, int H)> panelSizes,
            int rightGap = 140,
            int padGap = 56,
            int targetMaxWidth = 0,
            int maxAxis = MaxCanvasAxis)
        {
            var result = new List<(int X0, int Y0, int X1, int Y1)>(panelSizes?.Count ?? 0);
            if (panelSizes == null || panelSizes.Count == 0)
                return result;

            for (int i = 0; i < panelSizes.Count; i++)
                result.Add(default);

            int mainW = Math.Max(0, mainMaxX - mainMinX);
            int effectiveAxisCap = Math.Min(maxAxis > 0 ? maxAxis : MaxCanvasAxis, 8192);
            int safeRightCap = Math.Max(mainW + 1200, Math.Min(effectiveAxisCap - 160, 8020));
            if (targetMaxWidth <= 0)
                targetMaxWidth = Math.Clamp(mainW + 4850, 7200, safeRightCap);

            int rightStartX = mainMaxX + rightGap;
            int rightLimitX = mainMinX + targetMaxWidth;
            int shelfLimitX = Math.Max(rightLimitX, mainMaxX);

            int[] order = new int[panelSizes.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) =>
            {
                int cmpH = panelSizes[b].H.CompareTo(panelSizes[a].H);
                if (cmpH != 0) return cmpH;
                int cmpW = panelSizes[b].W.CompareTo(panelSizes[a].W);
                return cmpW != 0 ? cmpW : a.CompareTo(b);
            });

            var rightCols = new List<(int X, int W, int CurYTop)>();
            int colStartTop = mainMaxY - 40;
            int rightFloorY = mainMinY - 120;
            int lowestY = mainMinY;

            bool inBottomBand = false;
            int shelfX = mainMinX;
            int shelfYTop = 0;
            int shelfRowMaxH = 0;

            for (int oi = 0; oi < order.Length; oi++)
            {
                int idx = order[oi];
                int w = Math.Max(1, panelSizes[idx].W);
                int h = Math.Max(1, panelSizes[idx].H);

                int colFloor = inBottomBand ? Math.Max(rightFloorY, shelfYTop + padGap) : rightFloorY;
                bool placedRight = false;

                // 1. First-Fit into an existing right-side column
                for (int ci = 0; ci < rightCols.Count; ci++)
                {
                    var col = rightCols[ci];
                    bool isLastCol = ci == rightCols.Count - 1;
                    bool widthOk = w <= col.W || (isLastCol && col.X + w <= rightLimitX);
                    if (widthOk && col.CurYTop - h >= colFloor)
                    {
                        int bx0 = col.X;
                        int by1 = col.CurYTop;
                        int by0 = by1 - h;
                        int bx1 = bx0 + w;
                        result[idx] = (bx0, by0, bx1, by1);

                        int newW = Math.Max(col.W, w);
                        rightCols[ci] = (col.X, newW, by0 - padGap);
                        if (by0 < lowestY) lowestY = by0;
                        placedRight = true;
                        break;
                    }
                }

                // 2. Open a new right-side column if within targetMaxWidth and height floor
                if (!placedRight)
                {
                    int nextX = rightCols.Count == 0
                        ? rightStartX
                        : rightCols[rightCols.Count - 1].X + rightCols[rightCols.Count - 1].W + padGap;
                    if (nextX + w <= rightLimitX && (colStartTop - h >= colFloor || (!inBottomBand && rightCols.Count == 0)))
                    {
                        int bx0 = nextX;
                        int by1 = colStartTop;
                        int by0 = by1 - h;
                        int bx1 = bx0 + w;
                        result[idx] = (bx0, by0, bx1, by1);

                        rightCols.Add((bx0, w, by0 - padGap));
                        if (by0 < lowestY) lowestY = by0;
                        placedRight = true;
                    }
                }

                if (placedRight) continue;

                // 3. Overflow neatly into horizontal shelves below the main map
                if (!inBottomBand)
                {
                    inBottomBand = true;
                    shelfX = mainMinX;
                    shelfYTop = lowestY - padGap;
                    shelfRowMaxH = 0;
                }

                if (shelfX > mainMinX && shelfX + w > shelfLimitX)
                {
                    shelfX = mainMinX;
                    shelfYTop -= shelfRowMaxH + padGap;
                    shelfRowMaxH = 0;
                }

                int sbx0 = shelfX;
                int sby1 = shelfYTop;
                int sby0 = sby1 - h;
                int sbx1 = sbx0 + w;
                result[idx] = (sbx0, sby0, sbx1, sby1);

                shelfX = sbx1 + padGap;
                if (h > shelfRowMaxH) shelfRowMaxH = h;
                if (sby0 < lowestY) lowestY = sby0;
            }

            return result;
        }

        internal static bool TileHasVisibleContent(
            byte[] zoneGrid,
            byte[] wallZone,
            byte[] crust,
            int twTotal,
            int thTotal,
            int tx0,
            int ty0,
            int tw,
            int th,
            IReadOnlyList<PanelBox> panelBoxes,
            int ox,
            int oy)
        {
            if (panelBoxes != null)
            {
                for (int i = 0; i < panelBoxes.Count; i++)
                {
                    var pb = panelBoxes[i];
                    int gx0 = pb.X0 - ox;
                    int gy0 = thTotal - (pb.Y1 - oy);
                    int gx1 = pb.X1 - ox;
                    int gy1 = thTotal - (pb.Y0 - oy);
                    if (gx1 >= tx0 - 4 && gx0 <= tx0 + tw + 4 && gy1 >= ty0 - 4 && gy0 <= ty0 + th + 4)
                        return true;
                }
            }

            if (zoneGrid == null || wallZone == null) return true;
            int yEnd = Math.Min(thTotal, ty0 + th);
            int xEnd = Math.Min(twTotal, tx0 + tw);
            for (int y = Math.Max(0, ty0); y < yEnd; y++)
            {
                int rowOff = y * twTotal;
                for (int x = Math.Max(0, tx0); x < xEnd; x++)
                {
                    int idx = rowOff + x;
                    if (zoneGrid[idx] != 0 || wallZone[idx] != 0 || (crust != null && crust[idx] != 0))
                        return true;
                }
            }
            return false;
        }

        private static void BuildTerrainGrids(
            Dictionary<string, ExtractedRoom> rooms,
            Dictionary<string, (int x, int y)> worldPos,
            Dictionary<string, IntCrop> roomCrops,
            int OX, int OY, int TW, int TH,
            Dictionary<string, byte> zoneToIdx,
            IReadOnlyDictionary<string, string> vanillaSceneZones,
            out byte[] zoneGrid,
            out byte[] wallZone,
            out byte[] crust)
        {
            int total = TW * TH;
            zoneGrid = new byte[total];

            foreach (var kv in worldPos)
            {
                string sc = kv.Key;
                var r = rooms[sc];
                bool hasCrop = roomCrops.TryGetValue(sc, out var cr);
                int cx0 = hasCrop ? cr.X0 : 0;
                int cy0 = hasCrop ? cr.Y0 : 0;
                int cx1 = hasCrop ? cr.X1 : r.TmW;
                int cy1 = hasCrop ? cr.Y1 : r.TmH;
                int drawX = kv.Value.x + cx0;
                int drawY = kv.Value.y + cy0;
                int h = cy1 - cy0;
                int w = cx1 - cx0;
                int c0 = drawX - OX;
                int r0 = TH - (drawY - OY + h);
                byte zidx = zoneToIdx[ResolveZoneForScene(sc, vanillaSceneZones).Zid];
                byte[] air = r.AirGrid;
                int tmW = r.TmW;

                for (int dy = 0; dy < h; dy++)
                {
                    int dstRow = r0 + dy;
                    if (dstRow < 0 || dstRow >= TH) continue;
                    int srcY = cy1 - 1 - dy;
                    int srcOff = srcY * tmW + cx0;
                    int dstOff = dstRow * TW + c0;
                    for (int dx = 0; dx < w; dx++)
                    {
                        int dstCol = c0 + dx;
                        if (dstCol < 0 || dstCol >= TW) continue;
                        if (air[srcOff + dx] != 0)
                            zoneGrid[dstOff + dx] = zidx;
                    }
                }
            }

            // 8-neighbor wall outline (1 tile adjacent to air)
            wallZone = new byte[total];
            int[] drs = { -1, 1, 0, 0, -1, -1, 1, 1 };
            int[] dcs = { 0, 0, -1, 1, -1, 1, -1, 1 };
            for (int k = 0; k < 8; k++)
            {
                int dr = drs[k], dc = dcs[k];
                int sr0 = Math.Max(0, -dr), sr1 = TH - Math.Max(0, dr);
                int sc0 = Math.Max(0, -dc), sc1 = TW - Math.Max(0, dc);
                int dr0 = Math.Max(0, dr), dc0 = Math.Max(0, dc);
                int rCnt = sr1 - sr0, cCnt = sc1 - sc0;
                for (int ry = 0; ry < rCnt; ry++)
                {
                    int sOff = (sr0 + ry) * TW + sc0;
                    int dOff = (dr0 + ry) * TW + dc0;
                    for (int rx = 0; rx < cCnt; rx++)
                    {
                        if (zoneGrid[dOff + rx] == 0 && wallZone[dOff + rx] == 0)
                        {
                            byte sv = zoneGrid[sOff + rx];
                            if (sv > 0) wallZone[dOff + rx] = sv;
                        }
                    }
                }
            }

            // 5-iteration 8-connected dilation for dark rock crust
            crust = new byte[total];
            byte[] crustNext = new byte[total];
            for (int i = 0; i < total; i++) if (zoneGrid[i] > 0) crust[i] = 1;
            for (int pass = 0; pass < 5; pass++)
            {
                Array.Clear(crustNext, 0, total);
                for (int y = 0; y < TH; y++)
                {
                    int off = y * TW;
                    for (int x = 0; x < TW; x++)
                    {
                        if (crust[off + x] != 0)
                        {
                            crustNext[off + x] = 1;
                            if (x > 0) crustNext[off + x - 1] = 1;
                            if (x + 1 < TW) crustNext[off + x + 1] = 1;
                        }
                    }
                }
                Array.Clear(crust, 0, total);
                for (int y = 0; y < TH; y++)
                {
                    int off = y * TW;
                    int up = (y > 0) ? (y - 1) * TW : -1;
                    int dn = (y + 1 < TH) ? (y + 1) * TW : -1;
                    for (int x = 0; x < TW; x++)
                    {
                        if (crustNext[off + x] != 0)
                        {
                            crust[off + x] = 1;
                            if (up >= 0) crust[up + x] = 1;
                            if (dn >= 0) crust[dn + x] = 1;
                        }
                    }
                }
            }
        }

        private static byte[] RenderTerrainTileRgb(
            byte[] zoneGrid,
            byte[] wallZone,
            byte[] crust,
            int TW, int TH,
            int tx0, int ty0, int tw, int th, int scale,
            List<ZoneRule> zoneList,
            Dictionary<string, ExtractedRoom> rooms,
            Dictionary<string, (int x, int y)> worldPos,
            Dictionary<string, IntCrop> roomCrops,
            List<PanelBox> panelBoxes,
            int OX, int OY)
        {
            byte[] fillR = new byte[zoneList.Count + 1], fillG = new byte[zoneList.Count + 1], fillB = new byte[zoneList.Count + 1];
            byte[] edgeR = new byte[zoneList.Count + 1], edgeG = new byte[zoneList.Count + 1], edgeB = new byte[zoneList.Count + 1];
            fillR[0] = 10; fillG[0] = 13; fillB[0] = 19;
            for (int i = 0; i < zoneList.Count; i++)
            {
                fillR[i + 1] = zoneList[i].FillR; fillG[i + 1] = zoneList[i].FillG; fillB[i + 1] = zoneList[i].FillB;
                edgeR[i + 1] = zoneList[i].EdgeR; edgeG[i + 1] = zoneList[i].EdgeG; edgeB[i + 1] = zoneList[i].EdgeB;
            }

            int pw = tw * scale;
            int ph = th * scale;
            byte[] rgb = new byte[pw * ph * 3];

            for (int ly = 0; ly < th; ly++)
            {
                int gy = ty0 + ly;
                int gRow = gy * TW;
                int gUp = gy > 0 ? (gy - 1) * TW : -1;
                int gDn = gy + 1 < TH ? (gy + 1) * TW : -1;

                for (int lx = 0; lx < tw; lx++)
                {
                    int gx = tx0 + lx;
                    int gi = gRow + gx;
                    byte z = zoneGrid[gi];
                    byte w = wallZone[gi];

                    if (scale == 1)
                    {
                        int p = (ly * pw + lx) * 3;
                        if (w > 0)
                        {
                            rgb[p] = edgeR[w]; rgb[p + 1] = edgeG[w]; rgb[p + 2] = edgeB[w];
                        }
                        else if (z > 0)
                        {
                            byte r = fillR[z], g = fillG[z], b = fillB[z];
                            if (gDn >= 0 && zoneGrid[gDn + gx] == 0)
                            {
                                r = (byte)Math.Min(255, r + 16);
                                g = (byte)Math.Min(255, g + 16);
                                b = (byte)Math.Min(255, b + 16);
                            }
                            rgb[p] = r; rgb[p + 1] = g; rgb[p + 2] = b;
                        }
                        else if (crust[gi] != 0)
                        {
                            rgb[p] = 20; rgb[p + 1] = 24; rgb[p + 2] = 33;
                        }
                        else
                        {
                            rgb[p] = 10; rgb[p + 1] = 13; rgb[p + 2] = 19;
                        }
                        continue;
                    }

                    // High-res 2x / 3x sub-tile rendering!
                    if (z > 0)
                    {
                        byte fr = fillR[z], fg = fillG[z], fb = fillB[z];
                        bool floorBelow = gDn >= 0 && zoneGrid[gDn + gx] == 0;
                        bool ceilAbove = gUp >= 0 && zoneGrid[gUp + gx] == 0;
                        for (int sy = 0; sy < scale; sy++)
                        {
                            byte rr = fr, gg = fg, bb = fb;
                            if (floorBelow && sy == scale - 1)
                            {
                                rr = (byte)Math.Min(255, fr + 20);
                                gg = (byte)Math.Min(255, fg + 20);
                                bb = (byte)Math.Min(255, fb + 20);
                            }
                            else if (ceilAbove && sy == 0 && scale >= 3)
                            {
                                rr = (byte)Math.Max(0, fr - 8);
                                gg = (byte)Math.Max(0, fg - 8);
                                bb = (byte)Math.Max(0, fb - 8);
                            }
                            int dstRow = (ly * scale + sy) * pw + lx * scale;
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int p = (dstRow + sx) * 3;
                                rgb[p] = rr; rgb[p + 1] = gg; rgb[p + 2] = bb;
                            }
                        }
                    }
                    else if (w > 0)
                    {
                        bool airUp = gUp >= 0 && zoneGrid[gUp + gx] > 0;
                        bool airDn = gDn >= 0 && zoneGrid[gDn + gx] > 0;
                        bool airLt = gx > 0 && zoneGrid[gRow + gx - 1] > 0;
                        bool airRt = gx + 1 < TW && zoneGrid[gRow + gx + 1] > 0;
                        bool airUL = gUp >= 0 && gx > 0 && zoneGrid[gUp + gx - 1] > 0;
                        bool airUR = gUp >= 0 && gx + 1 < TW && zoneGrid[gUp + gx + 1] > 0;
                        bool airDL = gDn >= 0 && gx > 0 && zoneGrid[gDn + gx - 1] > 0;
                        bool airDR = gDn >= 0 && gx + 1 < TW && zoneGrid[gDn + gx + 1] > 0;

                        byte er = edgeR[w], eg = edgeG[w], eb = edgeB[w];
                        byte mr = (byte)((er * 45 + 20 * 55) / 100);
                        byte mg = (byte)((eg * 45 + 24 * 55) / 100);
                        byte mb = (byte)((eb * 45 + 33 * 55) / 100);
                        int last = scale - 1;

                        for (int sy = 0; sy < scale; sy++)
                        {
                            int dstRow = (ly * scale + sy) * pw + lx * scale;
                            for (int sx = 0; sx < scale; sx++)
                            {
                                bool isEdge =
                                    (airUp && sy == 0) ||
                                    (airDn && sy == last) ||
                                    (airLt && sx == 0) ||
                                    (airRt && sx == last) ||
                                    (airUL && sy == 0 && sx == 0) ||
                                    (airUR && sy == 0 && sx == last) ||
                                    (airDL && sy == last && sx == 0) ||
                                    (airDR && sy == last && sx == last);

                                bool isBevel = !isEdge && scale >= 3 && (
                                    (airUp && sy == 1) ||
                                    (airDn && sy == last - 1) ||
                                    (airLt && sx == 1) ||
                                    (airRt && sx == last - 1));

                                int p = (dstRow + sx) * 3;
                                if (isEdge)
                                {
                                    rgb[p] = er; rgb[p + 1] = eg; rgb[p + 2] = eb;
                                }
                                else if (isBevel)
                                {
                                    rgb[p] = mr; rgb[p + 1] = mg; rgb[p + 2] = mb;
                                }
                                else
                                {
                                    rgb[p] = 20; rgb[p + 1] = 24; rgb[p + 2] = 33;
                                }
                            }
                        }
                    }
                    else
                    {
                        byte cr = crust[gi] != 0 ? (byte)20 : (byte)10;
                        byte cg = crust[gi] != 0 ? (byte)24 : (byte)13;
                        byte cb = crust[gi] != 0 ? (byte)33 : (byte)19;
                        for (int sy = 0; sy < scale; sy++)
                        {
                            int dstRow = (ly * scale + sy) * pw + lx * scale;
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int p = (dstRow + sx) * 3;
                                rgb[p] = cr; rgb[p + 1] = cg; rgb[p + 2] = cb;
                            }
                        }
                    }
                }
            }

            // Draw Room Features (Water, Platforms, Spikes/Hazards) at full sub-tile scale, clipped to this tile!
            DrawRoomFeaturesForTile(rgb, pw, ph, zoneGrid, TW, TH, tx0, ty0, tw, th, scale, rooms, worldPos, roomCrops, OX, OY);

            // Draw Inset Panel Borders clipped to this tile
            int borderW = Math.Max(2, scale);
            foreach (var pb in panelBoxes)
            {
                int gx0 = pb.X0 - OX;
                int gy0 = TH - (pb.Y1 - OY);
                int gx1 = pb.X1 - OX;
                int gy1 = TH - (pb.Y0 - OY);
                if (gx1 < tx0 || gx0 > tx0 + tw || gy1 < ty0 || gy0 > ty0 + th) continue;
                int px0 = (gx0 - tx0) * scale;
                int py0 = (gy0 - ty0) * scale;
                int px1 = (gx1 - tx0) * scale + scale - 1;
                int py1 = (gy1 - ty0) * scale + scale - 1;
                DrawRectOutlineRgba(rgb, pw, ph, px0, py0, px1, py1, 90, 124, 158, 175, width: borderW);
            }

            return rgb;
        }

        private static void DrawRoomFeaturesForTile(
            byte[] rgb, int pw, int ph,
            byte[] zoneGrid, int TW, int TH,
            int tx0, int ty0, int tw, int th, int scale,
            Dictionary<string, ExtractedRoom> rooms,
            Dictionary<string, (int x, int y)> worldPos,
            Dictionary<string, IntCrop> roomCrops,
            int OX, int OY)
        {
            foreach (var kv in worldPos)
            {
                string sc = kv.Key;
                var r = rooms[sc];
                int rx = kv.Value.x, ry = kv.Value.y;
                bool hasCrop = roomCrops.TryGetValue(sc, out var cr);
                float bxMin = hasCrop ? cr.X0 : 0;
                float byMin = hasCrop ? cr.Y0 : 0;
                float bxMax = hasCrop ? cr.X1 : r.TmW;
                float byMax = hasCrop ? cr.Y1 : r.TmH;

                // Quick tile overlap cull in 1x global coords
                float rGx0 = rx + bxMin - OX;
                float rGx1 = rx + bxMax - OX;
                float rGy0 = TH - (ry + byMax - OY);
                float rGy1 = TH - (ry + byMin - OY);
                if (rGx1 < tx0 - 2 || rGx0 > tx0 + tw + 2 || rGy1 < ty0 - 2 || rGy0 > ty0 + th + 2)
                    continue;

                bool TouchesAir(float x0, float y0, float x1, float y1)
                {
                    int ix0 = Math.Max(0, (int)Math.Floor(x0) - 1);
                    int ix1 = Math.Min(r.TmW, (int)Math.Ceiling(x1) + 1);
                    int iy0 = Math.Max(0, (int)Math.Floor(y0) - 1);
                    int iy1 = Math.Min(r.TmH, (int)Math.Ceiling(y1) + 1);
                    for (int y = iy0; y < iy1; y++)
                    {
                        int off = y * r.TmW;
                        for (int x = ix0; x < ix1; x++)
                            if (r.AirGrid[off + x] != 0) return true;
                    }
                    return false;
                }

                foreach (var box in r.Water)
                {
                    float cx0 = Clamp(box.X0, bxMin, bxMax), cy0 = Clamp(box.Y0, byMin, byMax);
                    float cx1 = Clamp(box.X1, bxMin, bxMax), cy1 = Clamp(box.Y1, byMin, byMax);
                    if (cx1 - cx0 < 0.5f || cy1 - cy0 < 0.2f || !TouchesAir(cx0, cy0, cx1, cy1)) continue;
                    int px0 = (int)Math.Floor((rx + cx0 - OX - tx0) * scale);
                    int py0 = (int)Math.Floor((TH - (ry + cy1 - OY) - ty0) * scale);
                    int px1 = (int)Math.Floor((rx + cx1 - OX - tx0) * scale);
                    int py1 = (int)Math.Floor((TH - (ry + cy0 - OY) - ty0) * scale);
                    FillRectRgba(rgb, pw, ph, px0, py0, px1, py1, 38, 162, 198, 115);
                    FillRectRgba(rgb, pw, ph, px0, py0, px1, py0 + Math.Max(0, scale - 2), 120, 232, 255, 215);
                }

                foreach (var box in r.Platforms)
                {
                    if (box.X1 - box.X0 > 80f || box.Y1 - box.Y0 > 80f) continue;
                    float cx0 = Clamp(box.X0, bxMin, bxMax), cy0 = Clamp(box.Y0, byMin, byMax);
                    float cx1 = Clamp(box.X1, bxMin, bxMax), cy1 = Clamp(box.Y1, byMin, byMax);
                    if (cx1 - cx0 < 0.4f || cy1 - cy0 < 0.15f) continue;
                    int px0 = Math.Max(0, (int)Math.Floor((rx + cx0 - OX - tx0) * scale));
                    int py0 = Math.Max(0, (int)Math.Floor((TH - (ry + cy1 - OY) - ty0) * scale));
                    int px1 = Math.Min(pw - 1, (int)Math.Floor((rx + cx1 - OX - tx0) * scale));
                    int py1 = Math.Min(ph - 1, (int)Math.Floor((TH - (ry + cy0 - OY) - ty0) * scale));
                    if (px0 > px1 || py0 > py1) continue;

                    // Soft, translucent, air-clipped platform rendering so platforms never look like solid white walls.
                    for (int py = py0; py <= py1; py++)
                    {
                        int gy = ty0 + py / scale;
                        if (gy < 0 || gy >= TH) continue;
                        int lyRoom = (TH - 1 - gy) + OY - ry;
                        if (lyRoom < 0 || lyRoom >= r.TmH) continue;
                        int roomRowOff = lyRoom * r.TmW;
                        int gRowOff = gy * TW;
                        int dstRowOff = py * pw;
                        bool isTopEdge = py == py0;
                        for (int px = px0; px <= px1; px++)
                        {
                            int gx = tx0 + px / scale;
                            if (gx < 0 || gx >= TW) continue;
                            if (zoneGrid[gRowOff + gx] == 0) continue;
                            int lxRoom = gx + OX - rx;
                            if (lxRoom < 0 || lxRoom >= r.TmW || r.AirGrid[roomRowOff + lxRoom] == 0) continue;
                            int dst = (dstRowOff + px) * 3;
                            if (isTopEdge)
                                BlendPixel(rgb, dst, 186, 178, 164, 120);
                            else
                                BlendPixel(rgb, dst, 142, 134, 122, 86);
                        }
                    }
                }

                foreach (var box in r.Hazards)
                {
                    float cx0 = Clamp(box.X0, bxMin, bxMax), cy0 = Clamp(box.Y0, byMin, byMax);
                    float cx1 = Clamp(box.X1, bxMin, bxMax), cy1 = Clamp(box.Y1, byMin, byMax);
                    if (cx1 - cx0 < 0.3f || cy1 - cy0 < 0.2f || !TouchesAir(cx0, cy0, cx1, cy1)) continue;
                    int px0 = (int)Math.Floor((rx + cx0 - OX - tx0) * scale);
                    int py0 = (int)Math.Floor((TH - (ry + cy1 - OY) - ty0) * scale);
                    int px1 = (int)Math.Floor((rx + cx1 - OX - tx0) * scale);
                    int py1 = (int)Math.Floor((TH - (ry + cy0 - OY) - ty0) * scale);
                    FillRectRgba(rgb, pw, ph, px0, py0, px1, py1, 224, 68, 68, 165);
                    if (scale >= 2 && py1 - py0 >= 1)
                        FillRectRgba(rgb, pw, ph, px0, py0, px1, py0, 255, 132, 118, 210);
                }
            }
        }

        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);

        private static void BlendPixel(byte[] rgb, int p, byte sr, byte sg, byte sb, byte sa)
        {
            int ia = 255 - sa;
            rgb[p] = (byte)((sr * sa + rgb[p] * ia + 127) / 255);
            rgb[p + 1] = (byte)((sg * sa + rgb[p + 1] * ia + 127) / 255);
            rgb[p + 2] = (byte)((sb * sa + rgb[p + 2] * ia + 127) / 255);
        }

        private static void FillRectRgba(byte[] rgb, int tw, int th, int x0, int y0, int x1, int y1, byte r, byte g, byte b, byte a)
        {
            if (x0 > x1) { int t = x0; x0 = x1; x1 = t; }
            if (y0 > y1) { int t = y0; y0 = y1; y1 = t; }
            int cx0 = Math.Max(0, x0), cy0 = Math.Max(0, y0);
            int cx1 = Math.Min(tw - 1, x1), cy1 = Math.Min(th - 1, y1);
            for (int y = cy0; y <= cy1; y++)
            {
                int rowOff = y * tw;
                for (int x = cx0; x <= cx1; x++)
                    BlendPixel(rgb, (rowOff + x) * 3, r, g, b, a);
            }
        }

        private static void DrawRectOutlineRgba(byte[] rgb, int tw, int th, int x0, int y0, int x1, int y1, byte r, byte g, byte b, byte a, int width)
        {
            if (x0 > x1) { int t = x0; x0 = x1; x1 = t; }
            if (y0 > y1) { int t = y0; y0 = y1; y1 = t; }
            int w = Math.Max(1, width);
            FillRectRgba(rgb, tw, th, x0, y0, x1, Math.Min(y1, y0 + w - 1), r, g, b, a);
            if (y1 - w + 1 > y0 + w - 1)
                FillRectRgba(rgb, tw, th, x0, Math.Max(y0, y1 - w + 1), x1, y1, r, g, b, a);
            int innerY0 = y0 + w;
            int innerY1 = y1 - w;
            if (innerY0 <= innerY1)
            {
                FillRectRgba(rgb, tw, th, x0, innerY0, Math.Min(x1, x0 + w - 1), innerY1, r, g, b, a);
                if (x1 - w + 1 > x0 + w - 1)
                    FillRectRgba(rgb, tw, th, Math.Max(x0, x1 - w + 1), innerY0, x1, innerY1, r, g, b, a);
            }
        }

    }
}
