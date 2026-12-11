using SkiaSharp;

namespace ModHub.Web.Theme;

public static class BrushImage
{
    public static byte[] KeepLargestShape(byte[] source, byte alphaThreshold = 24)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(source)) ?? throw new InvalidDataException("Image could not be decoded");
        using var bitmap = SKBitmap.Decode(codec, new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul))
            ?? throw new InvalidDataException("Image could not be decoded");
        var width = bitmap.Width;
        var height = bitmap.Height;
        var pixels = bitmap.Pixels;
        var labels = new int[pixels.Length];
        var queue = new Queue<int>();
        int best = 0, bestSize = 0, next = 0;

        for (var start = 0; start < pixels.Length; start++)
        {
            if (labels[start] != 0 || pixels[start].Alpha <= alphaThreshold)
            {
                continue;
            }

            next++;
            var size = 0;
            labels[start] = next;
            queue.Enqueue(start);
            while (queue.TryDequeue(out var i))
            {
                size++;
                var x = i % width;
                var y = i / width;
                foreach (var n in new[] { x > 0 ? i - 1 : -1, x < width - 1 ? i + 1 : -1, y > 0 ? i - width : -1, y < height - 1 ? i + width : -1 })
                {
                    if (n >= 0 && labels[n] == 0 && pixels[n].Alpha > alphaThreshold)
                    {
                        labels[n] = next;
                        queue.Enqueue(n);
                    }
                }
            }

            if (size > bestSize)
            {
                bestSize = size;
                best = next;
            }
        }

        if (best == 0)
        {
            return source;
        }

        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (var i = 0; i < pixels.Length; i++)
        {
            if (labels[i] != best)
            {
                continue;
            }

            var x = i % width;
            var y = i / width;
            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
        }

        var outWidth = maxX - minX + 1;
        var outHeight = maxY - minY + 1;
        var output = new SKColor[outWidth * outHeight];
        for (var y = 0; y < outHeight; y++)
        {
            for (var x = 0; x < outWidth; x++)
            {
                var i = (y + minY) * width + x + minX;
                // Keep the soft anti-aliased edge of the main shape, drop every other island.
                output[y * outWidth + x] = labels[i] == best || (labels[i] == 0 && pixels[i].Alpha > 0 && Touches(labels, i, width, height, best))
                    ? pixels[i]
                    : SKColors.Transparent;
            }
        }

        using var result = new SKBitmap(new SKImageInfo(outWidth, outHeight, SKColorType.Bgra8888, SKAlphaType.Unpremul)) { Pixels = output };
        using var image = SKImage.FromBitmap(result);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static bool Touches(int[] labels, int i, int width, int height, int label)
    {
        var x = i % width;
        var y = i / width;
        return (x > 0 && labels[i - 1] == label) || (x < width - 1 && labels[i + 1] == label)
            || (y > 0 && labels[i - width] == label) || (y < height - 1 && labels[i + width] == label);
    }
}
