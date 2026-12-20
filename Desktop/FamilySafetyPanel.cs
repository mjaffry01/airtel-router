using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;

sealed record FamilyProfile(Guid Id, string Nickname, string DeviceName, string Platform, string Mac,
    int DailyMinutes, bool Bedtime, string BedtimeStart, string BedtimeEnd, string Channels,
    bool LimitsConfirmed, bool ChannelsConfirmed, bool RouterConfirmed)
{
    public override string ToString() => $"{Nickname} - {DeviceName}";
}

static class FamilyProfileStore
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    static string PathName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AirtelRouterConsole", "family-profiles.json");
    public static List<FamilyProfile> Load() => File.Exists(PathName) ? Decode(File.ReadAllText(PathName)) : new();
    static List<FamilyProfile> Decode(string json) => JsonSerializer.Deserialize<List<FamilyProfile>>(json, Options) ?? throw new InvalidDataException("Invalid profile file.");
    public static void Save(List<FamilyProfile> profiles)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        var temp = PathName + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(profiles, Options));
        File.Move(temp, PathName, true);
    }
    public static void SelfTest()
    {
        var p = new FamilyProfile(Guid.NewGuid(), "Example", "Test phone", "Android", "02:00:00:00:00:04", 90, true, "21:00", "07:00", "example channel", false, false, false);
        if (Decode(JsonSerializer.Serialize(new[] { p }, Options)).Single() != p) throw new Exception("Family profile round-trip failed.");
    }
}

sealed class FamilySafetyPanel : UserControl
{
    readonly bool demo;
    readonly Func<List<Device>> devices;
    readonly Func<Device,DeviceDisplay> describe;
    readonly Action<IWin32Window,Device> verifyIdentity;
    readonly Action<string> openUrl;
    readonly Action openRouter;
    readonly Func<bool,string,Task> access;
    List<FamilyProfile> profiles = new();
    readonly ListBox list = new() { Dock=DockStyle.Fill, IntegralHeight=false };
    readonly TextBox nickname = new(), deviceName = new(), mac = new(), channels = new() { Multiline=true, ScrollBars=ScrollBars.Vertical };
    readonly ComboBox platform = new() { DropDownStyle=ComboBoxStyle.DropDownList };
    readonly NumericUpDown minutes = new() { Minimum=0, Maximum=1440, Increment=15, Width=100 };
    readonly CheckBox bedtime = new() { Text="Plan downtime", AutoSize=true };
    readonly DateTimePicker start = new() { Format=DateTimePickerFormat.Custom, CustomFormat="HH:mm", ShowUpDown=true, Width=90 }, end = new() { Format=DateTimePickerFormat.Custom, CustomFormat="HH:mm", ShowUpDown=true, Width=90 };
    readonly Label status = new() { AutoSize=true, ForeColor=Color.FromArgb(0,113,108) };
    Guid? selected;
    bool loading, readFailed;

    public FamilySafetyPanel(bool demo, Func<List<Device>> devices, Func<Device,DeviceDisplay> describe, Action<IWin32Window,Device> verifyIdentity, Action<string> openUrl, Action openRouter, Func<bool,string,Task> access)
    {
        this.demo=demo; this.devices=devices; this.describe=describe; this.verifyIdentity=verifyIdentity; this.openUrl=openUrl; this.openRouter=openRouter; this.access=access;
        Dock=DockStyle.Fill; Font=new Font("Segoe UI",10F); BackColor=Color.White;
        platform.Items.AddRange(new object[]{"Android", "iPad / iPhone", "Other / not confirmed"});
        var layout=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=2, RowCount=1 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,275)); layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); Controls.Add(layout);
        var left=new TableLayoutPanel { Dock=DockStyle.Fill, RowCount=4, ColumnCount=1, Padding=new Padding(4,4,12,4) };
        left.RowStyles.Add(new RowStyle(SizeType.Absolute,38)); left.RowStyles.Add(new RowStyle(SizeType.Percent,100)); left.RowStyles.Add(new RowStyle(SizeType.Absolute,48)); left.RowStyles.Add(new RowStyle(SizeType.Absolute,65));
        left.Controls.Add(Title("Family devices"),0,0); left.Controls.Add(list,0,1);
        left.Controls.Add(Bar(Btn("New profile",NewProfile),Btn("Delete",DeleteProfile)),0,2);
        left.Controls.Add(new Label { Text=demo?"Demo: profiles are not saved.":"Profiles stay on this Windows account. Use nicknames; no credentials or history are stored.", Dock=DockStyle.Fill, ForeColor=Color.DimGray },0,3);
        layout.Controls.Add(left,0,0);
        var scroll=new Panel { Dock=DockStyle.Fill, AutoScroll=true, Padding=new Padding(12,0,12,6) }; layout.Controls.Add(scroll,1,0);
        var form=new TableLayoutPanel { Dock=DockStyle.Top, AutoSize=true, AutoSizeMode=AutoSizeMode.GrowAndShrink, ColumnCount=2, GrowStyle=TableLayoutPanelGrowStyle.AddRows };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,185)); form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); scroll.Controls.Add(form);
        void Full(Control c,int h=40) { int r=form.RowCount++; form.RowStyles.Add(new RowStyle(SizeType.Absolute,h)); c.Dock=DockStyle.Fill; form.Controls.Add(c,0,r); form.SetColumnSpan(c,2); }
        void Row(string label,Control c,int h=38) { int r=form.RowCount++; form.RowStyles.Add(new RowStyle(SizeType.Absolute,h)); form.Controls.Add(new Label {Text=label, Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,r); c.Dock=DockStyle.Fill; form.Controls.Add(c,1,r); }
        Full(Title("Parent controls - policy planner"),42);
        Full(Note("Save a plan, apply it in the official controls, then record that you checked it. This dashboard does not enforce rules or read children's activity automatically."),52);
        Row("Child nickname",nickname); Row("Device name",deviceName); Row("Device type",platform); Row("Wi-Fi MAC (optional)",mac);
        Full(Bar(Btn("Assign discovered device",AssignDevice),Btn("Save profile",SaveProfile)),44);
        Full(Title("Screen time & bedtime"),38); Row("Daily minutes (0 = unset)",Bar(minutes)); Row("Downtime, local time",Bar(bedtime,start,new Label {Text="to",AutoSize=true,Margin=new Padding(3,8,3,0)},end));
        Full(Bar(Btn("Family Link limits",()=>openUrl("https://support.google.com/families/answer/7103340")),Btn("Apple Screen Time",()=>openUrl("https://support.apple.com/en-in/108806"))),44);
        Full(Bar(Btn("Get Family Link app",()=>openUrl("https://play.google.com/store/apps/details?id=com.google.android.apps.kids.familylink")),Btn("Review Android app activity",()=>openUrl("https://support.google.com/families/answer/7103028"))),44);
        Full(Title("YouTube supervision"),38); Row("Channels to block\n(one per line)",channels,92);
        Full(Bar(Btn("Block channels guide",()=>openUrl("https://support.google.com/youtube/answer/13887963")),Btn("Review watch history guide",()=>openUrl("https://support.google.com/families/answer/10495678"))),44);
        Full(Note("Channel blocks require a supervised account. To review watch history, use the child's signed-in device. A router cannot reveal exact encrypted videos."),49);
        Full(Title("Router internet access"),38);
        Full(Bar(Btn("Prepare block",async()=>await RouterAction(true)),Btn("Prepare unblock",async()=>await RouterAction(false)),Btn("Open router schedules",()=>{if(!demo)openRouter();})),44);
        Full(Note("Verify the currently assigned network MAC in the router. Router blocks affect Wi-Fi internet access only, not mobile data or offline apps."),48);
        Full(Title("Manual verification"),36);
        Full(Bar(Btn("Confirm time limits",()=>Confirm(0)),Btn("Confirm channel rules",()=>Confirm(1)),Btn("Confirm router rule",()=>Confirm(2))),44);
        Full(status,57);
        list.SelectedIndexChanged += (_,_)=>{if(!loading && list.SelectedItem is FamilyProfile p) LoadProfile(p);};
        void DraftChanged(object? sender,EventArgs e){if(!loading)status.Text="Draft edited - save before applying or confirming your plan.";}
        nickname.TextChanged+=DraftChanged;deviceName.TextChanged+=DraftChanged;mac.TextChanged+=DraftChanged;channels.TextChanged+=DraftChanged;platform.SelectedIndexChanged+=DraftChanged;minutes.ValueChanged+=DraftChanged;bedtime.CheckedChanged+=DraftChanged;start.ValueChanged+=DraftChanged;end.ValueChanged+=DraftChanged;
        try { if (!demo) profiles=FamilyProfileStore.Load(); }
        catch(Exception ex) {readFailed=true; MessageBox.Show("Unable to read family profiles. Saving is disabled to protect existing data.\n"+ex.Message);}
        RefreshList(null); NewProfile();
    }

    static Label Title(string value)=>new(){Text=value,Font=new Font("Segoe UI Semibold",14F),ForeColor=Color.FromArgb(23,37,56),TextAlign=ContentAlignment.MiddleLeft};
    static Label Note(string value)=>new(){Text=value,ForeColor=Color.DimGray,Padding=new Padding(0,4,0,0)};
    static Button Btn(string text,Action act) { var b=new Button {Text=text,AutoSize=true,Height=32,Padding=new Padding(5,0,5,0),FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=Color.FromArgb(0,90,86)}; b.Click+=(_,_)=>act(); return b; }
    static FlowLayoutPanel Bar(params Control[] controls) { var p=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true,Margin=new Padding(0)}; p.Controls.AddRange(controls); return p; }
    void RefreshList(Guid? id) { loading=true; list.Items.Clear(); foreach(var p in profiles) list.Items.Add(p); list.SelectedItem=profiles.FirstOrDefault(p=>p.Id==id); loading=false; }
    void NewProfile() { selected=null; loading=true; list.ClearSelected(); loading=false; nickname.Clear(); deviceName.Clear(); mac.Clear(); channels.Clear(); platform.SelectedIndex=2; minutes.Value=0; bedtime.Checked=false; start.Value=DateTime.Today.AddHours(21); end.Value=DateTime.Today.AddHours(7); status.Text="New profile - no rules applied."; }
    void LoadProfile(FamilyProfile p) { selected=p.Id; nickname.Text=p.Nickname; deviceName.Text=p.DeviceName; mac.Text=p.Mac; platform.SelectedItem=p.Platform; minutes.Value=Math.Clamp(p.DailyMinutes,0,1440); bedtime.Checked=p.Bedtime; if(DateTime.TryParse(p.BedtimeStart,out var s))start.Value=s; if(DateTime.TryParse(p.BedtimeEnd,out var e))end.Value=e; channels.Text=p.Channels; ShowStatus(p); }
    void ShowStatus(FamilyProfile p) { status.Text=$"Last manual check: time limits {(p.LimitsConfirmed?"confirmed":"not confirmed")} | channel rules {(p.ChannelsConfirmed?"confirmed":"not confirmed")}\nRouter: {(p.RouterConfirmed?"checked by you":"not confirmed")} - not live device status."; }
    FamilyProfile? Draft()
    {
        if(string.IsNullOrWhiteSpace(nickname.Text)||string.IsNullOrWhiteSpace(deviceName.Text)) {MessageBox.Show("Enter a nickname and device name.");return null;}
        string normalized=Program.NormalizeDeviceMac(mac.Text)??"";
        if(mac.Text.Trim().Length>0 && normalized.Length==0){MessageBox.Show("Enter a valid MAC or leave it blank.");return null;}
        if(bedtime.Checked&&start.Value.ToString("HH:mm")==end.Value.ToString("HH:mm")){MessageBox.Show("Downtime start and end must differ.");return null;}
        var p=new FamilyProfile(selected??Guid.NewGuid(),nickname.Text.Trim(),deviceName.Text.Trim(),platform.Text,normalized,(int)minutes.Value,bedtime.Checked,start.Value.ToString("HH:mm"),end.Value.ToString("HH:mm"),channels.Text.Trim(),false,false,false);
        var old=profiles.Find(x=>x.Id==p.Id);
        if(old!=null && old with {LimitsConfirmed=false,ChannelsConfirmed=false,RouterConfirmed=false} == p) p=old;
        return p;
    }
    bool Commit(List<FamilyProfile> next,Guid? id) { if(readFailed)return false; try {if(!demo)FamilyProfileStore.Save(next); profiles=next;RefreshList(id);return true;}catch(Exception ex){MessageBox.Show("Unable to save: "+ex.Message);return false;} }
    bool SaveDraft(FamilyProfile p) {var next=profiles.Where(x=>x.Id!=p.Id).Append(p).ToList(); if(!Commit(next,p.Id))return false;LoadProfile(p);return true;}
    void SaveProfile() {if(Draft() is FamilyProfile p)SaveDraft(p);}
    void DeleteProfile() {if(selected is not Guid id)return; if(MessageBox.Show("Delete this local profile? This will not remove any actual parental rules.","Delete profile",MessageBoxButtons.YesNo)!=DialogResult.Yes)return; if(Commit(profiles.Where(x=>x.Id!=id).ToList(),null))NewProfile();}
    void Confirm(int which) {if(Draft() is not FamilyProfile p)return; if(MessageBox.Show("Have you actually applied and tested this rule in the official controls? This only records your manual confirmation; it does not apply a rule.","Record manual verification",MessageBoxButtons.YesNo)!=DialogResult.Yes)return; p=which switch{0=>p with {LimitsConfirmed=true},1=>p with {ChannelsConfirmed=true},_=>p with {RouterConfirmed=true}}; SaveDraft(p);}
    async Task RouterAction(bool deny) {if(demo){MessageBox.Show("Demo mode: no router actions.");return;}if(Draft() is not FamilyProfile p)return;if(p.Mac.Length==0){MessageBox.Show("Assign and verify the device MAC first.");return;}await access(deny,p.Mac);}
    void AssignDevice()
    {
        var choices=devices().Where(d=>Program.NormalizeDeviceMac(d.MAC)!=null).ToList();
        if(choices.Count==0){MessageBox.Show("Discover devices first in the Devices tab to assign a MAC.");return;}
        using var dialog=new Form {Text="Choose and verify a device",StartPosition=FormStartPosition.CenterParent,
            ClientSize=new Size(1180,480), MinimumSize=new Size(850,360), MinimizeBox=false,
            Font=new Font("Segoe UI",10F),AutoScaleMode=AutoScaleMode.Dpi};
        var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(12)};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,56));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
        dialog.Controls.Add(layout);
        layout.Controls.Add(new Label {Text="Select a device. Detected makes and models are estimates; verify the Wi-Fi MAC on the actual device or router before assigning controls.",Dock=DockStyle.Fill,ForeColor=Color.DimGray},0,0);
        var items=new DataGridView {Dock=DockStyle.Fill,ReadOnly=true,MultiSelect=false,AllowUserToAddRows=false,
            AllowUserToDeleteRows=false,AllowUserToResizeRows=false,RowHeadersVisible=false,
            SelectionMode=DataGridViewSelectionMode.FullRowSelect,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None,
            BackgroundColor=Color.White,ColumnHeadersHeight=36};
        items.RowTemplate.Height=32;
        foreach(var (heading,width) in new[]{("Device name",170),("Make / manufacturer",175),("Model",150),("Type",100),
            ("IP address",120),("MAC address",155),("MAC vendor",190),("Confidence",245)})
        {
            var col=items.Columns.Add(heading,heading);
            items.Columns[col].Width=width; items.Columns[col].SortMode=DataGridViewColumnSortMode.Automatic;
        }
        layout.Controls.Add(items,0,1);
        var details=new Label {Dock=DockStyle.Fill,ForeColor=Color.FromArgb(23,37,56),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
        layout.Controls.Add(details,0,2);
        var assign=new Button {Text="Assign selected device",AutoSize=true,Enabled=false};
        var verify=new Button {Text="Verify name & make",AutoSize=true,Enabled=false};
        var cancel=new Button {Text="Cancel",AutoSize=true,DialogResult=DialogResult.Cancel};
        layout.Controls.Add(Bar(verify,assign,cancel),0,3);
        Device? Pick()=>items.SelectedRows.Count>0?items.SelectedRows[0].Tag as Device:null;
        void ShowSelection()
        {
            var d=Pick(); assign.Enabled=verify.Enabled=d!=null;
            if(d==null){details.Text="Select a device";return;}
            var id=describe(d);
            details.Text=$"{id.Name} | {id.Make} | {id.Model} | {id.Type}\r\n{id.MacVendor} | {id.Confidence}";
        }
        void Populate(string? selectedMac=null)
        {
            items.Rows.Clear();
            foreach(var d in choices)
            {
                var id=describe(d);
                int row=items.Rows.Add(id.Name,id.Make,id.Model,id.Type,d.IP,d.MAC,id.MacVendor,id.Confidence);
                items.Rows[row].Tag=d;
            }
            if(selectedMac!=null)
            {
                foreach(DataGridViewRow row in items.Rows)
                    if(row.Tag is Device d && Program.NormalizeDeviceMac(d.MAC)==selectedMac)
                    { items.CurrentCell=row.Cells[0]; row.Selected=true; break; }
            }
            ShowSelection();
        }
        Device? chosen=null;
        items.SelectionChanged+=(_,_)=>ShowSelection();
        verify.Click+=(_,_)=>{if(Pick() is Device d){verifyIdentity(dialog,d);Populate(Program.NormalizeDeviceMac(d.MAC));}};
        assign.Click+=(_,_)=>{if(Pick() is Device d){chosen=d;dialog.DialogResult=DialogResult.OK;}};
        dialog.CancelButton=cancel;
        Populate();
        if(dialog.ShowDialog(this)==DialogResult.OK&&chosen is Device selectedDevice)
        {
            var id=describe(selectedDevice);
            mac.Text=Program.NormalizeDeviceMac(selectedDevice.MAC)??selectedDevice.MAC;
            if(id.Name!="Unknown device") deviceName.Text=id.Name;
            else if(id.Make!="Unknown") deviceName.Text=id.Model=="Unknown"?id.Make:id.Make+" "+id.Model;
            else deviceName.Clear();
            status.Text="MAC assigned to draft. Verify it in the router before applying rules.";
        }
    }
}
