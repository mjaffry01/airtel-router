using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Text;
using System.Windows.Forms;

static class DesktopLauncher
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--self-test")) { VendorRegistry.SelfTest(); FamilyProfileStore.SelfTest(); DeviceLabelStore.SelfTest(); return 0; }
        ApplicationConfiguration.Initialize();
        Application.Run(new RouterDashboard(args.Contains("--demo")));
        return 0;
    }
}

sealed class RouterDashboard : Form
{
    static readonly Color Navy = Color.FromArgb(23,37,56), Teal = Color.FromArgb(0,113,108), Ink = Color.FromArgb(26,43,62), Muted = Color.FromArgb(88,105,121), Paper = Color.FromArgb(242,246,248), Border = Color.FromArgb(218,227,233), White = Color.White;
    readonly bool demo;
    VendorRegistry vendors = VendorRegistry.Load();
    readonly DeviceLabelStore deviceLabels;
    List<Device> devices = new();
    readonly ComboBox adapters = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    readonly DataGridView grid = new();
    readonly Label deviceCount = new(), gatewayValue = new(), localValue = new(), vendorCount = new();
    readonly Label status = new(), selection = new(), diagnostics = new();
    readonly Button scan, cached, cancel, refresh, block, unblock, open, export, import, test, ieee, verifyIdentity;
    readonly TabControl tabs = new();
    readonly TextBox diagnosticsText = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    CancellationTokenSource? operation;
    Lan? Current => (adapters.SelectedItem as AdapterItem)?.Lan;
    bool Busy => operation != null;
    sealed record AdapterItem(Lan Lan) { public override string ToString() => $"{Lan.Nic.Name} - {Lan.Address}"; }

    public RouterDashboard(bool demoMode)
    {
        demo = demoMode;
        deviceLabels = new DeviceLabelStore(demo);
        Text = "Airtel Router Console - Desktop";
        Font = new Font("Segoe UI",10F);
        BackColor = Paper; ForeColor = Ink;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1280, 790); MinimumSize = new Size(1060, 700);
        AutoScaleMode = AutoScaleMode.Dpi;
        scan = ButtonOf("Discover devices", true, async (_,_) => await Scan(false));
        cached = ButtonOf("Cached neighbors", false, async (_,_) => await Scan(true));
        cancel = ButtonOf("Stop", false, (_,_) => operation?.Cancel());
        refresh = ButtonOf("Refresh adapters", false, (_,_) => RefreshAdapters());
        block = ButtonOf("Prepare block", false, async (_,_) => await Access(true));
        unblock = ButtonOf("Prepare unblock", false, async (_,_) => await Access(false));
        verifyIdentity = ButtonOf("Verify name & make", false, (_,_) => { if (SelectedDevice() is Device d) EditIdentity(this,d); });
        open = ButtonOf("Open router", true, (_,_) => OpenRouter());
        export = ButtonOf("Export CSV", false, (_,_) => Export());
        import = ButtonOf("Import IEEE CSV", false, (_,_) => Import());
        test = ButtonOf("Run diagnostics", true, async (_,_) => await Diagnose());
        ieee = ButtonOf("Get IEEE files", false, (_,_) => OpenUrl("https://standards.ieee.org/products-programs/regauth/"));

        var root = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=5, Padding=new Padding(0), Margin=new Padding(0), BackColor=Paper };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,76)); root.RowStyles.Add(new RowStyle(SizeType.Absolute,100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,58)); root.RowStyles.Add(new RowStyle(SizeType.Percent,100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
        Controls.Add(root);

        var header = new TableLayoutPanel { Dock=DockStyle.Fill, BackColor=Navy, ColumnCount=2, RowCount=1, Margin=new Padding(0), Padding=new Padding(24,12,24,10) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,68)); header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,32));
        var title = new Label { Text="Airtel Router Console", Font=new Font("Segoe UI Semibold",23F), ForeColor=White, Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleLeft };
        var headerHint = new Label { Text=demo?"DEMO - SIMULATED DEVICES":"Desktop dashboard - local network", ForeColor=Color.FromArgb(194,212,223), Font=new Font("Segoe UI",11F), Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleRight };
        header.Controls.Add(title,0,0); header.Controls.Add(headerHint,1,0); root.Controls.Add(header,0,0);

        var cards = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=4, RowCount=1, Padding=new Padding(18,10,18,6), Margin=new Padding(0) };
        for(int i=0;i<4;i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
        cards.Controls.Add(Card("ROUTER GATEWAY",gatewayValue),0,0); cards.Controls.Add(Card("THIS COMPUTER",localValue),1,0); cards.Controls.Add(Card("DISCOVERY ENTRIES",deviceCount),2,0); cards.Controls.Add(Card("LOCAL MAC ASSIGNMENTS",vendorCount),3,0); root.Controls.Add(cards,0,1);

        var toolbar = Flow(18,6); toolbar.Controls.Add(new Label {Text="Adapter",AutoSize=true,Margin=new Padding(4,12,8,0),ForeColor=Muted});
        adapters.Margin=new Padding(0,7,8,0); toolbar.Controls.Add(adapters); toolbar.Controls.Add(refresh); toolbar.Controls.Add(scan); toolbar.Controls.Add(cached); toolbar.Controls.Add(cancel); root.Controls.Add(toolbar,0,2);
        adapters.SelectedIndexChanged += (_,_) => { devices.Clear(); DrawDevices(); UpdateNetwork(); };

        tabs.Dock=DockStyle.Fill; tabs.Margin=new Padding(18,4,18,6); tabs.Font=new Font("Segoe UI Semibold",10F); tabs.Padding=new Point(18,6);
        var deviceTab = new TabPage("Devices") {BackColor=White,Padding=new Padding(10)};
        var diagnosticTab = new TabPage("Diagnostics") {BackColor=White,Padding=new Padding(14)};
        var routerTab = new TabPage("Router & website activity") {BackColor=White,Padding=new Padding(14)};
        var familyTab = new TabPage("Family safety") {BackColor=White,Padding=new Padding(10)};
        familyTab.Controls.Add(new FamilySafetyPanel(demo, () => devices.ToList(), DescribeDevice, EditIdentity, OpenUrl, OpenRouter, async (deny,mac) => await Access(deny,mac)));
        tabs.TabPages.AddRange(new[] {deviceTab,familyTab,diagnosticTab,routerTab}); root.Controls.Add(tabs,0,3);

        var tablePanel = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=4 };
        tablePanel.RowStyles.Add(new RowStyle(SizeType.Absolute,52)); tablePanel.RowStyles.Add(new RowStyle(SizeType.Percent,100)); tablePanel.RowStyles.Add(new RowStyle(SizeType.Absolute,76)); tablePanel.RowStyles.Add(new RowStyle(SizeType.Absolute,58));
        deviceTab.Controls.Add(tablePanel);
        var gridTop = Flow(0,0); gridTop.Controls.Add(verifyIdentity); gridTop.Controls.Add(export); gridTop.Controls.Add(import); gridTop.Controls.Add(ieee);
        var inventoryHint = new Label {Text="Unverified make and model are estimates.",AutoSize=true,ForeColor=Muted,Margin=new Padding(12,13,0,0)}; gridTop.Controls.Add(inventoryHint); tablePanel.Controls.Add(gridTop,0,0);
        ConfigureGrid(); tablePanel.Controls.Add(grid,0,1);
        selection.Dock=DockStyle.Fill; selection.Padding=new Padding(12,7,10,0); selection.BackColor=Paper; selection.ForeColor=Ink; selection.Font=new Font("Segoe UI",10F); selection.TextAlign=ContentAlignment.MiddleLeft; tablePanel.Controls.Add(selection,0,2);
        var actions=Flow(0,8); actions.Controls.Add(block); actions.Controls.Add(unblock); actions.Controls.Add(open); actions.Controls.Add(new Label {Text="Router rules are applied and verified manually in your browser.",AutoSize=true,Margin=new Padding(10,13,0,0),ForeColor=Muted}); tablePanel.Controls.Add(actions,0,3);

        var dpanel=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=3}; dpanel.RowStyles.Add(new RowStyle(SizeType.Absolute,60)); dpanel.RowStyles.Add(new RowStyle(SizeType.Absolute,76)); dpanel.RowStyles.Add(new RowStyle(SizeType.Percent,100)); diagnosticTab.Controls.Add(dpanel);
        var dbar=Flow(0,5); dbar.Controls.Add(test); dbar.Controls.Add(new Label {Text="Gateway ping, internet ping, DNS and computer adapter counters.",AutoSize=true,Margin=new Padding(12,12,0,0),ForeColor=Muted}); dpanel.Controls.Add(dbar,0,0);
        diagnostics.Dock=DockStyle.Fill; diagnostics.BackColor=Paper; diagnostics.Padding=new Padding(12); diagnostics.TextAlign=ContentAlignment.MiddleLeft; diagnostics.Text="Select an adapter, then run diagnostics."; dpanel.Controls.Add(diagnostics,0,1);
        diagnosticsText.Font=new Font("Consolas",11F); diagnosticsText.BackColor=White; diagnosticsText.ForeColor=Ink; diagnosticsText.BorderStyle=BorderStyle.FixedSingle; dpanel.Controls.Add(diagnosticsText,0,2);

        var rpanel=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=5}; rpanel.RowStyles.Add(new RowStyle(SizeType.Absolute,44)); rpanel.RowStyles.Add(new RowStyle(SizeType.Absolute,80)); rpanel.RowStyles.Add(new RowStyle(SizeType.Absolute,50)); rpanel.RowStyles.Add(new RowStyle(SizeType.Absolute,44)); rpanel.RowStyles.Add(new RowStyle(SizeType.Percent,100)); routerTab.Controls.Add(rpanel);
        rpanel.Controls.Add(Heading("Router administration"),0,0);
        rpanel.Controls.Add(Paragraph("Open the detected local gateway and sign in yourself. On Airtel/Zyxel AOT5221ZY, Security > Filter or Parental Control may provide a device-specific deny rule. No rule is applied by this application."),0,1);
        var routerbar=Flow(0,0); var open2=ButtonOf("Open router administration",true,(_,_)=>OpenRouter()); routerbar.Controls.Add(open2); rpanel.Controls.Add(routerbar,0,2);
        rpanel.Controls.Add(Heading("Website activity - not available"),0,3);
        rpanel.Controls.Add(Paragraph("The router's System Monitor > Log and Traffic Status pages were observed, but per-device DNS/domain logging has not been verified. The application does not show which website a person is currently viewing. With device users' knowledge and permission, use supported router logs where available. DNS requests are not proof of viewing. HTTPS, encrypted DNS, and VPNs can hide page details or domains.\r\n\r\nNo packet interception, credential collection, or automatic router changes are performed."),0,4);

        status.Dock=DockStyle.Fill; status.Padding=new Padding(22,0,0,0); status.ForeColor=Muted; status.BackColor=Paper; status.TextAlign=ContentAlignment.MiddleLeft; root.Controls.Add(status,0,4);
        grid.SelectionChanged += (_,_) => UpdateSelection();
        FormClosing += (_,_) => operation?.Cancel();
        if(demo) { open2.Enabled=false; ShowDemo(); } else RefreshAdapters();
        UpdateButtons();
    }

    static Label Heading(string text) => new() {Text=text,Dock=DockStyle.Fill,Font=new Font("Segoe UI Semibold",16F),ForeColor=Ink,TextAlign=ContentAlignment.MiddleLeft};
    static Label Paragraph(string text) => new() {Text=text,Dock=DockStyle.Fill,Font=new Font("Segoe UI",11F),ForeColor=Muted,Padding=new Padding(0,7,12,0)};
    static FlowLayoutPanel Flow(int x,int y) => new() {Dock=DockStyle.Fill,FlowDirection=FlowDirection.LeftToRight,WrapContents=false,Padding=new Padding(x,y,x,0),Margin=new Padding(0),AutoScroll=true};
    static Button ButtonOf(string text,bool primary,EventHandler click)
    {
        var b=new Button {Text=text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Height=36,MinimumSize=new Size(90,36),Padding=new Padding(9,2,9,2),Margin=new Padding(3,2,6,4),FlatStyle=FlatStyle.Flat,BackColor=primary?Teal:White,ForeColor=primary?White:Ink,Font=new Font("Segoe UI Semibold",10F),UseVisualStyleBackColor=false,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderColor=primary?Teal:Border; b.Click+=click; return b;
    }
    static Panel Card(string label,Label value)
    {
        var card=new Panel {Dock=DockStyle.Fill,Margin=new Padding(4,0,4,0),BackColor=White,Padding=new Padding(15,9,10,8)};
        var t=new Label {Text=label,ForeColor=Muted,Dock=DockStyle.Top,Font=new Font("Segoe UI Semibold",9F),Height=23};
        value.Dock=DockStyle.Fill; value.ForeColor=Ink; value.Font=new Font("Segoe UI Semibold",21F); value.TextAlign=ContentAlignment.MiddleLeft; value.Text="-";
        card.Controls.Add(value); card.Controls.Add(t); return card;
    }
    void ConfigureGrid()
    {
        grid.Dock=DockStyle.Fill; grid.BackgroundColor=White; grid.BorderStyle=BorderStyle.FixedSingle; grid.GridColor=Border;
        grid.ReadOnly=true; grid.MultiSelect=false; grid.AllowUserToAddRows=false; grid.AllowUserToDeleteRows=false; grid.AllowUserToResizeRows=false; grid.RowHeadersVisible=false;
        grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect; grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;
        grid.EnableHeadersVisualStyles=false; grid.ColumnHeadersHeight=42; grid.RowTemplate.Height=39;
        grid.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=Navy,ForeColor=White,Font=new Font("Segoe UI Semibold",10F),Padding=new Padding(5,0,0,0)};
        grid.DefaultCellStyle=new DataGridViewCellStyle{BackColor=White,ForeColor=Ink,SelectionBackColor=Color.FromArgb(218,240,237),SelectionForeColor=Ink,Font=new Font("Segoe UI",10F),Padding=new Padding(5,0,0,0)};
        grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(247,250,251);
        foreach(var (name,width) in new[]{("IP address",125),("Device name",160),("Make",125),("Model",155),("Type",112),("MAC vendor",190),("MAC address",165),("Status",190),("Latency",90),("Confidence",230)})
        { int i=grid.Columns.Add(name,name); grid.Columns[i].Width=width; grid.Columns[i].SortMode=DataGridViewColumnSortMode.Automatic; }
    }
    void RefreshAdapters()
    {
        if(demo || Busy)return;
        try
        {
            var list=Program.EnumerateLans(); adapters.Items.Clear(); foreach(var a in list) adapters.Items.Add(new AdapterItem(a));
            if(adapters.Items.Count>0)adapters.SelectedIndex=0; else {devices.Clear();DrawDevices();UpdateNetwork();}
            status.Text=list.Count==0?"No active IPv4 adapter with gateway found. Connect to your network and refresh.":"Select Discover devices to scan the local network you administer.";
        }
        catch(Exception e){status.Text="Network adapter detection unavailable: "+e.Message;}
        UpdateButtons();
    }
    void UpdateNetwork()
    {
        gatewayValue.Text=Current?.Gateway.ToString()??"-"; localValue.Text=Current?.Address.ToString()??"-";
        diagnostics.Text=Current is Lan l?$"{l.Nic.Name} - {l.Address}/{l.Prefix} - Gateway {l.Gateway} - Link {l.Nic.Speed/1_000_000.0:N0} Mbps":"Select a network adapter.";
        UpdateButtons();
    }
    void UpdateButtons()
    {
        if(scan is null)return;
        bool available=!demo && Current != null && !Busy;
        scan.Enabled=cached.Enabled=open.Enabled=test.Enabled=available;
        refresh.Enabled=adapters.Enabled=!Busy&&!demo; cancel.Enabled=Busy;
        block.Enabled=available&&SelectedDevice()!=null; unblock.Enabled=available;
        verifyIdentity.Enabled=!Busy&&SelectedDevice() is Device d&&Program.NormalizeDeviceMac(d.MAC)!=null;
        export.Enabled=devices.Count>0&&!Busy; import.Enabled=ieee.Enabled=!Busy;
    }
    Device? SelectedDevice()=>grid.SelectedRows.Count>0?grid.SelectedRows[0].Tag as Device:null;
    DeviceDisplay DescribeDevice(Device d) => deviceLabels.Describe(d, vendors, Current?.Gateway.ToString()==d.IP || (demo&&d.IP=="192.0.2.1"));
    void EditIdentity(IWin32Window owner, Device d)
    {
        if (DeviceLabelEditor.Edit(owner,d,DescribeDevice(d),deviceLabels)) { DrawDevices(); status.Text="Device identity updated locally; no router changes made."; }
    }
    void UpdateSelection()
    {
        if(SelectedDevice() is Device d)
        {var id=DescribeDevice(d); selection.Text=$"{id.Name}  |  {d.IP}  |  {id.Make} {id.Model}\r\n{id.MacVendor}  |  {id.Confidence}";}
        else selection.Text="Select a row to inspect a device or prepare an access-control action.";
        UpdateButtons();
    }
    void DrawDevices()
    {
        string? selectedMac=Program.NormalizeDeviceMac(SelectedDevice()?.MAC);
        grid.Rows.Clear();
        foreach(var d in devices)
        {
            var id=DescribeDevice(d); int i=grid.Rows.Add(d.IP,id.Name,id.Make,id.Model,id.Type,id.MacVendor,d.MAC,d.Status,d.Latency,id.Confidence); grid.Rows[i].Tag=d;
        }
        if(selectedMac!=null)
            foreach(DataGridViewRow row in grid.Rows)
                if(row.Tag is Device d && Program.NormalizeDeviceMac(d.MAC)==selectedMac)
                {grid.CurrentCell=row.Cells[0]; row.Selected=true; break;}
        deviceCount.Text=devices.Count.ToString(); vendorCount.Text=vendors.Count.ToString("N0"); UpdateSelection();
    }
    async Task Scan(bool neighborsOnly)
    {
        if(Current is not Lan l||Busy)return;
        if(!neighborsOnly&&MessageBox.Show(this,$"Discover devices on {l.Nic.Name} ({l.Address}/{l.Prefix})? Only scan a network you own or administer.","Confirm local discovery",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
        operation=new CancellationTokenSource(); var token=operation.Token; UpdateButtons(); status.Text=neighborsOnly?"Reading local neighbor cache.":"Discovering devices.";
        try
        {
            List<Device> results;
            if(neighborsOnly)
            {var arp=await Program.Arp(l);results=arp.Select(a=>new Device(a.Key,a.Value,"","Cached / not verified","")).ToList();}
            else results=await Program.Discover(l,true,token);
            token.ThrowIfCancellationRequested(); if(IsDisposed)return; devices=results; DrawDevices(); status.Text=$"{devices.Count} entries at {DateTime.Now:t}. Cached entries may be stale; discovery is not a router-authenticated list.";
        }
        catch(OperationCanceledException){if(!IsDisposed)status.Text="Discovery cancelled; previous results retained.";}
        catch(Exception e){if(!IsDisposed)status.Text="Discovery unavailable: "+e.Message;}
        finally{operation?.Dispose(); operation=null; if(!IsDisposed)UpdateButtons();}
    }
    async Task Diagnose()
    {
        if(Current is not Lan l||Busy)return;
        operation=new CancellationTokenSource(); var token=operation.Token; UpdateButtons(); diagnosticsText.Text="Checking."; status.Text="Running connection diagnostics.";
        try
        {
            var lines=new List<string>(); foreach(var ip in new[]{l.Gateway,IPAddress.Parse("1.1.1.1")}) { token.ThrowIfCancellationRequested(); var p=await Program.Probe(ip); lines.Add($"Ping {ip}: {(p.ok?$"{p.ms} ms":"No reply (may be filtered)")}"); }
            token.ThrowIfCancellationRequested(); try{var addrs=await Dns.GetHostAddressesAsync("example.com").WaitAsync(TimeSpan.FromSeconds(5),token); lines.Add("DNS example.com: "+string.Join(", ",addrs.Select(x=>x.ToString())));}catch(Exception e) when(e is not OperationCanceledException){lines.Add("DNS lookup unsuccessful: "+e.Message);}
            var counters=l.Nic.GetIPv4Statistics(); lines.Add($"Local computer adapter bytes received: {counters.BytesReceived:N0}"); lines.Add($"Local computer adapter bytes sent: {counters.BytesSent:N0}"); lines.Add("These are not total router or per-device traffic counters.");
            if(!IsDisposed){diagnosticsText.Lines=lines.ToArray(); status.Text="Diagnostics complete.";}
        }
        catch(OperationCanceledException){if(!IsDisposed)status.Text="Diagnostics cancelled.";}
        catch(Exception e){if(!IsDisposed)status.Text="Diagnostics unavailable: "+e.Message;}
        finally{operation?.Dispose();operation=null;if(!IsDisposed)UpdateButtons();}
    }
    void OpenRouter()
    {
        if(demo||Current is not Lan l)return;
        var choice=MessageBox.Show(this,$"Open router {l.Gateway} using HTTPS?\r\nYes: HTTPS - No: local HTTP (unencrypted) - Cancel: do not open.\r\nEnter credentials only in the authorized router page.","Open local router",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Information);
        if(choice!=DialogResult.Cancel) OpenUrl($"{(choice==DialogResult.Yes?"https":"http")}://{l.Gateway}/");
    }
    void OpenUrl(string url)
    {try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception e){MessageBox.Show(this,e.Message,"Could not open browser");}}
    async Task Access(bool isBlock,string? assignedMac=null)
    {
        if(demo||Current is not Lan l||Busy){if(assignedMac!=null)MessageBox.Show(this,"Select an active adapter and finish discovery before preparing a router rule.");return;}
        var d=assignedMac==null?SelectedDevice():devices.FirstOrDefault(x=>Program.NormalizeDeviceMac(x.MAC)==Program.NormalizeDeviceMac(assignedMac)); var raw=assignedMac??d?.MAC??"";
        if(assignedMac==null&&(!isBlock||string.IsNullOrWhiteSpace(raw)))raw=Microsoft.VisualBasic.Interaction.InputBox("Enter the exact MAC verified in the live Network Map or existing deny rule.",isBlock?"Prepare block":"Prepare unblock",raw);
        var mac=Program.NormalizeDeviceMac(raw);
        var self=Program.Mac(l.Nic.GetPhysicalAddress());
        string? gatewayMac=null; try{gatewayMac=(await Program.Arp(l)).GetValueOrDefault(l.Gateway.ToString());}catch{}
        if(!Program.CanTarget(mac,self,gatewayMac)||(isBlock&&d?.IP==l.Gateway.ToString())||(isBlock&&d?.IP==l.Address.ToString())){MessageBox.Show(this,"Invalid MAC or protected computer/router target. No action taken.");return;}
        string action=isBlock?"BLOCK":"UNBLOCK";
        string guidance=isBlock?"Add this MAC only to a device-specific deny/block rule if supported. Do not switch to an allow-only list or change a global firewall setting.":"Remove or disable only the existing deny rule for this MAC. Do not disable the entire filter or firewall.";
        if(MessageBox.Show(this,$"Prepare {action} for {mac}?\r\n{(gatewayMac==null?"Gateway MAC unavailable; verify target is not essential.\r\n":"")}\r\nSecurity > Filter / Parental Control on supported Airtel firmware. {guidance}\r\n\r\nNo rule is applied by the application. Verify the target and the actual result in the browser. Open router?","Confirm guided access control",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes)OpenRouter();
    }
    void Import()
    {
        using var dialog=new OpenFileDialog{Filter="IEEE assignment CSV (*.csv)|*.csv",Multiselect=true,Title="Import downloaded IEEE vendor registries"}; if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        var messages=new List<string>();
        foreach(var path in dialog.FileNames)try
        {
            var name=Path.GetFileName(path).ToLowerInvariant(); if(name is not ("oui.csv" or "mam.csv" or "oui36.csv")){messages.Add(name+": use original IEEE CSV filename");continue;}
            var data=File.ReadAllText(path,Encoding.UTF8); int count=vendors.Import(new StringReader(data)); var dir=Path.Combine(Environment.CurrentDirectory,"vendor-data"); Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir,name),data,Encoding.UTF8); messages.Add($"{name}: {count:N0} assignments imported");
        }catch(Exception e){messages.Add(e.Message);}
        DrawDevices(); MessageBox.Show(this,string.Join("\r\n",messages),"Registry import",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
    void Export()
    {
        using var dialog=new SaveFileDialog{Filter="CSV (*.csv)|*.csv",FileName=(demo?"DemoDevices":"RouterDevices")+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv"}; if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        static string Q(string value){if(value.Length>0&&"=+-@\t\r".Contains(value[0]))value="'"+value;return "\""+value.Replace("\"","\"\"")+"\"";}
        try{File.WriteAllLines(dialog.FileName,new[]{"IP,MAC,Hostname,DeviceName,Status,Latency,Make,Model,DeviceType,MACVendor,IdentificationConfidence"}.Concat(devices.Select(d=>{var id=DescribeDevice(d);return string.Join(",",new[]{d.IP,d.MAC,d.Name,id.Name,d.Status,d.Latency,id.Make,id.Model,id.Type,id.MacVendor,id.Confidence}.Select(Q));})),new UTF8Encoding(true));status.Text="CSV saved locally. Do not publish device details.";}catch(Exception e){MessageBox.Show(this,e.Message,"Export failed");}
    }
    void ShowDemo()
    {
        // Documentation-only reserved network and synthetic MAC values; no actual user devices.
        devices=new(){new("192.0.2.1","02:00:00:00:00:01","Demo router","Simulated","1 ms"),new("192.0.2.4","02:00:00:00:00:04","POCO-C71","Simulated","4 ms"),new("192.0.2.7","02:00:00:00:00:07","ThinkPad","Simulated","5 ms"),new("192.0.2.12","02:00:00:00:00:12","V2414","Simulated","3 ms"),new("192.0.2.16","02:00:00:00:00:16","Unknown","Simulated","-")};
        gatewayValue.Text="192.0.2.1";localValue.Text="192.0.2.20";DrawDevices();status.Text="DEMO mode: synthetic devices, no network discovery or router changes.";
    }
}
