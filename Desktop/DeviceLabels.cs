using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;

sealed record SavedDeviceLabel(string Mac, string Name, string Make, string Model, string Type);
sealed record DeviceDisplay(string Name, string Make, string Model, string Type, string MacVendor, string Confidence);

sealed class DeviceLabelStore
{
    readonly bool demo;
    List<SavedDeviceLabel> labels = new();
    public string? LoadError { get; }
    static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AirtelRouterConsole", "device-labels.json");
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public DeviceLabelStore(bool demoMode)
    {
        demo = demoMode;
        if (demo || !File.Exists(FilePath)) return;
        try { labels = Decode(File.ReadAllText(FilePath)); }
        catch (Exception ex) { LoadError = ex.Message; }
    }
    static List<SavedDeviceLabel> Decode(string json)
    {
        var data = JsonSerializer.Deserialize<List<SavedDeviceLabel>>(json, Options)
            ?? throw new InvalidDataException("Invalid device labels file.");
        if (data.Any(x => x is null || Program.NormalizeDeviceMac(x.Mac) != x.Mac ||
            string.IsNullOrWhiteSpace(x.Name) || string.IsNullOrWhiteSpace(x.Make) || x.Model is null || x.Type is null)
            || data.Select(x => x.Mac).Distinct(StringComparer.OrdinalIgnoreCase).Count() != data.Count)
            throw new InvalidDataException("Device labels contain invalid or duplicate entries.");
        return data;
    }
    public SavedDeviceLabel? Find(string? mac)
    {
        var key = Program.NormalizeDeviceMac(mac);
        return key == null ? null : labels.Find(x => x.Mac == key);
    }
    public void Put(string rawMac, SavedDeviceLabel? label)
    {
        if (LoadError != null) throw new InvalidOperationException("Existing labels could not be read. No changes were saved.");
        var mac = Program.NormalizeDeviceMac(rawMac) ?? throw new ArgumentException("Invalid MAC.");
        var next = labels.Where(x => x.Mac != mac).ToList();
        if (label != null)
        {
            if (string.IsNullOrWhiteSpace(label.Name) || string.IsNullOrWhiteSpace(label.Make))
                throw new ArgumentException("Enter a verified name and manufacturer.");
            next.Add(label with { Mac = mac });
        }
        if (!demo)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(next, Options));
            File.Move(temp, FilePath, true);
        }
        labels = next;
    }
    public DeviceDisplay Describe(Device d, VendorRegistry registry, bool isGateway)
    {
        var id = registry.Identify(d.Name, d.MAC);
        if (Find(d.MAC) is SavedDeviceLabel saved)
            return new(saved.Name, saved.Make, string.IsNullOrWhiteSpace(saved.Model) ? "Unknown" : saved.Model,
                string.IsNullOrWhiteSpace(saved.Type) ? "Unknown" : saved.Type, id.MacVendor, "User verified; recheck MAC before controls");
        var name = string.IsNullOrWhiteSpace(d.Name) || d.Name == d.IP ||
            d.Name.StartsWith("unknown", StringComparison.OrdinalIgnoreCase) ? "Unknown device" : d.Name;
        if (isGateway)
            return new(name == "Unknown device" ? "Router gateway" : name, id.Make, id.Model, "Router", id.MacVendor,
                id.Confidence);
        return new(name, id.Make, id.Model, id.Type, id.MacVendor, id.Confidence);
    }
    public static void SelfTest()
    {
        var store = new DeviceLabelStore(true);
        var d = new Device("192.0.2.2", "02-aa-bb-cc-dd-ee", "", "Simulated", "");
        var registry = new VendorRegistry();
        if (store.Describe(d, registry, false).Name != "Unknown device") throw new Exception("Unknown label.");
        var label = new SavedDeviceLabel("02:AA:BB:CC:DD:EE", "Example phone", "Example make", "Example model", "Smartphone");
        store.Put(d.MAC, label);
        if (store.Describe(d, registry, false).Make != label.Make || store.Find("02:AA:BB:CC:DD:EF") != null ||
            Decode(JsonSerializer.Serialize(new[] { label }, Options)).Single() != label)
            throw new Exception("Device label matching or round-trip.");
        store.Put(d.MAC, null);
        if (store.Find(d.MAC) != null) throw new Exception("Device label removal.");
    }
}

static class DeviceLabelEditor
{
    public static bool Edit(IWin32Window owner, Device d, DeviceDisplay display, DeviceLabelStore store)
    {
        if (Program.NormalizeDeviceMac(d.MAC) is not string normalized) return false;
        if (store.LoadError != null)
        {
            MessageBox.Show(owner, "Saved device labels could not be loaded. Editing is disabled to protect them.\n" + store.LoadError);
            return false;
        }
        var previous = store.Find(normalized);
        using var form = new Form { Text="Verify device identity", StartPosition=FormStartPosition.CenterParent,
            ClientSize=new Size(620,390), MinimumSize=new Size(580,400), MinimizeBox=false, MaximizeBox=false,
            Font=new Font("Segoe UI",10F), AutoScaleMode=AutoScaleMode.Dpi };
        var layout = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=2, RowCount=8, Padding=new Padding(14) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,140)); layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var heights = new float[] { 50,40,40,40,40,65,48,38 };
        foreach (var height in heights) layout.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
        form.Controls.Add(layout);
        void Full(Control c, int row) { c.Dock=DockStyle.Fill; layout.Controls.Add(c,0,row); layout.SetColumnSpan(c,2); }
        void Field(string title, Control c, int row)
        {
            layout.Controls.Add(new Label {Text=title,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,row);
            c.Dock=DockStyle.Fill; layout.Controls.Add(c,1,row);
        }
        static string Known(string value) => value.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase) ? "" : value;
        Full(new Label { Text=$"IP: {d.IP}   |   MAC: {normalized}\nCheck this Wi-Fi MAC on the actual device or in the router.", ForeColor=Color.DimGray },0);
        var name = new TextBox { MaxLength=120, Text=Known(display.Name) };
        var make = new TextBox { MaxLength=120, Text=Known(display.Make).Replace(" (possible)","") };
        var model = new TextBox { MaxLength=120, Text=Known(display.Model) };
        var type = new ComboBox { DropDownStyle=ComboBoxStyle.DropDown, MaxLength=80, Text=Known(display.Type) };
        type.Items.AddRange(new object[] {"Smartphone","Tablet","Laptop","Desktop","Router","Smart TV","Other"});
        Field("Device name",name,1); Field("Manufacturer",make,2); Field("Model (optional)",model,3); Field("Type (optional)",type,4);
        var verified = new CheckBox { Text="I checked the device's Wi-Fi MAC and confirmed these details. A private MAC may change.", AutoSize=false };
        Full(verified,5);
        var buttons = new FlowLayoutPanel { FlowDirection=FlowDirection.LeftToRight, WrapContents=false };
        var save = new Button { Text="Save verified label", AutoSize=true, Enabled=false };
        var remove = new Button { Text="Forget label", AutoSize=true, Enabled=previous!=null };
        var cancel = new Button { Text="Cancel", AutoSize=true, DialogResult=DialogResult.Cancel };
        buttons.Controls.AddRange(new Control[]{save, remove, cancel}); Full(buttons,6);
        Full(new Label { Text="Saved only on this Windows account; no router changes are made.", ForeColor=Color.DimGray },7);
        verified.CheckedChanged += (_,_)=>save.Enabled=verified.Checked;
        save.Click += (_,_) =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(make.Text)) { MessageBox.Show(form,"Enter the confirmed name and manufacturer."); return; }
            try { store.Put(normalized,new SavedDeviceLabel(normalized,name.Text.Trim(),make.Text.Trim(),model.Text.Trim(),type.Text.Trim())); form.DialogResult=DialogResult.OK; }
            catch(Exception ex) { MessageBox.Show(form,ex.Message,"Could not save"); }
        };
        remove.Click += (_,_) =>
        {
            if (MessageBox.Show(form,"Forget this saved identity? No family rules will be changed.","Forget label",MessageBoxButtons.YesNo)!=DialogResult.Yes) return;
            try { store.Put(normalized,null); form.DialogResult=DialogResult.OK; }
            catch(Exception ex) { MessageBox.Show(form,ex.Message,"Could not remove"); }
        };
        form.CancelButton=cancel;
        return form.ShowDialog(owner)==DialogResult.OK;
    }
}
