using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: CutoutTool <sheet.jpg> <outAvatarsDir> [verifyDarkPreview.png] [--rua4 | --seq <prefix>]");
    return 1;
}

string sheetPath = args[0];
string outDir = args[1];
string? previewPath = args.Length >= 3 && !args[2].StartsWith("--") ? args[2] : null;
bool isRua4 = Array.Exists(args, a => a.Equals("--rua4", StringComparison.OrdinalIgnoreCase));
string? seqPrefix = null;
for (int i = 0; i < args.Length - 1; i++)
{
    if (args[i].Equals("--seq", StringComparison.OrdinalIgnoreCase))
        seqPrefix = args[i + 1];
}
if (isRua4 && string.IsNullOrEmpty(seqPrefix)) seqPrefix = "rua";
bool isFourFrame = !string.IsNullOrEmpty(seqPrefix);
Directory.CreateDirectory(outDir);

using var src = new Bitmap(sheetPath);
int w = src.Width;
int h = src.Height;
Console.WriteLine($"Loaded sprite sheet: {w}x{h} (mode={(isFourFrame ? $"seq:{seqPrefix}" : "base3")})");

int[] colInk = new int[w];
for (int x = 0; x < w; x++)
{
    int count = 0;
    for (int y = 0; y < h; y++)
    {
        var c = src.GetPixel(x, y);
        if (c.R < 244 || c.G < 244 || c.B < 244) count++;
    }
    colInk[x] = count;
}

int FindSplit(int center, int radius)
{
    int bestX = center;
    int bestVal = int.MaxValue;
    for (int x = Math.Max(1, center - radius); x <= Math.Min(w - 2, center + radius); x++)
    {
        if (colInk[x] < bestVal)
        {
            bestVal = colInk[x];
            bestX = x;
        }
    }
    return bestX;
}

(string Name, int X0, int X1)[] slices;
if (isFourFrame)
{
    int s1 = FindSplit(w / 4, w / 12);
    int s2 = FindSplit(w / 2, w / 12);
    int s3 = FindSplit((w * 3) / 4, w / 12);
    Console.WriteLine($"Split X columns (4-frame): {s1}(ink={colInk[s1]}), {s2}(ink={colInk[s2]}), {s3}(ink={colInk[s3]})");
    slices = new[]
    {
        ($"{seqPrefix}_0", 0, s1),
        ($"{seqPrefix}_1", s1, s2),
        ($"{seqPrefix}_2", s2, s3),
        ($"{seqPrefix}_3", s3, w),
    };
}
else
{
    int split1 = FindSplit(w / 3, w / 10);
    int split2 = FindSplit((w * 2) / 3, w / 10);
    Console.WriteLine($"Split X columns: {split1} (ink={colInk[split1]}), {split2} (ink={colInk[split2]})");
    slices = new[]
    {
        ("idle", 0, split1),
        ("working", split1, split2),
        ("happy", split2, w),
    };
}

var cutBitmaps = new List<(string Name, Bitmap Bmp, Rectangle Tight)>();

foreach (var (name, x0, x1) in slices)
{
    int sw = x1 - x0;
    var sub = new Bitmap(sw, h, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(sub))
        g.DrawImage(src, new Rectangle(0, 0, sw, h), new Rectangle(x0, 0, sw, h), GraphicsUnit.Pixel);

    RemoveWhiteBackgroundAndDefringe(sub);
    var tight = FindTightBounds(sub, 16);
    Console.WriteLine($"Pose '{name}': slice={sw}x{h}, tight=({tight.X},{tight.Y},{tight.Width}x{tight.Height})");
    cutBitmaps.Add((name, sub, tight));
}

// 2. Align all poses onto identical 512x512 transparent canvases sharing ONE unified scale & foot baseline!
int maxDim = 0;
int maxH = 0;
foreach (var item in cutBitmaps)
{
    maxDim = Math.Max(maxDim, Math.Max(item.Tight.Width, item.Tight.Height));
    maxH = Math.Max(maxH, item.Tight.Height);
}

const int CanvasSize = 512;
const int PadX = 14;
const int PadBottom = 14;
const int PadTop = 6;
double unifiedScale = Math.Min((CanvasSize - PadX * 2.0) / maxDim, (CanvasSize - PadTop - PadBottom) / (double)maxH);

var finalBitmaps = new List<(string Name, Bitmap Bmp)>();
foreach (var (name, sub, tight) in cutBitmaps)
{
    // Anchor horizontally by feet/body center (bottom 25% of tight box) so swinging tail never shifts body sideways!
    int feetCenterX = FindLowerBodyCenterX(sub, tight);
    int drawW = (int)Math.Round(tight.Width * unifiedScale);
    int drawH = (int)Math.Round(tight.Height * unifiedScale);
    double relCenter = (feetCenterX - tight.X) * unifiedScale;
    int dx = (int)Math.Round(CanvasSize / 2.0 - relCenter);
    dx = Math.Clamp(dx, 2, CanvasSize - drawW - 2);
    int dy = CanvasSize - PadBottom - drawH;

    var canvas = new Bitmap(CanvasSize, CanvasSize, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(canvas))
    {
        g.Clear(Color.Transparent);
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(sub, new Rectangle(dx, dy, drawW, drawH), tight, GraphicsUnit.Pixel);
    }

    string outPng = Path.Combine(outDir, $"jemmy_{name}.png");
    canvas.Save(outPng, ImageFormat.Png);
    Console.WriteLine($"Saved {outPng} (dx={dx}, dy={dy}, draw={drawW}x{drawH})");
    finalBitmaps.Add((name, canvas));
    sub.Dispose();
}

// 3. Only rebuild jemmy.ico in base3 mode
if (!isFourFrame)
{
    var idleBmp = finalBitmaps[0].Bmp;
    using var icoBmp = new Bitmap(256, 256, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(icoBmp))
    {
        g.Clear(Color.Transparent);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.DrawImage(idleBmp, new Rectangle(0, 0, 256, 256), new Rectangle(94, 18, 324, 324), GraphicsUnit.Pixel);
    }
    using var ms = new MemoryStream();
    icoBmp.Save(ms, ImageFormat.Png);
    byte[] pngBytes = ms.ToArray();
    using var fs = new FileStream(Path.Combine(outDir, "jemmy.ico"), FileMode.Create);
    using var bw = new BinaryWriter(fs);
    bw.Write((ushort)0);
    bw.Write((ushort)1);
    bw.Write((ushort)1);
    bw.Write((byte)0);
    bw.Write((byte)0);
    bw.Write((byte)0);
    bw.Write((byte)0);
    bw.Write((ushort)1);
    bw.Write((ushort)32);
    bw.Write(pngBytes.Length);
    bw.Write(22);
    bw.Write(pngBytes);
    Console.WriteLine("Saved jemmy.ico");
}

// 4. Dark-background composite inspection sheet
if (!string.IsNullOrEmpty(previewPath))
{
    Directory.CreateDirectory(Path.GetDirectoryName(previewPath)!);
    using var comp = new Bitmap(CanvasSize * finalBitmaps.Count, CanvasSize, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(comp))
    {
        g.Clear(Color.FromArgb(255, 22, 23, 29));
        for (int i = 0; i < finalBitmaps.Count; i++)
        {
            g.DrawImage(finalBitmaps[i].Bmp, i * CanvasSize, 0);
        }
    }
    comp.Save(previewPath, ImageFormat.Png);
    Console.WriteLine($"Saved dark preview: {previewPath}");
}

foreach (var (_, b) in finalBitmaps) b.Dispose();
return 0;

static int FindLowerBodyCenterX(Bitmap bmp, Rectangle tight)
{
    // Compute horizontal center of boots (bottom 15% of tight box) so character body stays rock-steady while tail wags!
    int yStart = Math.Max(tight.Top, tight.Bottom - (int)(tight.Height * 0.14));
    long sumX = 0;
    long count = 0;
    for (int y = yStart; y < tight.Bottom; y++)
    {
        for (int x = tight.Left; x < tight.Right; x++)
        {
            if (bmp.GetPixel(x, y).A > 40)
            {
                sumX += x;
                count++;
            }
        }
    }
    return count > 0 ? (int)(sumX / count) : (tight.Left + tight.Width / 2);
}

static unsafe void RemoveWhiteBackgroundAndDefringe(Bitmap bmp)
{
    int w = bmp.Width;
    int h = bmp.Height;
    var rect = new Rectangle(0, 0, w, h);
    var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
    try
    {
        byte* ptr = (byte*)data.Scan0;
        int stride = data.Stride;
        bool[] isBg = new bool[w * h];
        var q = new Queue<int>(w * 4);

        bool IsNearWhiteBg(int x, int y, int maxDistSum, int maxChroma)
        {
            byte* p = ptr + y * stride + x * 4;
            int b = p[0], g = p[1], r = p[2];
            int dist = (255 - r) + (255 - g) + (255 - b);
            int maxC = Math.Max(r, Math.Max(g, b));
            int minC = Math.Min(r, Math.Min(g, b));
            return dist <= maxDistSum && (maxC - minC) <= maxChroma;
        }

        void TrySeed(int x, int y)
        {
            int idx = y * w + x;
            if (!isBg[idx] && IsNearWhiteBg(x, y, 42, 18))
            {
                isBg[idx] = true;
                q.Enqueue(idx);
            }
        }

        // Seed all 4 borders
        for (int x = 0; x < w; x++) { TrySeed(x, 0); TrySeed(x, h - 1); }
        for (int y = 0; y < h; y++) { TrySeed(0, y); TrySeed(w - 1, y); }

        // 4-neighbor exterior flood-fill (very safe against eating interior white sleeves/sclera)
        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            int cx = cur % w;
            int cy = cur / w;

            if (cx > 0)
            {
                int ni = cur - 1;
                if (!isBg[ni] && IsNearWhiteBg(cx - 1, cy, 48, 22)) { isBg[ni] = true; q.Enqueue(ni); }
            }
            if (cx + 1 < w)
            {
                int ni = cur + 1;
                if (!isBg[ni] && IsNearWhiteBg(cx + 1, cy, 48, 22)) { isBg[ni] = true; q.Enqueue(ni); }
            }
            if (cy > 0)
            {
                int ni = cur - w;
                if (!isBg[ni] && IsNearWhiteBg(cx, cy - 1, 48, 22)) { isBg[ni] = true; q.Enqueue(ni); }
            }
            if (cy + 1 < h)
            {
                int ni = cur + w;
                if (!isBg[ni] && IsNearWhiteBg(cx, cy + 1, 48, 22)) { isBg[ni] = true; q.Enqueue(ni); }
            }
        }

        // Also catch enclosed pure-white (#F6F6F6-#FFFFFF) background gaps trapped between wavy hair curls!
        // Pure-white pockets bordered by purple/pink hair (or outside the central face/sleeves/socks region) are cleared safely.
        bool[] visited = new bool[w * h];
        var comp = new List<int>();
        for (int y = 1; y < h - 1; y++)
        {
            for (int x = 1; x < w - 1; x++)
            {
                int idx = y * w + x;
                if (isBg[idx] || visited[idx]) continue;
                if (!IsNearWhiteBg(x, y, 16, 10)) continue;

                comp.Clear();
                var cq = new Queue<int>();
                visited[idx] = true;
                cq.Enqueue(idx);
                int minX = x, maxX = x, minY = y, maxY = y;
                long sumX = 0, sumY = 0;
                while (cq.Count > 0)
                {
                    int c = cq.Dequeue();
                    comp.Add(c);
                    int ux = c % w, uy = c / w;
                    sumX += ux; sumY += uy;
                    if (ux < minX) minX = ux; if (ux > maxX) maxX = ux;
                    if (uy < minY) minY = uy; if (uy > maxY) maxY = uy;
                    int[] nbs = { c - 1, c + 1, c - w, c + w };
                    foreach (int nb in nbs)
                    {
                        if (nb < 0 || nb >= w * h || visited[nb] || isBg[nb]) continue;
                        int nx = nb % w, ny = nb / w;
                        if (Math.Abs(nx - ux) + Math.Abs(ny - uy) != 1) continue;
                        if (IsNearWhiteBg(nx, ny, 34, 16))
                        {
                            visited[nb] = true;
                            cq.Enqueue(nb);
                        }
                    }
                }

                if (comp.Count < 8 || comp.Count > 12000) continue;

                double cxRatio = (sumX / (double)comp.Count) / w;
                double cyRatio = (sumY / (double)comp.Count) / h;

                // Protect ALL ears, hairpins, face/eyes, and upper sleeves (never clear interior pockets above y=46% or inside central body!)
                if (cyRatio < 0.46 || cyRatio > 0.80) continue;
                if (cxRatio >= 0.24 && cxRatio <= 0.76) continue;

                // Only clear pure-white gaps bordered predominantly by purple/pink wavy hair curls
                int hairOrDarkBorder = 0, totalBorder = 0;
                foreach (int c in comp)
                {
                    int ux = c % w, uy = c / w;
                    int[] nbs = { c - 1, c + 1, c - w, c + w };
                    foreach (int nb in nbs)
                    {
                        if (nb < 0 || nb >= w * h || isBg[nb] || visited[nb]) continue;
                        byte* p = ptr + (nb / w) * stride + (nb % w) * 4;
                        int bb = p[0], gg = p[1], rr = p[2];
                        int luma = (rr * 30 + gg * 59 + bb * 11) / 100;
                        bool isPurplePinkHair = (bb - gg >= 14) || (rr - gg >= 14);
                        totalBorder++;
                        if (luma < 185 || isPurplePinkHair) hairOrDarkBorder++;
                    }
                }

                if (totalBorder > 0 && (double)hairOrDarkBorder / totalBorder >= 0.58)
                {
                    foreach (int c in comp) isBg[c] = true;
                }
            }
        }

        // Apply transparent alpha to background
        for (int y = 0; y < h; y++)
        {
            byte* row = ptr + y * stride;
            for (int x = 0; x < w; x++)
            {
                if (isBg[y * w + x])
                {
                    row[x * 4 + 0] = 0;
                    row[x * 4 + 1] = 0;
                    row[x * 4 + 2] = 0;
                    row[x * 4 + 3] = 0;
                }
            }
        }

        // 2-pass anti-halo edge feathering & white-matte un-premultiplication!
        // Any remaining foreground pixel touching transparent bg that is pale white-blended gets soft alpha + clean de-whited color.
        for (int pass = 0; pass < 2; pass++)
        {
            var updates = new List<(int idx, byte r, byte g, byte b, byte a)>();
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * w + x;
                    if (isBg[idx]) continue;

                    // Check if 8-neighbor has transparent bg
                    bool touchesBg = false;
                    for (int dy = -1; dy <= 1 && !touchesBg; dy++)
                        for (int dx = -1; dx <= 1 && !touchesBg; dx++)
                            if ((dx != 0 || dy != 0) && isBg[(y + dy) * w + (x + dx)])
                                touchesBg = true;
                    if (!touchesBg) continue;

                    byte* p = ptr + y * stride + x * 4;
                    int b = p[0], g = p[1], r = p[2], a = p[3];
                    int minC = Math.Min(r, Math.Min(g, b));
                    int maxC = Math.Max(r, Math.Max(g, b));
                    int distFromWhite = 255 - minC; // 0 = pure white, higher = darker/more saturated

                    if (pass == 0 && minC > 195 && (maxC - minC) < 42)
                    {
                        // Soft anti-aliased fringe pixel blended against white background!
                        double alphaF = Math.Clamp((252.0 - minC) / 72.0, 0.0, 1.0);
                        if (alphaF < 0.06)
                        {
                            updates.Add((idx, 0, 0, 0, 0));
                            isBg[idx] = true;
                        }
                        else
                        {
                            // Un-premultiply white halo: C_true = (C - (1-a)*255) / a
                            double nr = Math.Clamp((r - (1.0 - alphaF) * 255.0) / alphaF, 0, 255);
                            double ng = Math.Clamp((g - (1.0 - alphaF) * 255.0) / alphaF, 0, 255);
                            double nb = Math.Clamp((b - (1.0 - alphaF) * 255.0) / alphaF, 0, 255);
                            updates.Add((idx, (byte)nr, (byte)ng, (byte)nb, (byte)Math.Round(alphaF * 255.0)));
                        }
                    }
                    else if (pass == 1 && a > 40 && minC > 215 && distFromWhite < 45)
                    {
                        // Second subtle de-fringe pass on remaining pale outer pixels
                        double alphaF = Math.Clamp((250.0 - minC) / 55.0, 0.15, 0.92);
                        double nr = Math.Clamp((r - (1.0 - alphaF) * 255.0) / alphaF, 0, 255);
                        double ng = Math.Clamp((g - (1.0 - alphaF) * 255.0) / alphaF, 0, 255);
                        double nb = Math.Clamp((b - (1.0 - alphaF) * 255.0) / alphaF, 0, 255);
                        updates.Add((idx, (byte)nr, (byte)ng, (byte)nb, (byte)Math.Round(alphaF * a)));
                    }
                }
            }
            foreach (var u in updates)
            {
                int x = u.idx % w, y = u.idx / w;
                byte* p = ptr + y * stride + x * 4;
                p[0] = u.b; p[1] = u.g; p[2] = u.r; p[3] = u.a;
            }
        }
    }
    finally
    {
        bmp.UnlockBits(data);
    }
}

static Rectangle FindTightBounds(Bitmap bmp, byte minAlpha)
{
    int minX = bmp.Width, minY = bmp.Height, maxX = 0, maxY = 0;
    for (int y = 0; y < bmp.Height; y++)
    {
        for (int x = 0; x < bmp.Width; x++)
        {
            if (bmp.GetPixel(x, y).A >= minAlpha)
            {
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
    }
    if (maxX < minX || maxY < minY) return new Rectangle(0, 0, bmp.Width, bmp.Height);
    return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
}
