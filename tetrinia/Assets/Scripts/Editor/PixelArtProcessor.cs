using System;
using System.Collections.Generic;

namespace Tetrinia.EditorTools
{
    /// <summary>색 한 점. 유니티의 Color32와 같지만, 유니티 없이도 시험할 수 있게 따로 둔다.</summary>
    public struct Rgba
    {
        public byte R, G, B, A;
        public Rgba(byte r, byte g, byte b, byte a) { R = r; G = g; B = b; A = a; }
        public static readonly Rgba Clear = new Rgba(0, 0, 0, 0);
    }

    /// <summary>정리한 그림을 캔버스 안 어디에 붙일지.</summary>
    public enum ArtAnchor { Bottom, Center, Top }

    /// <summary>Sprite: 한 장짜리 그림. RepeatX/RepeatY/RepeatXY: 가로/세로/양쪽으로 반복해 까는 타일.</summary>
    public enum ArtFit { Sprite, RepeatX, RepeatY, RepeatXY }

    /// <summary>그림 한 항목의 규격: 파일 이름, 목표 크기, 정렬, 반복 방식.</summary>
    public class ArtSpec
    {
        public string Id, Label;
        public int W, H;
        public ArtAnchor Anchor;
        public ArtFit Fit;
        public bool Opaque;        // 빈틈 없이 꽉 찬 타일 (배경을 지우지 않는다)
        public bool PivotBottom;   // 피벗: 바닥 가운데 (아니면 가운데)

        public ArtSpec(string id, string label, int w, int h, ArtAnchor anchor, ArtFit fit, bool opaque, bool pivotBottom)
        {
            Id = id; Label = label; W = w; H = h; Anchor = anchor; Fit = fit; Opaque = opaque; PivotBottom = pivotBottom;
        }
    }

    /// <summary>정리 결과와 보고용 정보.</summary>
    public class ArtResult
    {
        public int SrcW, SrcH;
        public float BlockX, BlockY;          // 추정한 덩어리 크기 (0 = 못 찾음)
        public int ContentW, ContentH;        // 줄인 뒤 내용의 크기
        public int OutW, OutH;                // 최종 캔버스 크기
        public int Colors;
        public float Uniformity;              // 줄일 때 한 칸 안의 점들이 그 칸의 색과 같았던 비율 (도트답게 그려졌는지)
        public Rgba[] Pixels;                 // OutW × OutH, 아래 줄부터 (유니티와 같은 순서)
        public readonly List<string> Problems = new List<string>();   // 하나라도 있으면 "다시 뽑기 필요"
        public readonly List<string> Notes = new List<string>();
        public bool NeedsRedo { get { return Problems.Count > 0; } }
    }

    /// <summary>
    /// ChatGPT가 그린 "가짜 도트"를 진짜 도트로 정리한다.
    /// 1) 그려진 배경(체크무늬·단색)을 지우고  2) 큰 사각형 덩어리의 크기를 추정해 가장 가까운 이웃 방식으로 줄이고
    /// 3) 32색 이하로 줄이고  4) 내용에 맞게 자른 뒤 목표 캔버스에 맞춘다.
    /// 유니티에 의존하지 않는 순수 C#이다. 픽셀 배열은 아래 줄부터(y=0이 바닥) 담는다.
    /// </summary>
    public static class PixelArtProcessor
    {
        public const int MaxColors = 32;
        const int BgTolerance = 36;          // 배경색과 이만큼 가까우면 배경으로 본다 (RGB 거리)
        const int EdgeThreshold = 28;        // 이웃한 두 점의 색이 이만큼 다르면 덩어리 경계로 센다
        const float MinGridCoverage = 0.75f; // 경계의 이 비율 이상이 격자선 근처에 모여야 격자로 인정
        const float MinGridLift = 0.65f;     // 우연히 걸리는 몫을 뺀 뒤에도 이만큼은 모여야 한다
        const float MaxShrink = 1.45f;       // 그려진 덩어리를 캔버스에 맞추려고 이보다 더 줄여야 하면 디테일이 뭉개진다
        const int MergeDistance = 12;        // 이보다 가까운 색은 같은 색으로 합친다
        const int SeamDistance = 40;         // 반복 타일의 이음매에서 이보다 다르면 맞춘다

        /// <param name="palette">모든 그림이 같이 쓰는 팔레트 (ArtRef/palette.png). 주면 모든 색을 이 중 가장 가까운 색으로 바꾼다.</param>
        public static ArtResult Process(Rgba[] src, int w, int h, ArtSpec spec, Rgba[] palette = null)
        {
            var res = new ArtResult();
            res.SrcW = w; res.SrcH = h;

            // ───── 1. 배경 지우기 ─────
            bool bgFound;
            bool[] fg = Foreground(src, w, h, spec, res, out bgFound);

            int x0, y0, x1, y1;
            if (!Bounds(fg, w, h, out x0, out y0, out x1, out y1))
            {
                res.Problems.Add("내용이 없음 (전부 배경으로 지워짐)");
                return Finish(res, spec, new Rgba[0], 0, 0);
            }
            int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
            if (bgFound && !spec.Opaque && bw >= w * 0.97f && bh >= h * 0.97f)
                res.Problems.Add("배경이 남은 것 같음 (내용이 그림 전체를 덮음)");

            // ───── 2. 가짜 픽셀 격자 찾기 ─────
            float[] px = Profile(src, fg, w, h, x0, y0, x1, y1, true);
            float[] py = Profile(src, fg, w, h, x0, y0, x1, y1, false);
            float phX, phY, ratioX, ratioY;
            float sx = EstimatePeriod(px, out phX, out ratioX);
            float sy = EstimatePeriod(py, out phY, out ratioY);
            bool okX = ratioX >= MinGridLift, okY = ratioY >= MinGridLift;

            int[] cutsX, cutsY;
            if (bw <= spec.W && bh <= spec.H)
            {
                // 내용이 이미 캔버스 안에 들어간다: 실제 크기로 그린 도트다
                cutsX = UniformCuts(bw, 1f); cutsY = UniformCuts(bh, 1f);
                res.BlockX = res.BlockY = 1f;
                res.Notes.Add("원본이 이미 실제 크기");
            }
            else if (okX || okY)
            {
                if (!okX) { sx = sy; phX = BestPhase(px, sx); }
                if (!okY) { sy = sx; phY = BestPhase(py, sy); }
                if (Math.Abs(sx - sy) > 0.08f * Math.Max(sx, sy))
                {
                    // ChatGPT의 도트 덩어리는 정사각형이다. 두 방향이 다르게 나오면 양쪽에 함께 더 잘 맞는 쪽을 쓴다
                    float cx = PairScore(px, py, sx), cy = PairScore(px, py, sy);
                    float s = cx >= cy ? sx : sy;
                    if (Math.Max(cx, cy) >= MinGridCoverage) { sx = sy = s; phX = BestPhase(px, s); phY = BestPhase(py, s); }
                    else res.Notes.Add("가로·세로 덩어리 크기가 다름");
                }
                cutsX = SnapCuts(Smooth(px), sx, phX);
                cutsY = SnapCuts(Smooth(py), sy, phY);
                res.BlockX = sx; res.BlockY = sy;
            }
            else
            {
                // 하나의 고른 격자가 없다 (ChatGPT가 칸 크기를 들쭉날쭉하게 그린 경우). 같은 색이 이어지는 길이로
                // 덩어리 크기를 어림하고, 그 크기와 캔버스에 맞는 크기 중 큰 쪽으로 고르게 나눈다.
                float gradient;
                float block = RunBlockSize(src, fg, w, h, x0, y0, x1, y1, out gradient);
                if (block < 3f) res.Problems.Add("도트 덩어리를 찾지 못함 (도트 그림이 아닌 것 같음)");
                else if (gradient > 0.3f) res.Problems.Add("색이 부드럽게 번져 있음 (도트 그림이 아닌 것 같음)");
                float s = Math.Max(Math.Max(block, 1f), FitCell(bw, bh, spec));
                cutsX = UniformCuts(bw, s); cutsY = UniformCuts(bh, s);
                res.BlockX = res.BlockY = block;
                res.Notes.Add("격자가 고르지 않아 약 " + s.ToString("0") + "px씩 고르게 나눔");
                CheckShrink(res, s, block);
            }

            // 격자를 찾았지만 내용이 캔버스보다 크면, 줄인 그림을 또 줄이지 않고 원본에서 캔버스에 맞는 칸으로 다시 나눈다
            if (cutsX.Length - 1 > MaxAlong(spec, true) || cutsY.Length - 1 > MaxAlong(spec, false))
            {
                float grid = Math.Max(res.BlockX, res.BlockY);
                float s = Math.Max(grid, FitCell(bw, bh, spec));
                cutsX = UniformCuts(bw, s); cutsY = UniformCuts(bh, s);
                res.Notes.Add("캔버스에 맞춰 약 " + s.ToString("0") + "px씩 다시 나눔");
                CheckShrink(res, s, grid);
            }

            int sw = cutsX.Length - 1, sh = cutsY.Length - 1;
            Rgba[] small = Downsample(src, fg, w, x0, y0, cutsX, cutsY, spec.Opaque, out res.Uniformity);

            // ───── 3. 색 줄이기 ─────
            Quantize(small);
            if (palette != null && palette.Length > 0)
            {
                MapToPalette(small, palette);
                res.Notes.Add("공용 팔레트 " + palette.Length + "색으로 맞춤");
            }

            // ───── 4. 여백 정리 ─────
            int cx0 = 0, cy0 = 0, cx1 = sw - 1, cy1 = sh - 1;
            if (!spec.Opaque)
            {
                var alpha = new bool[small.Length];
                for (int i = 0; i < small.Length; i++) alpha[i] = small[i].A > 0;
                if (!Bounds(alpha, sw, sh, out cx0, out cy0, out cx1, out cy1))
                {
                    res.Problems.Add("내용이 없음 (줄였더니 남은 점이 없음)");
                    return Finish(res, spec, new Rgba[0], 0, 0);
                }
            }
            int cw = cx1 - cx0 + 1, ch = cy1 - cy0 + 1;
            var content = Crop(small, sw, cx0, cy0, cw, ch);
            res.ContentW = cw; res.ContentH = ch;

            Rgba[] canvas = Fit(content, cw, ch, spec, res);
            return Finish(res, spec, canvas, spec.W, spec.H);
        }

        /// <summary>캔버스에 들어가게 하는 한 칸의 크기 (반복하는 방향은 따지지 않는다).</summary>
        static float FitCell(int bw, int bh, ArtSpec spec)
        {
            float fx = (float)bw / spec.W, fy = (float)bh / spec.H;
            switch (spec.Fit)
            {
                case ArtFit.RepeatX: return fy;
                case ArtFit.RepeatY: return fx;
                case ArtFit.RepeatXY: return 0f;
                default: return Math.Max(fx, fy);
            }
        }

        /// <summary>그 방향으로 들어갈 수 있는 최대 칸 수 (반복하는 방향은 제한 없음).</summary>
        static int MaxAlong(ArtSpec spec, bool alongX)
        {
            bool repeat = alongX ? spec.Fit == ArtFit.RepeatX || spec.Fit == ArtFit.RepeatXY
                                 : spec.Fit == ArtFit.RepeatY || spec.Fit == ArtFit.RepeatXY;
            return repeat ? int.MaxValue : alongX ? spec.W : spec.H;
        }

        static void CheckShrink(ArtResult res, float cell, float block)
        {
            if (block < 1f) return;
            float k = cell / block;
            if (k > MaxShrink) res.Problems.Add("목표보다 약 " + k.ToString("0.0") + "배 잘게 그려짐 (디테일이 뭉개짐)");
        }

        /// <summary>
        /// 같은 색이 이어지는 길이(3점 이상)의 아래쪽 4분위값으로 덩어리 크기를 어림한다. 격자가 들쭉날쭉해도 쓸 수 있다.
        /// (넓게 칠한 면은 긴 줄을 만들므로 중앙값이 아니라 짧은 쪽을 본다.)
        /// gradient: 이웃끼리는 비슷한데 처음과 끝의 색이 크게 다른 줄(그라데이션)의 비율. 도트 그림이면 거의 없다.
        /// </summary>
        static float RunBlockSize(Rgba[] src, bool[] fg, int w, int h, int x0, int y0, int x1, int y1, out float gradient)
        {
            var runs = new List<int>();
            int gradients = 0, grad2 = 4 * EdgeThreshold * EdgeThreshold;
            int thr2 = EdgeThreshold * EdgeThreshold;
            int stepY = Math.Max(1, (y1 - y0 + 1) / 150), stepX = Math.Max(1, (x1 - x0 + 1) / 150);
            for (int pass = 0; pass < 2; pass++)
            {
                bool alongX = pass == 0;
                int a0 = alongX ? y0 : x0, a1 = alongX ? y1 : x1, b0 = alongX ? x0 : y0, b1 = alongX ? x1 : y1;
                for (int a = a0; a <= a1; a += alongX ? stepY : stepX)
                {
                    int start = -1;
                    for (int b = b0; b <= b1 + 1; b++)
                    {
                        int i = b <= b1 ? Index(a, b, w, alongX) : -1;
                        bool on = i >= 0 && fg[i];
                        bool cont = on && start >= 0 && Dist2(src[i], src[Index(a, b - 1, w, alongX)]) <= thr2;
                        if (cont) continue;
                        if (start >= 0 && b - start >= 3)
                        {
                            runs.Add(b - start);
                            if (Dist2(src[Index(a, start, w, alongX)], src[Index(a, b - 1, w, alongX)]) > grad2) gradients++;
                        }
                        start = on ? b : -1;
                    }
                }
            }
            gradient = runs.Count > 0 ? (float)gradients / runs.Count : 0f;
            if (runs.Count == 0) return 0f;
            runs.Sort();
            return runs[runs.Count / 4];
        }

        static ArtResult Finish(ArtResult res, ArtSpec spec, Rgba[] canvas, int cw, int ch)
        {
            if (canvas.Length == 0) { canvas = new Rgba[spec.W * spec.H]; }
            res.Pixels = canvas;
            res.OutW = spec.W; res.OutH = spec.H;
            var set = new HashSet<int>();
            for (int i = 0; i < canvas.Length; i++)
            {
                if (canvas[i].A < 128) { canvas[i] = Rgba.Clear; continue; }
                canvas[i].A = 255;
                set.Add(canvas[i].R << 16 | canvas[i].G << 8 | canvas[i].B);
            }
            res.Colors = set.Count;
            return res;
        }

        // ───────── 1. 배경 ─────────

        static int Dist2(Rgba a, Rgba b)
        {
            int dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
            return dr * dr + dg * dg + db * db;
        }

        static int NearestDist2(Rgba c, List<Rgba> colors)
        {
            int best = int.MaxValue;
            for (int i = 0; i < colors.Count; i++) { int d = Dist2(c, colors[i]); if (d < best) best = d; }
            return best;
        }

        static bool[] Foreground(Rgba[] src, int w, int h, ArtSpec spec, ArtResult res, out bool bgFound)
        {
            var fg = new bool[w * h];
            bgFound = false;

            // 이미 캔버스 크기 안에 드는 작은 그림은 손으로 찍은 실제 도트다: 배경을 추측해 지우지 않는다
            if (w <= spec.W && h <= spec.H)
            {
                for (int i = 0; i < src.Length; i++) fg[i] = src[i].A >= 128;
                bgFound = true;
                return fg;
            }

            // 진짜 투명이 있는 그림이면 알파만 본다 (반투명 테두리는 버린다)
            int transparent = 0;
            for (int i = 0; i < src.Length; i++) if (src[i].A < 250) transparent++;
            if (transparent > src.Length * 0.02f)
            {
                for (int i = 0; i < src.Length; i++) fg[i] = src[i].A >= 128;
                bgFound = true;
                return fg;
            }

            List<Rgba> bgColors;
            float coverage = BorderColors(src, w, h, out bgColors);
            if (coverage < 0.75f || bgColors.Count == 0)
            {
                for (int i = 0; i < fg.Length; i++) fg[i] = true;
                if (spec.Fit == ArtFit.Sprite) res.Problems.Add("배경을 찾지 못함 (테두리 색이 고르지 않음)");
                else res.Notes.Add("배경 없이 꽉 찬 그림으로 처리");
                return fg;
            }

            bool[] bg = Flood(src, w, h, bgColors);
            for (int i = 0; i < fg.Length; i++) fg[i] = !bg[i];

            if (spec.Opaque)
            {
                // 꽉 찬 타일: 배경 위에 네모난 타일이 놓여 있으면 그 네모만 쓰고, 아니면 그림 전체를 쓴다
                int x0, y0, x1, y1;
                bool any = Bounds(fg, w, h, out x0, out y0, out x1, out y1);
                int area = any ? (x1 - x0 + 1) * (y1 - y0 + 1) : 0, count = 0;
                if (any)
                    for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) if (fg[y * w + x]) count++;
                bool tileOnBack = any && area >= w * h * 0.05f && count >= area * 0.9f && area < w * h * 0.97f;
                for (int i = 0; i < fg.Length; i++) fg[i] = !tileOnBack;
                if (tileOnBack)
                {
                    for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) fg[y * w + x] = true;
                    bgFound = true;
                }
                return fg;
            }

            bgFound = true;
            if (bgColors.Count >= 2) RemoveCheckerPockets(src, fg, w, h, bgColors);
            PeelFringe(src, fg, w, h, bgColors, 2);
            return fg;
        }

        /// <summary>그림 테두리에 가장 많은 색(최대 3개)을 배경색으로 본다. 돌려주는 값은 그 색들이 테두리를 덮는 비율.</summary>
        static float BorderColors(Rgba[] src, int w, int h, out List<Rgba> colors)
        {
            colors = new List<Rgba>();
            int t = Math.Max(2, Math.Min(w, h) / 64);
            var count = new Dictionary<int, int>();
            var sum = new Dictionary<int, long[]>();
            int total = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (x >= t && x < w - t && y >= t && y < h - t) continue;
                    var c = src[y * w + x];
                    int key = (c.R >> 4) << 8 | (c.G >> 4) << 4 | (c.B >> 4);
                    int n; count.TryGetValue(key, out n); count[key] = n + 1;
                    long[] s; if (!sum.TryGetValue(key, out s)) { s = new long[3]; sum[key] = s; }
                    s[0] += c.R; s[1] += c.G; s[2] += c.B;
                    total++;
                }
            if (total == 0) return 0f;

            var keys = new List<int>(count.Keys);
            keys.Sort((a, b) => count[b].CompareTo(count[a]));
            // 큰 묶음부터 모으되, 거의 같은 색(묶음 경계에 걸친 색)은 하나로 합친다
            var weights = new List<int>();
            int covered = 0;
            for (int k = 0; k < keys.Count && k < 8; k++)
            {
                int n = count[keys[k]];
                if (n < total * 0.02f) break;
                var s = sum[keys[k]];
                var mean = new Rgba((byte)(s[0] / n), (byte)(s[1] / n), (byte)(s[2] / n), 255);
                int merged = -1;
                for (int j = 0; j < colors.Count; j++) if (Dist2(colors[j], mean) <= 24 * 24) { merged = j; break; }
                if (merged < 0)
                {
                    if (colors.Count >= 3) continue;
                    colors.Add(mean); weights.Add(n);
                }
                else weights[merged] += n;
                covered += n;
            }
            return (float)covered / total;
        }

        static bool[] Flood(Rgba[] src, int w, int h, List<Rgba> bgColors)
        {
            int tol2 = BgTolerance * BgTolerance;
            var bg = new bool[w * h];
            var queue = new int[w * h];
            int head = 0, tail = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (x != 0 && x != w - 1 && y != 0 && y != h - 1) continue;
                    int i = y * w + x;
                    if (!bg[i] && NearestDist2(src[i], bgColors) <= tol2) { bg[i] = true; queue[tail++] = i; }
                }
            while (head < tail)
            {
                int i = queue[head++];
                int x = i % w, y = i / w;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int j = ny * w + nx;
                    if (bg[j] || NearestDist2(src[j], bgColors) > tol2) continue;
                    bg[j] = true; queue[tail++] = j;
                }
            }
            return bg;
        }

        /// <summary>내용에 둘러싸여 바깥과 이어지지 않은 체크무늬 구멍(팔과 몸 사이 등)도 지운다.</summary>
        static void RemoveCheckerPockets(Rgba[] src, bool[] fg, int w, int h, List<Rgba> bgColors)
        {
            int tol2 = BgTolerance * BgTolerance;
            int minArea = Math.Max(64, w * h / 2000);
            var seen = new bool[w * h];
            var stack = new List<int>();
            var members = new List<int>();
            var perColor = new int[bgColors.Count];
            for (int start = 0; start < fg.Length; start++)
            {
                if (seen[start] || !fg[start] || NearestDist2(src[start], bgColors) > tol2) continue;
                stack.Clear(); members.Clear();
                Array.Clear(perColor, 0, perColor.Length);
                stack.Add(start); seen[start] = true;
                while (stack.Count > 0)
                {
                    int i = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1);
                    members.Add(i);
                    int best = 0, bestD = int.MaxValue;
                    for (int c = 0; c < bgColors.Count; c++) { int d = Dist2(src[i], bgColors[c]); if (d < bestD) { bestD = d; best = c; } }
                    perColor[best]++;
                    int x = i % w, y = i / w;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int j = ny * w + nx;
                        if (seen[j] || !fg[j] || NearestDist2(src[j], bgColors) > tol2) continue;
                        seen[j] = true; stack.Add(j);
                    }
                }
                if (members.Count < minArea) continue;
                int kinds = 0;
                for (int c = 0; c < perColor.Length; c++) if (perColor[c] >= members.Count * 0.15f) kinds++;
                if (kinds < 2) continue;   // 체크무늬가 아니라 그림 속의 밝은 면이다
                foreach (int i in members) fg[i] = false;
            }
        }

        /// <summary>배경과 맞닿은 테두리 중 배경색에 가까운 반투명 띠를 벗겨 낸다.</summary>
        static void PeelFringe(Rgba[] src, bool[] fg, int w, int h, List<Rgba> bgColors, int passes)
        {
            int limit = (int)(BgTolerance * 1.8f); limit *= limit;
            var remove = new List<int>();
            for (int p = 0; p < passes; p++)
            {
                remove.Clear();
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        if (!fg[i]) continue;
                        bool edge = (x > 0 && !fg[i - 1]) || (x < w - 1 && !fg[i + 1]) || (y > 0 && !fg[i - w]) || (y < h - 1 && !fg[i + w])
                                    || x == 0 || y == 0 || x == w - 1 || y == h - 1;
                        if (edge && NearestDist2(src[i], bgColors) <= limit) remove.Add(i);
                    }
                if (remove.Count == 0) break;
                foreach (int i in remove) fg[i] = false;
            }
        }

        static bool Bounds(bool[] mask, int w, int h, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = w; y0 = h; x1 = -1; y1 = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (mask[y * w + x])
                    {
                        if (x < x0) x0 = x; if (x > x1) x1 = x;
                        if (y < y0) y0 = y; if (y > y1) y1 = y;
                    }
            return x1 >= 0;
        }

        // ───────── 2. 격자 ─────────

        /// <summary>
        /// 경계 분포. 값 i는 (내용 상자 기준) i-1번째와 i번째 점 사이의 경계가 몇 줄에서 나타나는지이다.
        /// 길이는 상자 폭 + 1이고, 처음과 끝은 상자 바깥(배경)과의 경계다.
        /// </summary>
        static float[] Profile(Rgba[] src, bool[] fg, int w, int h, int x0, int y0, int x1, int y1, bool alongX)
        {
            int len = (alongX ? x1 - x0 : y1 - y0) + 2;
            int across0 = alongX ? y0 : x0, across1 = alongX ? y1 : x1;
            int start = alongX ? x0 : y0, size = alongX ? w : h;
            var p = new float[len];
            int thr2 = EdgeThreshold * EdgeThreshold;
            for (int c = across0; c <= across1; c++)
            {
                for (int i = 0; i < len; i++)
                {
                    int a = start + i - 1, b = start + i;
                    bool fa = a >= 0 && a < size && fg[Index(c, a, w, alongX)];
                    bool fb = b >= 0 && b < size && fg[Index(c, b, w, alongX)];
                    if (fa != fb) { p[i]++; continue; }
                    if (!fa) continue;
                    int d = StepDist2(src, fg, w, size, c, a, alongX);
                    if (d > thr2) { p[i]++; continue; }
                    // 흐리게 번진 경계는 한 칸씩 보면 색 차이가 작게 쪼개진다. 세 칸 너머와 비교해 크게 다르면
                    // 변화가 가장 가파른 한 자리에만 경계를 센다.
                    if (a - 1 < 0 || b + 1 >= size) continue;
                    int ja = Index(c, a - 1, w, alongX), jb = Index(c, b + 1, w, alongX);
                    if (!fg[ja] || !fg[jb] || Dist2(src[ja], src[jb]) <= thr2) continue;
                    if (d >= StepDist2(src, fg, w, size, c, a - 1, alongX) && d > StepDist2(src, fg, w, size, c, a + 1, alongX)) p[i]++;
                }
            }
            return p;
        }

        static int Index(int across, int along, int w, bool alongX) { return alongX ? across * w + along : along * w + across; }

        /// <summary>along 자리와 그다음 자리 사이의 색 차이 (둘 다 내용일 때만, 아니면 0).</summary>
        static int StepDist2(Rgba[] src, bool[] fg, int w, int size, int across, int along, bool alongX)
        {
            if (along < 0 || along + 1 >= size) return 0;
            int i = Index(across, along, w, alongX), j = Index(across, along + 1, w, alongX);
            if (!fg[i] || !fg[j]) return 0;
            return Dist2(src[i], src[j]);
        }

        static float[] Smooth(float[] p)
        {
            var s = new float[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                float l = i > 0 ? p[i - 1] : 0f, r = i < p.Length - 1 ? p[i + 1] : 0f;
                s[i] = (l + 2f * p[i] + r) / 4f;
            }
            return s;
        }

        /// <summary>
        /// 경계가 일정한 간격으로 몰려 있는 주기(덩어리 크기)를 찾는다.
        /// 후보 간격마다 "격자선 근처(간격의 ±12%)에 모인 경계의 비율"을 잰다. 진짜 덩어리 크기와 그 약수(1/2, 1/3…)는
        /// 이 비율이 높고, 두 배 간격은 절반으로 떨어진다. 그래서 비율이 충분히 높은 것 중 가장 큰 간격을 고른 뒤,
        /// 그 근처에서 더 좁은 창으로 간격과 시작 위치를 다듬는다. ratio는 고른 간격의 비율(0~1)이다.
        /// </summary>
        static float EstimatePeriod(float[] p, out float phase, out float ratio)
        {
            int len = p.Length;
            phase = 0f; ratio = 0f;
            var prefix = Prefix(p);
            if (prefix[len] <= 0 || len < 7) return 1f;

            float maxS = Math.Min(256f, (len - 1) / 3f);
            float found = 0f;
            for (float s = 2f; s <= maxS; s += Math.Max(0.05f, s * 0.004f))
            {
                float ph;
                // 6px 미만의 간격은 창 없이 본다: 작은 간격에서 창이 넓으면 엉뚱한 간격도 통과한다
                int win = s < 6f ? 0 : Math.Max(1, (int)(s * 0.12f));
                float f = Coverage(prefix, s, win, out ph);
                // 창이 간격의 큰 몫을 덮으면 아무렇게나 흩어진 경계도 많이 걸린다. 우연히 걸리는 몫(base)을 빼고 본다
                float chance = Math.Min(0.95f, (2f * win + 1f) / s);
                float lift = (f - chance) / (1f - chance);
                if (lift >= MinGridLift && !IsMultiple(prefix, s, ph, win)) { found = s; ratio = lift; }
            }
            if (found <= 0f) return 1f;

            float best = found, bestF = -1f;
            for (float s = found * 0.92f; s <= Math.Min(maxS, found * 1.05f); s += Math.Max(0.02f, s * 0.002f))
            {
                float ph;
                float f = Coverage(prefix, s, Math.Max(1, (int)Math.Round(s * 0.06f)), out ph);
                if (f > bestF) { bestF = f; best = s; phase = ph; }
            }
            return best;
        }

        /// <summary>
        /// 누적 합. 처음과 끝 3점(내용 상자의 경계와 그 옆의 번진 테두리)은 언제나 경계라서 주기를 가리므로 빼고 센다.
        /// </summary>
        static double[] Prefix(float[] p)
        {
            var prefix = new double[p.Length + 1];
            for (int i = 0; i < p.Length; i++) prefix[i + 1] = prefix[i] + (i < 3 || i > p.Length - 4 ? 0f : p[i]);
            return prefix;
        }

        /// <summary>간격 s의 격자선 ±win 안에 들어오는 경계의 비율. 가장 잘 맞는 시작 위치도 돌려준다.</summary>
        static float Coverage(double[] prefix, float s, int win, out float bestPhase)
        {
            int len = prefix.Length - 1;
            double total = prefix[len];
            float best = 0f; bestPhase = 0f;
            float step = Math.Max(0.25f, s / 80f);
            for (float ph = 0f; ph < s; ph += step)
            {
                float f = (float)(LineMass(prefix, s, ph, win) / total);
                if (f > best) { best = f; bestPhase = ph; }
            }
            return best;
        }

        /// <summary>
        /// 간격 s가 진짜 덩어리의 2배·3배(또는 그 배수)인지 본다. 그렇다면 격자선 사이(1/2, 1/3… 지점)에도 경계가 몰려 있다.
        /// 진짜 덩어리 크기라면 덩어리 한가운데라서 그 자리에는 경계가 거의 없다.
        /// </summary>
        static bool IsMultiple(double[] prefix, float s, float phase, int win)
        {
            int len = prefix.Length - 1;
            double main = LineMass(prefix, s, phase, win);
            if (main <= 0) return false;
            for (int k = 2; k <= 3; k++)
            {
                if (s / k < 2f * win + 2f) break;
                for (int j = 1; j < k; j++)
                    if (LineMass(prefix, s, phase + s * j / k, win) > main * 0.15) return true;
            }
            return false;
        }

        static double LineMass(double[] prefix, float s, float phase, int win)
        {
            int len = prefix.Length - 1;
            double sum = 0;
            for (float pos = phase; pos - win < len; pos += s)
            {
                int c = (int)Math.Round(pos);
                int a = Math.Max(0, c - win), b = Math.Min(len - 1, c + win);
                if (b >= a) sum += prefix[b + 1] - prefix[a];
            }
            return sum;
        }

        /// <summary>같은 간격 s를 가로와 세로에 함께 썼을 때 격자선 근처에 모이는 경계의 비율 (두 방향을 합쳐서).</summary>
        static float PairScore(float[] px, float[] py, float s)
        {
            var ax = Prefix(px); var ay = Prefix(py);
            float ph;
            int win = Math.Max(1, (int)Math.Round(s * 0.12f));
            double tx = ax[ax.Length - 1], ty = ay[ay.Length - 1];
            if (tx + ty <= 0) return 0f;
            double fx = Coverage(ax, s, win, out ph), fy = Coverage(ay, s, win, out ph);
            return (float)((fx * tx + fy * ty) / (tx + ty));
        }

        static float BestPhase(float[] p, float s)
        {
            float ph;
            Coverage(Prefix(p), s, Math.Max(1, (int)Math.Round(s * 0.06f)), out ph);
            return ph;
        }

        /// <summary>
        /// 격자선을 한 줄씩 놓되, 예상 위치 근처의 실제 경계로 끌어당긴다.
        /// ChatGPT의 덩어리는 크기가 조금씩 들쭉날쭉해서 같은 간격으로만 자르면 끝으로 갈수록 어긋나기 때문이다.
        /// </summary>
        static int[] SnapCuts(float[] p, float s, float phase)
        {
            int len = p.Length, last = len - 1;
            double mean = 0; for (int i = 0; i < len; i++) mean += p[i];
            mean /= Math.Max(1, len);
            int win = Math.Max(1, (int)Math.Round(s * 0.25f));

            var cuts = new List<int>();
            // 앞쪽으로: phase에서 시작해 뒤로도 한 칸씩
            float pred = phase;
            while (pred - s > -s * 0.5f) pred -= s;
            while (pred <= last + s * 0.5f)
            {
                int c = (int)Math.Round(pred);
                int best = c; float bestV = -1f;
                for (int k = c - win; k <= c + win; k++)
                {
                    if (k < 0 || k > last) continue;
                    if (p[k] > bestV) { bestV = p[k]; best = k; }
                }
                if (bestV < mean) best = Math.Max(0, Math.Min(last, c));
                if (cuts.Count == 0 || best > cuts[cuts.Count - 1]) cuts.Add(best);
                pred = (bestV < mean ? pred : best) + s;
            }

            // 처음과 끝은 상자의 경계에 맞춘다
            if (cuts.Count == 0 || cuts[0] > s * 0.3f) cuts.Insert(0, 0); else cuts[0] = 0;
            if (cuts[cuts.Count - 1] < last - s * 0.3f) cuts.Add(last); else cuts[cuts.Count - 1] = last;
            for (int i = cuts.Count - 1; i > 0; i--) if (cuts[i] <= cuts[i - 1]) cuts.RemoveAt(i);
            if (cuts.Count < 2) return new[] { 0, last };
            return cuts.ToArray();
        }

        static int[] UniformCuts(int len, float s)
        {
            int n = Math.Max(1, (int)Math.Round(len / s));
            var cuts = new int[n + 1];
            for (int i = 0; i <= n; i++) cuts[i] = (int)Math.Round((double)i * len / n);
            return cuts;
        }

        /// <summary>덩어리 하나를 점 하나로. 가운데 부분에서 가장 많이 나온 색을 쓰고, 절반 넘게 배경이면 투명으로 둔다.</summary>
        static Rgba[] Downsample(Rgba[] src, bool[] fg, int w, int x0, int y0, int[] cx, int[] cy, bool opaque, out float uniformity)
        {
            int sw = cx.Length - 1, sh = cy.Length - 1;
            long same = 0, seen = 0;
            var outPx = new Rgba[sw * sh];
            var counts = new Dictionary<int, int>();
            for (int j = 0; j < sh; j++)
                for (int i = 0; i < sw; i++)
                {
                    int ax = x0 + cx[i], bx = x0 + cx[i + 1], ay = y0 + cy[j], by = y0 + cy[j + 1];
                    int mx = (bx - ax) / 5, my = (by - ay) / 5;   // 가장자리 20%는 번진 경계라 보지 않는다
                    int ix0 = ax + mx, ix1 = Math.Max(ix0 + 1, bx - mx), iy0 = ay + my, iy1 = Math.Max(iy0 + 1, by - my);
                    counts.Clear();
                    int total = 0, inside = 0, bestKey = -1, bestN = 0;
                    for (int y = iy0; y < iy1; y++)
                        for (int x = ix0; x < ix1; x++)
                        {
                            int k = y * w + x;
                            if (k < 0 || k >= src.Length || x >= w) continue;
                            total++;
                            if (!fg[k]) continue;
                            inside++;
                            var c = src[k];
                            int key = (c.R >> 3) << 10 | (c.G >> 3) << 5 | (c.B >> 3);
                            int n; counts.TryGetValue(key, out n); n++; counts[key] = n;
                            if (n > bestN) { bestN = n; bestKey = key; }
                        }
                    if (total == 0 || inside * 2 <= total && !opaque || bestKey < 0) { outPx[j * sw + i] = Rgba.Clear; continue; }
                    long r = 0, g = 0, b = 0; int m = 0;
                    for (int y = iy0; y < iy1; y++)
                        for (int x = ix0; x < ix1; x++)
                        {
                            int k = y * w + x;
                            if (k < 0 || k >= src.Length || x >= w || !fg[k]) continue;
                            var c = src[k];
                            if (((c.R >> 3) << 10 | (c.G >> 3) << 5 | (c.B >> 3)) != bestKey) continue;
                            r += c.R; g += c.G; b += c.B; m++;
                        }
                    var chosen = new Rgba((byte)(r / m), (byte)(g / m), (byte)(b / m), 255);
                    outPx[j * sw + i] = chosen;
                    for (int y = iy0; y < iy1; y++)
                        for (int x = ix0; x < ix1; x++)
                        {
                            int k = y * w + x;
                            if (k < 0 || k >= src.Length || x >= w || !fg[k]) continue;
                            seen++;
                            if (Dist2(src[k], chosen) <= 30 * 30) same++;
                        }
                }
            uniformity = seen > 0 ? (float)same / seen : 0f;
            return outPx;
        }

        // ───────── 3. 색 줄이기 ─────────

        /// <summary>거의 같은 색을 합친 뒤, 그래도 32색이 넘으면 중앙 분할로 32색까지 줄인다.</summary>
        // ───────── 공용 팔레트 ─────────

        /// <summary>
        /// 모든 색을 팔레트에서 가장 가까운 색으로 바꾼다. 거리는 사람 눈에 가까운 CIELAB 공간에서 잰다
        /// (RGB 거리로 재면 어두운 색끼리, 파란 계열끼리의 차이를 잘못 본다).
        /// </summary>
        public static void MapToPalette(Rgba[] px, Rgba[] palette)
        {
            var lab = new float[palette.Length * 3];
            for (int i = 0; i < palette.Length; i++) ToLab(palette[i], lab, i * 3);
            var cache = new Dictionary<int, Rgba>();
            var tmp = new float[3];
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].A == 0) continue;
                int key = px[i].R << 16 | px[i].G << 8 | px[i].B;
                Rgba hit;
                if (!cache.TryGetValue(key, out hit))
                {
                    ToLab(px[i], tmp, 0);
                    float best = float.MaxValue; int bi = 0;
                    for (int k = 0; k < palette.Length; k++)
                    {
                        float dl = tmp[0] - lab[k * 3], da = tmp[1] - lab[k * 3 + 1], db = tmp[2] - lab[k * 3 + 2];
                        float d = dl * dl + da * da + db * db;
                        if (d < best) { best = d; bi = k; }
                    }
                    hit = palette[bi];
                    cache[key] = hit;
                }
                px[i] = new Rgba(hit.R, hit.G, hit.B, px[i].A);
            }
        }

        static void ToLab(Rgba c, float[] o, int at)
        {
            float r = Lin(c.R), g = Lin(c.G), b = Lin(c.B);
            float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
            float fx = F(x), fy = F(y), fz = F(z);
            o[at] = 116f * fy - 16f; o[at + 1] = 500f * (fx - fy); o[at + 2] = 200f * (fy - fz);
        }

        static float Lin(byte v) { float c = v / 255f; return c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4f); }
        static float F(float t) { return t > 0.008856f ? (float)Math.Pow(t, 1.0 / 3.0) : 7.787f * t + 16f / 116f; }

        static void Quantize(Rgba[] px)
        {
            var freq = new Dictionary<int, int>();
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].A == 0) continue;
                int key = px[i].R << 16 | px[i].G << 8 | px[i].B;
                int n; freq.TryGetValue(key, out n); freq[key] = n + 1;
            }
            if (freq.Count == 0) return;

            var keys = new List<int>(freq.Keys);
            keys.Sort((a, b) => freq[b] != freq[a] ? freq[b].CompareTo(freq[a]) : a.CompareTo(b));
            var palette = new List<Rgba>();
            var map = new Dictionary<int, Rgba>();
            int merge2 = MergeDistance * MergeDistance;
            foreach (int key in keys)
            {
                var c = FromKey(key);
                int best = -1, bestD = int.MaxValue;
                for (int i = 0; i < palette.Count; i++) { int d = Dist2(c, palette[i]); if (d < bestD) { bestD = d; best = i; } }
                if (best >= 0 && bestD <= merge2) map[key] = palette[best];
                else { palette.Add(c); map[key] = c; }
            }

            if (palette.Count > MaxColors)
            {
                // 합친 색들의 쓰인 횟수를 무게로 중앙 분할
                var weight = new Dictionary<int, int>();
                foreach (var kv in freq)
                {
                    var c = map[kv.Key];
                    int k = c.R << 16 | c.G << 8 | c.B;
                    int n; weight.TryGetValue(k, out n); weight[k] = n + kv.Value;
                }
                var reduced = MedianCut(weight, MaxColors);
                var keys2 = new List<int>(map.Keys);
                foreach (int key in keys2)
                {
                    var c = map[key];
                    int best = 0, bestD = int.MaxValue;
                    for (int i = 0; i < reduced.Count; i++) { int d = Dist2(c, reduced[i]); if (d < bestD) { bestD = d; best = i; } }
                    map[key] = reduced[best];
                }
            }

            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].A == 0) continue;
                var c = map[px[i].R << 16 | px[i].G << 8 | px[i].B];
                px[i] = new Rgba(c.R, c.G, c.B, 255);
            }
        }

        static Rgba FromKey(int key) { return new Rgba((byte)(key >> 16), (byte)(key >> 8), (byte)key, 255); }

        static List<Rgba> MedianCut(Dictionary<int, int> weight, int max)
        {
            var boxes = new List<List<KeyValuePair<int, int>>>();
            boxes.Add(new List<KeyValuePair<int, int>>(weight));
            while (boxes.Count < max)
            {
                // 색 범위가 가장 넓은 상자를 반으로 나눈다
                int pick = -1, pickRange = 0, pickCh = 0;
                for (int b = 0; b < boxes.Count; b++)
                {
                    if (boxes[b].Count < 2) continue;
                    for (int ch = 0; ch < 3; ch++)
                    {
                        int lo = 255, hi = 0;
                        foreach (var kv in boxes[b]) { int v = (kv.Key >> (16 - ch * 8)) & 255; if (v < lo) lo = v; if (v > hi) hi = v; }
                        if (hi - lo > pickRange) { pickRange = hi - lo; pick = b; pickCh = ch; }
                    }
                }
                if (pick < 0) break;
                var box = boxes[pick];
                int shift = 16 - pickCh * 8;
                box.Sort((a, b) => ((a.Key >> shift) & 255).CompareTo((b.Key >> shift) & 255));
                long total = 0; foreach (var kv in box) total += kv.Value;
                long acc = 0; int split = 1;
                for (int i = 0; i < box.Count - 1; i++) { acc += box[i].Value; if (acc * 2 >= total) { split = i + 1; break; } split = i + 1; }
                boxes[pick] = box.GetRange(0, split);
                boxes.Add(box.GetRange(split, box.Count - split));
            }
            var result = new List<Rgba>();
            foreach (var box in boxes)
            {
                long r = 0, g = 0, b = 0, n = 0;
                foreach (var kv in box) { r += ((kv.Key >> 16) & 255) * (long)kv.Value; g += ((kv.Key >> 8) & 255) * (long)kv.Value; b += (kv.Key & 255) * (long)kv.Value; n += kv.Value; }
                if (n > 0) result.Add(new Rgba((byte)(r / n), (byte)(g / n), (byte)(b / n), 255));
            }
            return result;
        }

        // ───────── 4. 캔버스에 맞추기 ─────────

        static Rgba[] Crop(Rgba[] px, int w, int x0, int y0, int cw, int ch)
        {
            var o = new Rgba[cw * ch];
            for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++) o[y * cw + x] = px[(y0 + y) * w + x0 + x];
            return o;
        }

        static Rgba[] Fit(Rgba[] c, int cw, int ch, ArtSpec spec, ArtResult res)
        {
            int W = spec.W, H = spec.H;
            bool repX = spec.Fit == ArtFit.RepeatX || spec.Fit == ArtFit.RepeatXY;
            bool repY = spec.Fit == ArtFit.RepeatY || spec.Fit == ArtFit.RepeatXY;

            // 반복 방향: 길면 이음매가 가장 자연스러운 자리를 잘라 쓰고, 짧으면 이어 붙여 채운다
            if (repX && cw != W)
            {
                c = cw > W ? CropSeamX(c, cw, ch, W) : RepeatXFill(c, cw, ch, W);
                if (cw > W) res.Notes.Add("가로를 잘라 씀"); else res.Notes.Add("가로를 이어 붙임");
                cw = W;
            }
            if (repY && ch != H)
            {
                c = ch > H ? Transpose(CropSeamX(Transpose(c, cw, ch), ch, cw, H), H, cw)
                           : Transpose(RepeatXFill(Transpose(c, cw, ch), ch, cw, H), H, cw);
                if (ch > H) res.Notes.Add("세로를 잘라 씀"); else res.Notes.Add("세로를 이어 붙임");
                ch = H;
            }

            // 반복하지 않는 방향은 캔버스 안에 들어가야 한다
            if (cw > W || ch > H)
            {
                res.Problems.Add("내용이 캔버스보다 큼 (" + cw + "×" + ch + " > " + W + "×" + H + ")");
                float k = Math.Min((float)W / cw, (float)H / ch);
                int nw = Math.Max(1, Math.Min(W, (int)(cw * k))), nh = Math.Max(1, Math.Min(H, (int)(ch * k)));
                c = Nearest(c, cw, ch, nw, nh);
                cw = nw; ch = nh;
            }
            else if ((!repX && !repY && cw * 5 < W * 2 && ch * 5 < H * 2) || (repX && !repY && ch * 5 < H * 2) || (repY && !repX && cw * 5 < W * 2))
                res.Problems.Add("캔버스에 비해 너무 작음 (" + cw + "×" + ch + ", 덩어리를 잘못 짚었거나 너무 작게 그려짐)");
            else if (!repX && !repY && cw * 2 < W && ch * 2 < H)
                res.Notes.Add("캔버스에 비해 작음");

            var o = new Rgba[W * H];
            int ox = (W - cw) / 2;
            int oy = spec.Anchor == ArtAnchor.Bottom ? 0 : spec.Anchor == ArtAnchor.Top ? H - ch : (H - ch) / 2;
            for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++) o[(oy + y) * W + ox + x] = c[y * cw + x];

            if (repX) HarmonizeX(o, W, H);
            if (repY) { var t = Transpose(o, W, H); HarmonizeX(t, H, W); o = Transpose(t, H, W); }
            return o;
        }

        static int PixelDist2(Rgba a, Rgba b)
        {
            if ((a.A > 0) != (b.A > 0)) return 255 * 255 * 3;
            if (a.A == 0) return 0;
            return Dist2(a, b);
        }

        /// <summary>폭 W만큼 잘라 낼 자리를 고른다. 잘린 오른쪽 끝 다음 열이 왼쪽 첫 열과 비슷할수록 반복할 때 자연스럽다.</summary>
        static Rgba[] CropSeamX(Rgba[] c, int cw, int ch, int W)
        {
            int bestX = (cw - W) / 2; long bestCost = long.MaxValue;
            for (int x0 = 0; x0 + W <= cw; x0++)
            {
                long cost = 0;
                int next = x0 + W < cw ? x0 + W : x0 + W - 1;
                for (int y = 0; y < ch; y++) cost += PixelDist2(c[y * cw + x0], c[y * cw + next]);
                // 가운데에 가까운 자리를 조금 더 좋아한다
                cost += Math.Abs(x0 - (cw - W) / 2);
                if (cost < bestCost) { bestCost = cost; bestX = x0; }
            }
            return Crop(c, cw, bestX, 0, W, ch);
        }

        static Rgba[] RepeatXFill(Rgba[] c, int cw, int ch, int W)
        {
            var src = (Rgba[])c.Clone();
            HarmonizeX(src, cw, ch);
            var o = new Rgba[W * ch];
            for (int y = 0; y < ch; y++) for (int x = 0; x < W; x++) o[y * W + x] = src[y * cw + x % cw];
            return o;
        }

        /// <summary>
        /// 반복할 때 오른쪽 끝 열 다음에 왼쪽 첫 열이 온다. 오른쪽 끝 점이 혼자 튀어서 이음매가 보이는 줄
        /// (투명과 불투명이 엇갈리거나, 바로 왼쪽 점과도 첫 열과도 크게 다른 경우)은 첫 열의 점으로 맞춘다.
        /// </summary>
        static void HarmonizeX(Rgba[] o, int w, int h)
        {
            if (w < 3) return;
            int seam2 = SeamDistance * SeamDistance;
            for (int y = 0; y < h; y++)
            {
                var first = o[y * w]; var end = o[y * w + w - 1]; var before = o[y * w + w - 2];
                bool alphaBreak = (first.A > 0) != (end.A > 0) && (before.A > 0) == (first.A > 0);
                bool lonely = PixelDist2(first, end) > seam2 && PixelDist2(before, first) <= seam2;
                if (alphaBreak || lonely) o[y * w + w - 1] = first;
            }
        }

        static Rgba[] Transpose(Rgba[] c, int w, int h)
        {
            var o = new Rgba[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) o[x * h + y] = c[y * w + x];
            return o;
        }

        static Rgba[] Nearest(Rgba[] c, int cw, int ch, int nw, int nh)
        {
            var o = new Rgba[nw * nh];
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                    o[y * nw + x] = c[Math.Min(ch - 1, (int)((y + 0.5f) * ch / nh)) * cw + Math.Min(cw - 1, (int)((x + 0.5f) * cw / nw))];
            return o;
        }
    }
}
