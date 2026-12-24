using System.Runtime.InteropServices;
using SkiaSharp;

var root = FindRepoRoot();
var iconDir = Path.Combine(root, "build-icons");
Directory.CreateDirectory(iconDir);
var sizes = new[] { 16, 24, 32, 48, 64, 128, 256 };
var rendered = new Dictionary<int, byte[]>();
foreach (var size in sizes)
{
    rendered[size] = RenderPng(size);
    File.WriteAllBytes(Path.Combine(iconDir, $"peepnet-{size}.png"), rendered[size]);
    Console.WriteLine($"PNG {size} готов");
}
var ico = BuildIco(rendered);
File.WriteAllBytes(Path.Combine(root, "src", "Peepnet.App", "Assets", "peepnet.ico"), ico);
Console.WriteLine("ICO готов: src/Peepnet.App/Assets/peepnet.ico");

static string FindRepoRoot()
{
    var directory = AppContext.BaseDirectory;
    while (directory is not null
        && !Directory.Exists(Path.Combine(directory, "src", "Peepnet.App")))
    {
        directory = Directory.GetParent(directory)?.FullName;
    }
    return directory ?? throw new InvalidOperationException("корень репозитория не найден");
}

static byte[] RenderPng(int size)
{
    var info = new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul);
    using var surface = SKSurface.Create(info);
    Draw(surface.Canvas, size);
    using var image = surface.Snapshot();
    using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
    using var memory = new MemoryStream();
    encoded.SaveTo(memory);
    return memory.ToArray();
}

/// <summary>
/// Дверной глазок: серый ободок с тёмной внутренней кромкой, внутри — глаз
/// крупнее круга глазка (веки обрезаны ободком), взгляд вбок, блик. Только
/// оттенки серого на чёрном фоне, вокруг серая рамка.
/// </summary>
static void Draw(SKCanvas canvas, int size)
{
    var s = size / 512f;
    canvas.Clear(SKColors.Transparent);

    var background = new SKPaint
    {
        Color = SKColors.Black,
        IsAntialias = true,
        Style = SKPaintStyle.Fill
    };
    canvas.DrawRoundRect(new SKRect(2 * s, 2 * s, (size - 2 * s), (size - 2 * s)), 92 * s, 92 * s, background);

    var center = new SKPoint(256 * s, 256 * s);
    var iris = new SKPoint(332 * s, 268 * s);

    canvas.DrawCircle(center, 196 * s, Stroke(new SKColor(0xC2, 0xC7, 0xCA), 28 * s));
    canvas.DrawCircle(center, 176 * s, Stroke(new SKColor(0x64, 0x69, 0x6C), 12 * s));
    canvas.DrawCircle(center, 170 * s, Fill(new SKColor(0x23, 0x26, 0x28)));

    var eye = new SKPath();
    eye.MoveTo(36 * s, 262 * s);
    eye.CubicTo(118 * s, 150 * s, 394 * s, 150 * s, 476 * s, 262 * s);
    eye.CubicTo(394 * s, 372 * s, 118 * s, 372 * s, 36 * s, 262 * s);
    eye.Close();

    var brow = new SKPath();
    brow.MoveTo(112 * s, 152 * s);
    brow.QuadTo(256 * s, 84 * s, 404 * s, 150 * s);

    var upperLid = new SKPath();
    upperLid.MoveTo(36 * s, 262 * s);
    upperLid.CubicTo(118 * s, 150 * s, 394 * s, 150 * s, 476 * s, 262 * s);

    var lowerLid = new SKPath();
    lowerLid.MoveTo(36 * s, 262 * s);
    lowerLid.CubicTo(118 * s, 372 * s, 394 * s, 372 * s, 476 * s, 262 * s);

    var lens = new SKPath();
    lens.AddCircle(center.X, center.Y, 170 * s);

    canvas.Save();
    canvas.ClipPath(lens, SKClipOperation.Intersect, true);
    canvas.DrawPath(brow, Stroke(new SKColor(0xB5, 0xBA, 0xBD), 26 * s, SKStrokeCap.Round));
    canvas.DrawPath(eye, Fill(new SKColor(0xE6, 0xE8, 0xEA)));

    canvas.Save();
    canvas.ClipPath(eye, SKClipOperation.Intersect, true);
    canvas.DrawCircle(iris, 76 * s, Fill(new SKColor(0x57, 0x5D, 0x60)));
    canvas.DrawCircle(iris, 54 * s, Fill(new SKColor(0x9C, 0xA2, 0xA6)));
    canvas.DrawCircle(iris, 34 * s, Fill(new SKColor(0x0A, 0x0B, 0x0C)));
    canvas.DrawCircle(306 * s, 242 * s, 14 * s, Fill(SKColors.White));
    canvas.DrawCircle(352 * s, 290 * s, 6 * s, Fill(SKColors.White));
    canvas.Restore();

    canvas.DrawPath(upperLid, Stroke(new SKColor(0x8A, 0x90, 0x94), 14 * s, SKStrokeCap.Round));
    canvas.DrawPath(lowerLid, Stroke(new SKColor(0xA9, 0xAE, 0xB1), 10 * s, SKStrokeCap.Round));
    canvas.Restore();

    var frame = new SKPaint
    {
        Color = new SKColor(0x8F, 0x94, 0x96),
        IsAntialias = true,
        Style = SKPaintStyle.Stroke,
        StrokeWidth = Math.Max(13 * s, 1f)
    };
    canvas.DrawRoundRect(new SKRect(9 * s, 9 * s, (size - 9 * s), (size - 9 * s)), 86 * s, 86 * s, frame);
}

static SKPaint Fill(SKColor color)
{
    return new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };
}

static SKPaint Stroke(SKColor color, float width, SKStrokeCap cap = SKStrokeCap.Butt)
{
    return new SKPaint
    {
        Color = color,
        IsAntialias = true,
        Style = SKPaintStyle.Stroke,
        StrokeWidth = Math.Max(width, 1f),
        StrokeCap = cap
    };
}

static byte[] BuildIco(IReadOnlyDictionary<int, byte[]> rendered)
{
    var bmpSizes = new[] { 16, 24, 32, 48 };
    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    var entries = new List<(int Size, byte[] Data, bool Png)>();
    foreach (var size in bmpSizes)
    {
        entries.Add((size, BuildBmpEntry(size, rendered[size]), false));
    }
    entries.Add((256, rendered[256], true));
    writer.Write((short)0);
    writer.Write((short)1);
    writer.Write((short)entries.Count);
    var offset = 6 + 16 * entries.Count;
    foreach (var entry in entries)
    {
        var sizeByte = entry.Size >= 256 ? 0 : entry.Size;
        writer.Write((byte)sizeByte);
        writer.Write((byte)sizeByte);
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((short)1);
        writer.Write((short)32);
        writer.Write(entry.Data.Length);
        writer.Write(offset);
        offset += entry.Data.Length;
    }
    foreach (var entry in entries)
    {
        writer.Write(entry.Data);
    }
    writer.Flush();
    return stream.ToArray();
}

static byte[] BuildBmpEntry(int size, byte[] png)
{
    using var bitmap = SKBitmap.Decode(png);
    var info = new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Unpremul);
    using var resized = bitmap.Resize(info, SKFilterQuality.High);
    var stride = size * 4;
    var maskStride = (size + 31) / 32 * 4;
    var pixels = new byte[stride * size];
    Marshal.Copy(resized.GetPixels(), pixels, 0, pixels.Length);
    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    writer.Write(40);
    writer.Write(size);
    writer.Write(size * 2);
    writer.Write((short)1);
    writer.Write((short)32);
    writer.Write(0);
    writer.Write(stride * size + maskStride * size);
    writer.Write(0);
    writer.Write(0);
    writer.Write(0);
    writer.Write(0);
    for (var y = size - 1; y >= 0; y--)
    {
        writer.Write(pixels, y * stride, stride);
    }
    writer.Write(new byte[maskStride * size]);
    writer.Flush();
    return stream.ToArray();
}
