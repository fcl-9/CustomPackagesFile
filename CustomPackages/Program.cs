using System.Text.Json;

static void Main(string[] args)
{
    // Example usage:
    // CreatePackage("assets");
    // var idxJson = File.ReadAllText(INDEX_PATH);
    // var entries = JsonSerializer.Deserialize<List<EntryInfo>>(idxJson);
    // var data = ReadFileFromPackage(entries[0]);
    // Console.WriteLine($"First file length: {data.Length}");

    if (args.Length == 0)
    {
        Console.WriteLine("Usage: packtool create <folder> | read <indexEntryPath>");
        return;
    }

    if (args[0] == "create" && args.Length >= 2)
    {
        PackTool.CreatePackage(args[1]);
    }
    else if (args[0] == "read")
    {
        var idxJson = File.ReadAllText(PackTool.INDEX_PATH);
        var entries = JsonSerializer.Deserialize<List<EntryInfo>>(idxJson);
        var e = entries[0]; // demo: first
        var data = PackTool.ReadFileFromPackage(e);
        Console.WriteLine($"First file size (decrypted): {data.Length}");
    }
    else
    {
        Console.WriteLine("Invalid args.");
    }
}