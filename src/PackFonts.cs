using System.IO;
using System.Resources;
using System.IO.Compression;
using System.Reflection;

// Build-time only. WPF discovers typefaces by their lower-case resource paths.
// Source: https://fonts.google.com/specimen/Exo+2 (see Fonts/LICENSE.txt).
internal static class PackFonts
{
    private static readonly string[] files = { "Exo2-Regular.ttf", "Exo2-Medium.ttf", "Exo2-SemiBold.ttf", "LICENSE.txt" };

    // Recover exact font bytes for a clean build without keeping a second font bundle.
    public static void Main(string[] args)
    {
        if (args.Length == 1)
        {
            Directory.CreateDirectory("Fonts");
            var app = Assembly.ReflectionOnlyLoad(File.ReadAllBytes(args[0]));
            using (var stream = app.GetManifestResourceStream("Talk-To.g.resources"))
            using (var reader = new ResourceReader(stream))
            using (var resources = new ResourceSet(reader))
                foreach (string file in files)
                {
                    string path = Path.Combine("Fonts", file);
                    if (File.Exists(path)) continue;
                    using (var input = (Stream)resources.GetObject("fonts/" + file.ToLowerInvariant()))
                    using (var output = File.Open(path, FileMode.CreateNew, FileAccess.Write))
                        input.CopyTo(output);
                }
            return;
        }
        foreach (var name in new[] { "Talk-To.ico", "Glyph.ico", "Tray.ico", "Window.xaml" })
            using (var input = File.OpenRead(name))
            using (var packed = new GZipStream(File.Create(name + ".gz"), CompressionLevel.Optimal))
                input.CopyTo(packed);
        using (var resources = new ResourceWriter("Fonts.resources"))
        {
            foreach (string file in files)
                resources.AddResource("fonts/" + file.ToLowerInvariant(), File.OpenRead(Path.Combine("Fonts",file)), true);
        }
    }
}
