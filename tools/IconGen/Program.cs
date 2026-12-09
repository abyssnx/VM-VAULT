// Renders the logo defined in src/VMVault.App/Themes/Brand.axaml (single source of truth)
// to PNG sizes and a multi-resolution ICO (PNG-compressed entries, Vista+ format).
// Runs headless with Skia, so it works on Windows, Linux and macOS.
// Usage: dotnet run --project tools/IconGen -- <repoRoot>
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;

var root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
var brand = Path.Combine(root, "src", "VMVault.App", "Themes", "Brand.axaml");
var outDir = Path.Combine(root, "src", "VMVault.App", "Assets");
Directory.CreateDirectory(outDir);

AppBuilder.Configure<Application>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

// Brand.axaml also holds converters and resources of the app assembly: load only the Logo element.
var xaml = File.ReadAllText(brand);
int start = xaml.IndexOf("<DrawingImage x:Key=\"Logo\"", StringComparison.Ordinal);
int end = xaml.IndexOf("</DrawingImage>", start, StringComparison.Ordinal) + "</DrawingImage>".Length;
if (start < 0 || end < start) throw new InvalidOperationException("No se encuentra el recurso Logo en Brand.axaml");
var logoXaml = "<ResourceDictionary xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">"
               + xaml[start..end] + "</ResourceDictionary>";
var dict = (ResourceDictionary)AvaloniaRuntimeXamlLoader.Load(logoXaml);
var logo = (DrawingImage)dict["Logo"]!;

int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
var pngs = new List<byte[]>();
foreach (var size in sizes)
{
    var png = Render(logo, size);
    pngs.Add(png);
    if (size is 32 or 64 or 128 or 256) File.WriteAllBytes(Path.Combine(outDir, $"vmvault-{size}.png"), png);
}
WriteIco(Path.Combine(outDir, "vmvault.ico"), sizes, pngs);
Console.WriteLine($"Iconos generados en {outDir}");

static byte[] Render(DrawingImage img, int size)
{
    using var bmp = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
    using (var ctx = bmp.CreateDrawingContext())
    {
        // small sizes: use the full canvas; larger sizes keep a 1/32 margin
        double pad = size <= 24 ? 0 : size / 32.0;
        ctx.DrawImage(img, new Rect(img.Size), new Rect(pad, pad, size - 2 * pad, size - 2 * pad));
    }
    using var ms = new MemoryStream();
#pragma warning disable CS0618 // PNG has no encoder options to set
    bmp.Save(ms);
#pragma warning restore CS0618
    return ms.ToArray();
}

static void WriteIco(string path, int[] sizes, List<byte[]> pngs)
{
    using var w = new BinaryWriter(File.Create(path));
    w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
    int offset = 6 + 16 * sizes.Length;
    for (int i = 0; i < sizes.Length; i++)
    {
        w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
        w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
        w.Write((byte)0); w.Write((byte)0);
        w.Write((short)1); w.Write((short)32);
        w.Write(pngs[i].Length); w.Write(offset);
        offset += pngs[i].Length;
    }
    foreach (var p in pngs) w.Write(p);
}
