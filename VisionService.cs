using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TDSMacroStudio;

public sealed record VisionMatch(bool Found, double Score, Point ScreenCenter, Rectangle ScreenBounds);

public sealed class VisionService : IDisposable
{
    private sealed record GrayImage(int Width, int Height, byte[] Pixels);
    private sealed record CachedTemplate(DateTime LastWriteUtc, GrayImage Image);
    private readonly Dictionary<string, CachedTemplate> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GrayImage> _scaledCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    public VisionMatch Find(MacroProfile profile, VisionTemplate template, ProfileStore store)
    {
        if (!NativeMethods.TryGetRobloxClient(out _, out var client))
            return new VisionMatch(false, 0, Point.Empty, Rectangle.Empty);

        var searchClient = GetSearchRectangle(client, template);
        if (searchClient.Width < 2 || searchClient.Height < 2)
            return new VisionMatch(false, 0, Point.Empty, Rectangle.Empty);

        using var screenshot = CaptureScreen(searchClient);
        var source = ToGray(screenshot);
        var path = store.ResolveTemplatePath(profile, template);
        var target = GetTemplate(path);
        if (target is null)
            return new VisionMatch(false, 0, Point.Empty, Rectangle.Empty);
        var matched = MatchAtClientScale(path, source, target, template, client);
        if (matched.Target.Width > source.Width || matched.Target.Height > source.Height)
            return new VisionMatch(false, 0, Point.Empty, Rectangle.Empty);

        var bounds = new Rectangle(searchClient.Left + matched.Location.X,
            searchClient.Top + matched.Location.Y, matched.Target.Width, matched.Target.Height);
        return new VisionMatch(matched.Score >= template.Confidence, matched.Score,
            new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2), bounds);
    }

    internal static VisionMatch MatchForTest(Bitmap sourceBitmap, Bitmap targetBitmap, double confidence)
    {
        var target = ToGray(targetBitmap);
        var (score, location) = Match(ToGray(sourceBitmap), target);
        var bounds = new Rectangle(location, new Size(target.Width, target.Height));
        return new VisionMatch(score >= confidence, score,
            new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2), bounds);
    }

    internal VisionMatch FindInClientBitmapForTest(Bitmap clientBitmap, VisionTemplate template,
        string templatePath)
    {
        var client = new Rectangle(Point.Empty, clientBitmap.Size);
        var search = GetSearchRectangle(client, template);
        using var searchBitmap = clientBitmap.Clone(search, PixelFormat.Format24bppRgb);
        var source = ToGray(searchBitmap);
        var target = GetTemplate(templatePath);
        if (target is null)
            return new VisionMatch(false, 0, Point.Empty, Rectangle.Empty);

        var matched = MatchAtClientScale(templatePath, source, target, template, client);
        var bounds = new Rectangle(search.Left + matched.Location.X, search.Top + matched.Location.Y,
            matched.Target.Width, matched.Target.Height);
        return new VisionMatch(matched.Score >= template.Confidence, matched.Score,
            new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2), bounds);
    }

    public Bitmap CaptureRobloxClient()
    {
        if (!NativeMethods.TryGetRobloxClient(out _, out var client))
            throw new InvalidOperationException("Roblox is not open or its window could not be found.");
        return CaptureScreen(client);
    }

    public static Bitmap CaptureScreen(Rectangle rectangle)
    {
        var bitmap = new Bitmap(rectangle.Width, rectangle.Height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(rectangle.Location, Point.Empty, rectangle.Size, CopyPixelOperation.SourceCopy);
        return bitmap;
    }

    private GrayImage? GetTemplate(string path)
    {
        if (!File.Exists(path)) return null;
        var changed = File.GetLastWriteTimeUtc(path);
        lock (_gate)
        {
            if (_cache.TryGetValue(path, out var cached) && cached.LastWriteUtc == changed)
                return cached.Image;
            using var bitmap = new Bitmap(path);
            var image = ToGray(bitmap);
            _cache[path] = new CachedTemplate(changed, image);
            foreach (var key in _scaledCache.Keys.Where(k => k.StartsWith(path + "|",
                         StringComparison.OrdinalIgnoreCase)).ToList())
                _scaledCache.Remove(key);
            return image;
        }
    }

    private GrayImage ScaleForClient(string path, GrayImage original, VisionTemplate template, Rectangle client)
    {
        if (template.ReferenceClientWidth is not > 0 || template.ReferenceClientHeight is not > 0)
            return original;
        var scaleX = client.Width / (double)template.ReferenceClientWidth.Value;
        var scaleY = client.Height / (double)template.ReferenceClientHeight.Value;
        var scale = Math.Clamp((scaleX + scaleY) / 2, .35, 3);
        var width = Math.Max(4, (int)Math.Round(original.Width * scale));
        var height = Math.Max(4, (int)Math.Round(original.Height * scale));
        if (width == original.Width && height == original.Height) return original;
        return ResizeCached(path, original, width, height);
    }

    private GrayImage ResizeCached(string path, GrayImage original, int width, int height)
    {
        if (width == original.Width && height == original.Height) return original;
        var key = $"{path}|{width}x{height}";
        lock (_gate)
        {
            if (_scaledCache.TryGetValue(key, out var cached)) return cached;
            var resized = Resize(original, width, height);
            _scaledCache[key] = resized;
            return resized;
        }
    }

    private (double Score, Point Location, GrayImage Target) MatchAtClientScale(
        string path, GrayImage source, GrayImage original, VisionTemplate template, Rectangle client)
    {
        var expected = ScaleForClient(path, original, template, client);
        var bestScore = 0d;
        var bestLocation = Point.Empty;
        var bestTarget = expected;

        // Nearest scale first for normal performance. Nearby variants make the
        // built-in screenshots tolerate small Roblox/Windows UI-scale drift.
        double[] factors = [1, .96, 1.04, .91, 1.09];
        var testedSizes = new HashSet<(int Width, int Height)>();
        foreach (var factor in factors)
        {
            var width = Math.Max(4, (int)Math.Round(expected.Width * factor));
            var height = Math.Max(4, (int)Math.Round(expected.Height * factor));
            if (!testedSizes.Add((width, height)) || width > source.Width || height > source.Height)
                continue;

            var candidate = factor == 1
                ? expected
                : ResizeCached(path, original, width, height);
            var (score, location) = Match(source, candidate);
            if (score <= bestScore) continue;
            bestScore = score;
            bestLocation = location;
            bestTarget = candidate;
            if (score >= Math.Max(.97, template.Confidence + .12)) break;
        }

        return (bestScore, bestLocation, bestTarget);
    }

    private static GrayImage Resize(GrayImage source, int width, int height)
    {
        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            var sourceY = Math.Min(source.Height - 1, (int)(y * source.Height / (double)height));
            for (var x = 0; x < width; x++)
            {
                var sourceX = Math.Min(source.Width - 1, (int)(x * source.Width / (double)width));
                pixels[y * width + x] = source.Pixels[sourceY * source.Width + sourceX];
            }
        }
        return new GrayImage(width, height, pixels);
    }

    private static (double Score, Point Location) Match(GrayImage source, GrayImage target)
    {
        var maxX = source.Width - target.Width;
        var maxY = source.Height - target.Height;
        if (maxX < 0 || maxY < 0) return (0, Point.Empty);

        // Sample about 400 pixels per candidate. This keeps live scans responsive while
        // normalized correlation remains tolerant of small brightness changes.
        var templateArea = target.Width * target.Height;
        var sampleStride = Math.Max(1, (int)Math.Sqrt(templateArea / 400d));
        var sampleX = new List<int>();
        var sampleY = new List<int>();
        var templateValues = new List<double>();
        for (var y = sampleStride / 2; y < target.Height; y += sampleStride)
        for (var x = sampleStride / 2; x < target.Width; x += sampleStride)
        {
            sampleX.Add(x);
            sampleY.Add(y);
            templateValues.Add(target.Pixels[y * target.Width + x]);
        }
        if (templateValues.Count < 4) return (0, Point.Empty);

        var count = templateValues.Count;
        var templateMean = templateValues.Average();
        var centered = new double[count];
        var templateEnergy = 0d;
        for (var i = 0; i < count; i++)
        {
            centered[i] = templateValues[i] - templateMean;
            templateEnergy += centered[i] * centered[i];
        }

        var coarseStep = maxX + maxY > 80 ? 2 : 1;
        var bestScore = double.NegativeInfinity;
        var best = Point.Empty;
        for (var y = 0; y <= maxY; y += coarseStep)
        for (var x = 0; x <= maxX; x += coarseStep)
        {
            var score = CorrelationAt(source, x, y, sampleX, sampleY, centered, templateEnergy);
            if (score > bestScore)
            {
                bestScore = score;
                best = new Point(x, y);
            }
        }

        if (coarseStep > 1)
        {
            var left = Math.Max(0, best.X - coarseStep);
            var right = Math.Min(maxX, best.X + coarseStep);
            var top = Math.Max(0, best.Y - coarseStep);
            var bottom = Math.Min(maxY, best.Y + coarseStep);
            for (var y = top; y <= bottom; y++)
            for (var x = left; x <= right; x++)
            {
                var score = CorrelationAt(source, x, y, sampleX, sampleY, centered, templateEnergy);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = new Point(x, y);
                }
            }
        }
        return (Math.Clamp(bestScore, 0, 1), best);
    }

    private static double CorrelationAt(GrayImage source, int originX, int originY,
        IReadOnlyList<int> sampleX, IReadOnlyList<int> sampleY, IReadOnlyList<double> templateCentered,
        double templateEnergy)
    {
        var count = sampleX.Count;
        var sum = 0d;
        var sumSquares = 0d;
        var dot = 0d;
        for (var i = 0; i < count; i++)
        {
            var value = source.Pixels[(originY + sampleY[i]) * source.Width + originX + sampleX[i]];
            sum += value;
            sumSquares += value * value;
            dot += templateCentered[i] * value;
        }
        var sourceEnergy = sumSquares - (sum * sum / count);
        if (templateEnergy < 0.001 || sourceEnergy < 0.001)
            return 0;
        return dot / Math.Sqrt(templateEnergy * sourceEnergy);
    }

    private static GrayImage ToGray(Bitmap original)
    {
        using var converted = new Bitmap(original.Width, original.Height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(converted))
            graphics.DrawImageUnscaled(original, 0, 0);
        var rect = new Rectangle(0, 0, converted.Width, converted.Height);
        var data = converted.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var stride = Math.Abs(data.Stride);
            var row = new byte[stride];
            var pixels = new byte[converted.Width * converted.Height];
            for (var y = 0; y < converted.Height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, stride);
                var destination = y * converted.Width;
                for (var x = 0; x < converted.Width; x++)
                {
                    var offset = x * 3;
                    pixels[destination + x] = (byte)((row[offset] * 29 + row[offset + 1] * 150 +
                        row[offset + 2] * 77) >> 8);
                }
            }
            return new GrayImage(converted.Width, converted.Height, pixels);
        }
        finally
        {
            converted.UnlockBits(data);
        }
    }

    private static Rectangle GetSearchRectangle(Rectangle client, VisionTemplate template)
    {
        if (template.RegionX is null || template.RegionY is null ||
            template.RegionWidth is null || template.RegionHeight is null)
            return client;
        var x = client.Left + (int)Math.Round(template.RegionX.Value * client.Width);
        var y = client.Top + (int)Math.Round(template.RegionY.Value * client.Height);
        var width = (int)Math.Round(template.RegionWidth.Value * client.Width);
        var height = (int)Math.Round(template.RegionHeight.Value * client.Height);
        return Rectangle.Intersect(client, new Rectangle(x, y, width, height));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _cache.Clear();
            _scaledCache.Clear();
        }
    }
}
