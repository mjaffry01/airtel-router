using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

record DeviceIdentity(string Make, string Model, string Type, string MacVendor, string Confidence);

sealed class VendorRegistry
{
    // Small verified public OUI examples; never a list of individual devices.
    readonly Dictionary<string,string> assignments = new(StringComparer.OrdinalIgnoreCase)
    {
        ["900917"] = "Far-sighted mobile",
        ["D4A365"] = "Xiaomi Communications Co Ltd",
        ["78AF08"] = "Intel Corporate",
        ["143375"] = "Zyxel Communications Corporation"
    };
    static readonly (string File, string Url)[] Sources =
    {
        ("oui.csv", "https://standards-oui.ieee.org/oui/oui.csv"),
        ("mam.csv", "https://standards-oui.ieee.org/oui28/mam.csv"),
        ("oui36.csv", "https://standards-oui.ieee.org/oui36/oui36.csv")
    };
    static string DataDir => Path.Combine(Environment.CurrentDirectory, "vendor-data");
    public int Count => assignments.Count;

    public static VendorRegistry Load()
    {
        var registry = new VendorRegistry();
        foreach (var source in Sources)
        {
            var path = Path.Combine(DataDir, source.File);
            if (!File.Exists(path)) continue;
            try { using var reader = File.OpenText(path); registry.Import(reader); }
            catch (Exception ex) { Console.WriteLine($"Could not read {source.File}: {ex.Message}"); }
        }
        return registry;
    }

    public int Import(TextReader reader)
    {
        using var parser = new TextFieldParser(reader);
        parser.SetDelimiters(",");
        parser.HasFieldsEnclosedInQuotes = true;
        var headers = parser.ReadFields() ?? Array.Empty<string>();
        if (headers.Length < 3 || headers[1] != "Assignment" || headers[2] != "Organization Name") throw new FormatException("Not an IEEE assignment CSV.");
        var found = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        while (!parser.EndOfData)
        {
            var row = parser.ReadFields();
            if (row is null || row.Length < 3) continue;
            string key = row[1].Trim().ToUpperInvariant(), vendor = row[2].Trim();
            if (Regex.IsMatch(key, "^(?:[0-9A-F]{6}|[0-9A-F]{7}|[0-9A-F]{9})$") && vendor.Length > 0)
                found[key] = vendor;
        }
        if (found.Count == 0) throw new FormatException("No valid assignments in CSV.");
        foreach (var row in found) assignments[row.Key] = row.Value;
        return found.Count;
    }

    public string Lookup(string? mac)
    {
        var hex = (mac ?? "").Replace(":", "").Replace("-", "").Trim().ToUpperInvariant();
        if (!Regex.IsMatch(hex, "^[0-9A-F]{12}$") || hex == "000000000000") return "Unavailable";
        var first = Convert.ToInt32(hex[..2],16);
        if ((first & 1) != 0) return "Not a unicast MAC";
        if ((first & 2) != 0) return "Private/randomized or local MAC";
        foreach (var length in new[] { 9, 7, 6 })
            if (assignments.TryGetValue(hex[..length], out var vendor))
                return vendor.Contains("IEEE REGISTRATION AUTHORITY", StringComparison.OrdinalIgnoreCase) ? "Registry suballocation; update registry" : vendor;
        return "Unknown (registry no match)";
    }

    public async Task RefreshInteractive()
    {
        Console.WriteLine($"Local vendor database has {Count:N0} assignments. Files: {DataDir}");
        Console.WriteLine("1. Download public IEEE MA-L/MA-M/MA-S CSV registries (no device data transmitted)\n2. Import IEEE CSV from a local file\n0. Cancel");
        Console.Write("Choose: ");
        var choice = Console.ReadLine();
        if (choice is not ("1" or "2")) return;
        Directory.CreateDirectory(DataDir);
        if (choice == "2")
        {
            Console.Write("Path to IEEE oui.csv, mam.csv or oui36.csv: ");
            var path = (Console.ReadLine() ?? "").Trim().Trim('"');
            var name = Path.GetFileName(path).ToLowerInvariant();
            if (!Sources.Any(s => s.File == name)) { Console.WriteLine("Import requires one of the three standard CSV filenames."); return; }
            var data = await File.ReadAllTextAsync(path, Encoding.UTF8);
            var count = Import(new StringReader(data));
            await File.WriteAllTextAsync(Path.Combine(DataDir,name),data,Encoding.UTF8);
            Console.WriteLine($"Imported {count:N0} assignments. Total: {Count:N0}.");
            return;
        }
        var marker = Path.Combine(DataDir,".last-refresh-attempt");
        if (File.Exists(marker) && File.GetLastWriteTimeUtc(marker) > DateTime.UtcNow.AddDays(-1))
        { Console.WriteLine("IEEE download already attempted within 24 hours. Use cached data or local import."); return; }
        Console.Write("Download the three public registry files? [y/N]: ");
        if (!string.Equals(Console.ReadLine(),"y",StringComparison.OrdinalIgnoreCase)) return;
        await File.WriteAllTextAsync(marker,DateTime.UtcNow.ToString("O"));
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(40), MaxResponseContentBufferSize = 20 * 1024 * 1024 };
        foreach (var source in Sources)
        {
            try
            {
                var csv = await http.GetStringAsync(source.Url);
                int count = Import(new StringReader(csv));
                var path = Path.Combine(DataDir,source.File);
                var temp = path + ".tmp";
                await File.WriteAllTextAsync(temp,csv,Encoding.UTF8);
                File.Move(temp,path,true);
                Console.WriteLine($"{source.File}: {count:N0} assignments loaded.");
            }
            catch (Exception ex) { Console.WriteLine($"{source.File}: unavailable ({ex.Message}); keeping previous matches."); }
        }
        Console.WriteLine($"Active registry: {Count:N0} assignments.");
    }

    public DeviceIdentity Identify(string? hostname, string? mac)
    {
        var vendor = Lookup(mac);
        var name = (hostname ?? "").Split('.')[0].Trim().ToLowerInvariant();
        var key = Regex.Replace(name,"[^a-z0-9]","");
        // Hostnames are self-reported or user-editable; even exact names are likely, not proof.
        if (key == "pococ71") return new("POCO / Xiaomi","C71","Smartphone",vendor,"Likely (hostname)");
        if (key is "v2414" or "vivov2414") return new("Vivo","Y18i (V2414)","Smartphone",vendor,"Likely (model code)");
        if (key is "v2310" or "vivov2310") return new("Vivo","V2310","Smartphone",vendor,"Likely (model code)");
        if (key.Contains("x1carbon")) return new("Lenovo","ThinkPad X1 Carbon","Laptop",vendor,"Likely (hostname)");
        if (key.StartsWith("iphone")) return new("Apple","Unknown","Smartphone",vendor,"Likely (hostname)");
        if (key.StartsWith("ipad")) return new("Apple","Unknown","Tablet",vendor,"Likely (hostname)");
        if (key.Contains("macbook")) return new("Apple","MacBook (variant unknown)","Laptop",vendor,"Likely (hostname)");
        if (key.StartsWith("poco") || key.StartsWith("redmi") || key.StartsWith("xiaomi")) return new("Xiaomi / POCO","Unknown","Unknown",vendor,"Likely (hostname)");
        if (key.StartsWith("vivo")) return new("Vivo","Unknown","Unknown",vendor,"Likely (hostname)");
        if (key.StartsWith("samsung") || key.StartsWith("galaxy")) return new("Samsung","Unknown","Unknown",vendor,"Likely (hostname)");
        if (key.StartsWith("thinkpad") || key.StartsWith("lenovo")) return new("Lenovo","Unknown","Unknown",vendor,"Likely (hostname)");
        if (vendor.Contains("Xiaomi", StringComparison.OrdinalIgnoreCase))
            return new("Xiaomi / POCO (possible)","Unknown","Unknown",vendor,"MAC assignment only; model unconfirmed");
        if (vendor.Contains("Zyxel", StringComparison.OrdinalIgnoreCase))
            return new("Zyxel (possible)","Unknown","Unknown",vendor,"MAC assignment only; device unconfirmed");
        var vendorKnown = vendor is not ("Unavailable" or "Not a unicast MAC" or "Private/randomized or local MAC" or "Registry suballocation; update registry" or "Unknown (registry no match)");
        return new("Unknown","Unknown","Unknown",vendor,vendorKnown ? "MAC vendor only; device make not confirmed" : "Unidentified");
    }

    public static void SelfTest()
    {
        var r = new VendorRegistry();
        const string fixture = "Registry,Assignment,Organization Name,Organization Address\nMA-L,001122,Base Company,Example\nMA-M,0011223,Medium Company,Example\nMA-S,001122334,\"Small, Inc.\",Example\n";
        if (r.Import(new StringReader(fixture)) != 3 || r.Lookup("00:11:22:33:44:55") != "Small, Inc." || r.Lookup("00:11:22:3F:00:00") != "Medium Company" || r.Lookup("00:11:22:AA:00:00") != "Base Company") throw new Exception("IEEE longest-prefix lookup");
        if (!r.Lookup("02:11:22:33:44:55").Contains("Private") || r.Lookup("not a MAC") != "Unavailable") throw new Exception("Private/invalid MAC handling");
        if (r.Identify("V2414","02:AA:BB:CC:DD:EE").Make != "Vivo" || r.Identify("X1Carbon","78:AF:08:00:00:01").Make != "Lenovo" || r.Identify("X1Carbon","78:AF:08:00:00:01").MacVendor != "Intel Corporate" || r.Identify("unknown", "78:AF:08:00:00:01").Make != "Unknown") throw new Exception("Device identification");
        if (r.Identify("", "D4:A3:65:00:00:01").Make != "Xiaomi / POCO (possible)" || r.Identify("", "14:33:75:00:00:01").Make != "Zyxel (possible)" || r.Identify("", "C6:00:00:00:00:01").Make != "Unknown") throw new Exception("MAC estimates and privacy");
    }
}
