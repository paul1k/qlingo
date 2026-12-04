// Regenerates Resources/AppIcon.ico from AppIcon.cs.
// Usage (from the repository root): dotnet run --project tools/GenerateAppIcon [-- <preview folder>]
// With a preview folder, also writes icon-<size>.png for every size, to compare with the design.
using System.Drawing.Imaging;
using QLingo;

var root = FindRepoRoot();
var ico = Path.Combine(root, "Resources", "AppIcon.ico");
using (var file = File.Create(ico))
    AppIcon.WriteIco(file);
Console.WriteLine($"Written {Path.GetRelativePath(root, ico)} ({string.Join(", ", AppIcon.IcoSizes)} px)");

if (args.Length > 0)
{
    Directory.CreateDirectory(args[0]);
    foreach (var size in AppIcon.IcoSizes)
    {
        using var bmp = AppIcon.Render(size);
        bmp.Save(Path.Combine(args[0], $"icon-{size}.png"), ImageFormat.Png);
    }
    Console.WriteLine($"Previews in {args[0]}");
}

// Walks up from the working directory to the folder that holds qLingo.csproj.
static string FindRepoRoot()
{
    for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "qLingo.csproj")))
            return dir.FullName;
    }
    throw new InvalidOperationException("Run it from inside the repository.");
}
