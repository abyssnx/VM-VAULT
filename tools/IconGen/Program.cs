// Renders the logo defined in src/VMVault.App/Themes/Brand.xaml (single source of truth)
// to PNG sizes and a multi-resolution ICO (PNG-compressed entries, Vista+ format).
// Usage: dotnet run --project tools/IconGen -- <repoRoot>
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

var root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
var brand = Path.Combine(root, "src", "VMVault.App", "Themes", "Brand.xaml");
var outDir = Path.Combine(root, "src", "VMVault.App", "Assets");
Directory.CreateDirectory(outDir);

var thread = new Thread(() =>
{
    var dict = (ResourceDictionary)XamlReader.Parse(File.ReadAllText(brand));
    var logo = (DrawingImage)dict["Logo"];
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
});
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();

static byte[] Render(DrawingImage img, int size)
{
    var visual = new DrawingVisual();
    using (var dc = visual.RenderOpen())
    {
        // small sizes: use the full canvas; larger sizes keep a 1/32 margin
        double pad = size <= 24 ? 0 : size / 32.0;
        dc.DrawImage(img, new Rect(pad, pad, size - 2 * pad, size - 2 * pad));
    }
    var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
    bmp.Render(visual);
    var enc = new PngBitmapEncoder();
    enc.Frames.Add(BitmapFrame.Create(bmp));
    using var ms = new MemoryStream();
    enc.Save(ms);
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
