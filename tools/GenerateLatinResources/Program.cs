// Regenerates Resources/Strings.be-Latn.resx from Resources/Strings.be.resx.
// Usage (from the repository root): dotnet run --project tools/GenerateLatinResources [-- <repo root>]
using System.Xml.Linq;
using QLingo;

var root = args.Length > 0 ? args[0] : FindRepoRoot();
var source = Path.Combine(root, "Resources", "Strings.be.resx");
var target = Path.Combine(root, "Resources", "Strings.be-Latn.resx");

// Values kept as they are: they are meant to show both scripts.
var keep = new HashSet<string> { "Lang_be_Latn" };

var doc = XDocument.Load(source);
int count = 0;
foreach (var data in doc.Root!.Elements("data"))
{
    var name = (string)data.Attribute("name")!;
    var value = data.Element("value");
    if (value is null || keep.Contains(name)) continue;
    value.Value = BelarusianLatin.Transliterate(value.Value);
    count++;
}

doc.Save(target);
Console.WriteLine($"{count} strings transliterated: {Path.GetRelativePath(root, source)} -> {Path.GetRelativePath(root, target)}");

// Walks up from the working directory to the folder that holds qLingo.csproj.
static string FindRepoRoot()
{
    for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "qLingo.csproj")))
            return dir.FullName;
    }
    throw new InvalidOperationException("qLingo.csproj not found; pass the repository root as an argument.");
}
