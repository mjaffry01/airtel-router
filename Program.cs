using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

record Lan(NetworkInterface Nic, IPAddress Address, int Prefix, IPAddress Gateway, IPAddress[] Dns);
record Device(string IP, string MAC, string Name, string Status, string Latency);

class Program
{
    static Lan? lan;
    static List<Device> devices = new();
    static async Task Main(string[] args)
    {
        Console.Title = "Airtel Xstream - Router Console";
        Console.WriteLine("AIRTEL XSTREAM | Local Network Console");
        Console.WriteLine("For networks you own or manage. No credentials are collected.");
        if (args.Contains("--self-test"))
        {
            if (Ip(Num(IPAddress.Parse("192.168.1.22"))).ToString() != "192.168.1.22") throw new Exception("IP conversion");
            if (Range(IPAddress.Parse("192.168.1.22"),24).Count != 254) throw new Exception("Range");
            if (Range(IPAddress.Parse("192.168.1.22"),16).Count != 254) throw new Exception("Limit");
            Console.WriteLine("Self-test passed."); return;
        }
        while (true)
        {
            Console.WriteLine("\n1. Network / router details\n2. Discover connected devices\n3. Show neighbor (ARP) cache\n4. Test router and internet\n5. Test a local device\n6. Export discovery to CSV\n7. Open Airtel router administration\n8. Adapter traffic counters\n9. Select network adapter\n0. Exit");
            Console.Write("Select: ");
            string? choice = Console.ReadLine();
            if (choice is null or "0") return;
            try
            {
                if (choice == "9") { lan = SelectLan(); devices.Clear(); continue; }
                if (lan == null) lan = SelectLan();
                if (lan == null) continue;
                switch(choice)
                {
                    case "1": Details(lan); break;
                    case "2": devices = await Discover(lan); Print(devices); break;
                    case "3": Print((await Arp(lan)).Select(x => new Device(x.Key,x.Value,"","Cached / not necessarily online","")).ToList()); break;
                    case "4": await Diagnostics(lan); break;
                    case "5": await TestDevice(lan); break;
                    case "6": Export(); break;
                    case "7": OpenRouter(lan); break;
                    case "8": Counters(lan); break;
                    default: Console.WriteLine("Choose a menu number."); break;
                }
            }
            catch(Exception ex) { Console.WriteLine("Operation unavailable: " + ex.Message); }
        }
    }

    static Lan? SelectLan()
    {
        var list = new List<Lan>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback || nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
            var p = nic.GetIPProperties();
            var gw = p.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
            if (gw == null) continue;
            foreach(var u in p.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork))
                list.Add(new Lan(nic,u.Address,u.PrefixLength,gw,p.DnsAddresses.ToArray()));
        }
        if (list.Count == 0) { Console.WriteLine("No active IPv4 adapter with gateway found. Connect to your Airtel Wi-Fi or Ethernet."); return null; }
        if (list.Count == 1) { Console.WriteLine($"Using {list[0].Nic.Name}: {list[0].Address}"); return list[0]; }
        for(int i=0;i<list.Count;i++) Console.WriteLine($"{i+1}. {list[i].Nic.Name}: {list[i].Address}/{list[i].Prefix} Router {list[i].Gateway}");
        Console.Write("Choose adapter (or Enter to cancel): ");
        return int.TryParse(Console.ReadLine(),out int n) && n>=1 && n<=list.Count ? list[n-1] : null;
    }
    static void Details(Lan l)
    {
        Console.WriteLine($"Adapter: {l.Nic.Name} ({l.Nic.NetworkInterfaceType})\nLocal IP: {l.Address}/{l.Prefix}\nRouter / gateway: {l.Gateway}\nMAC: {Mac(l.Nic.GetPhysicalAddress())}\nDNS: {string.Join(", ",l.Dns.Select(d=>d.ToString()))}\nLink speed: {l.Nic.Speed/1_000_000.0:N0} Mbps");
        Console.WriteLine("Router brand/model, internet plan and Wi-Fi client count are not inferred from the gateway.");
    }
    static uint Num(IPAddress a) { var b=a.GetAddressBytes(); return ((uint)b[0]<<24)|((uint)b[1]<<16)|((uint)b[2]<<8)|b[3]; }
    static IPAddress Ip(uint n) => new(new byte[]{(byte)(n>>24),(byte)(n>>16),(byte)(n>>8),(byte)n});
    static uint Mask(int p) => p == 0 ? 0 : uint.MaxValue << (32-p);
    static List<IPAddress> Range(IPAddress a,int prefix)
    {
        int p = prefix < 22 ? 24 : prefix;
        uint mask = Mask(p), start=Num(a)&mask, end=start|~mask;
        var result=new List<IPAddress>();
        if(p>=31) { result.Add(Ip(start)); if(end!=start) result.Add(Ip(end)); return result; }
        for(uint n=start+1;n<end;n++) result.Add(Ip(n));
        return result;
    }
    static bool IsLocal(Lan l,IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork && (Num(a)&Mask(l.Prefix))==(Num(l.Address)&Mask(l.Prefix));
    static string Mac(PhysicalAddress a) => string.Join("-",a.GetAddressBytes().Select(b=>b.ToString("X2")));
    static async Task<(bool ok,long ms)> Probe(IPAddress ip)
    {
        try { using var p=new Ping(); var r=await p.SendPingAsync(ip,650); return (r.Status==IPStatus.Success,r.RoundtripTime); }
        catch { return (false,0); }
    }
    static async Task<Dictionary<string,string>> Arp(Lan l)
    {
        var result=new Dictionary<string,string>();
        if(!OperatingSystem.IsWindows()) return result;
        using var p = Process.Start(new ProcessStartInfo("arp", $"-a -N {l.Address}") { RedirectStandardOutput=true, RedirectStandardError=true, UseShellExecute=false, CreateNoWindow=true });
        if(p==null) return result;
        var output = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        foreach(var line in output.Split('\n'))
        {
            var m=Regex.Match(line,@"^\s*(\d+\.\d+\.\d+\.\d+)\s+([0-9a-fA-F]{2}(?:-[0-9a-fA-F]{2}){5})");
            if(!m.Success || !IPAddress.TryParse(m.Groups[1].Value,out var ip) || !IsLocal(l,ip)) continue;
            var mac=m.Groups[2].Value.ToUpperInvariant();
            if(mac=="FF-FF-FF-FF-FF-FF" || mac=="00-00-00-00-00-00" || (Convert.ToInt32(mac[..2],16)&1)!=0) continue;
            result[ip.ToString()]=mac;
        }
        return result;
    }
    static async Task<string> HostName(IPAddress ip)
    {
        try { return (await Dns.GetHostEntryAsync(ip).WaitAsync(TimeSpan.FromMilliseconds(800))).HostName; } catch { return ""; }
    }
    static async Task<List<Device>> Discover(Lan l)
    {
        var range=Range(l.Address,l.Prefix);
        Console.WriteLine($"Discovery: {range.Count} addresses on {l.Nic.Name}. {(l.Prefix<22?"Large network: limited to your own /24. ":"")} Only scan networks you manage.");
        Console.Write("Start discovery? [y/N]: "); if(!string.Equals(Console.ReadLine(),"y",StringComparison.OrdinalIgnoreCase)) return devices;
        var old=await Arp(l);
        var replies=new System.Collections.Concurrent.ConcurrentDictionary<string,long>();
        await Parallel.ForEachAsync(range,new ParallelOptions{MaxDegreeOfParallelism=48},async(ip,ct)=>{
            var reply=await Probe(ip);
            if(reply.ok) replies[ip.ToString()]=reply.ms;
        });
        var arp=await Arp(l);
        var ips=new HashSet<string>(arp.Keys);
        ips.UnionWith(replies.Keys); ips.Add(l.Address.ToString()); ips.Add(l.Gateway.ToString());
        var found=new System.Collections.Concurrent.ConcurrentBag<Device>();
        await Parallel.ForEachAsync(ips,new ParallelOptions{MaxDegreeOfParallelism=16},async(s,ct)=>{
            var address=IPAddress.Parse(s);
            bool self=address.Equals(l.Address), router=address.Equals(l.Gateway), ping=replies.TryGetValue(s,out long ms);
            var status=self?"This computer":ping?"Ping replied":arp.ContainsKey(s)&&!old.ContainsKey(s)?"New ARP entry (not verified)":arp.ContainsKey(s)?"Cached (not verified)":"Unverified";
            if(router) status="Router | "+status;
            found.Add(new Device(s,self?Mac(l.Nic.GetPhysicalAddress()):arp.GetValueOrDefault(s,""),self?Environment.MachineName:await HostName(address),status,ping?ms.ToString()+" ms":""));
        });
        Console.WriteLine("Note: sleeping, isolated or firewalled devices may be missed; cached entries may be stale.");
        return found.OrderBy(x=>Num(IPAddress.Parse(x.IP))).ToList();
    }
    static void Print(List<Device> list)
    {
        if(list.Count==0) { Console.WriteLine("No entries found."); return; }
        Console.WriteLine($"{"IP",-16} {"MAC",-18} {"Latency",-10} {"Status",-35} Hostname");
        foreach(var d in list) Console.WriteLine($"{d.IP,-16} {d.MAC,-18} {d.Latency,-10} {d.Status,-35} {d.Name}");
        Console.WriteLine($"{list.Count} entries (not necessarily all online).");
    }
    static async Task Diagnostics(Lan l)
    {
        foreach(var ip in new[]{l.Gateway,IPAddress.Parse("1.1.1.1")}) {
            var r=await Probe(ip); Console.WriteLine($"{ip}: {(r.ok?$"Ping reply {r.ms} ms":"No ping reply (may be filtered)")}"); }
        try { var a=await Dns.GetHostAddressesAsync("example.com").WaitAsync(TimeSpan.FromSeconds(5)); Console.WriteLine($"DNS lookup: {string.Join(", ",a.Select(x=>x.ToString()))}"); }
        catch { Console.WriteLine("DNS lookup failed."); }
    }
    static async Task TestDevice(Lan l)
    {
        Console.Write("Local IPv4 address: ");
        if(!IPAddress.TryParse(Console.ReadLine(),out var ip)||!IsLocal(l,ip)) { Console.WriteLine("Enter an IP inside the selected LAN."); return; }
        for(int i=0;i<4;i++) { var r=await Probe(ip); Console.WriteLine($"Attempt {i+1}: {(r.ok?$"{r.ms} ms":"No reply")}"); }
    }
    static void Export()
    {
        if(devices.Count==0) { Console.WriteLine("Run discovery first."); return; }
        static string Q(string value) { if(value.Length>0 && "=+-@\t\r".Contains(value[0])) value="'"+value; return "\""+value.Replace("\"","\"\"")+"\""; }
        var path=Path.Combine(Environment.CurrentDirectory,$"RouterDevices-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
        File.WriteAllLines(path,new[]{"IP,MAC,Hostname,Status,Latency"}.Concat(devices.Select(d=>string.Join(",",new[]{d.IP,d.MAC,d.Name,d.Status,d.Latency}.Select(Q)))),new UTF8Encoding(true));
        Console.WriteLine("Saved: "+path);
    }
    static void OpenRouter(Lan l)
    {
        Console.WriteLine($"Router: http://{l.Gateway}/ or https://{l.Gateway}/. Sign in yourself with authorized credentials.");
        Console.WriteLine("Use its connected-client/DHCP page if available. Blocking, Wi-Fi changes, reboot, QoS and logs depend on the router model and firmware.");
        Console.Write("Open HTTPS (h) or HTTP (p), or Enter to cancel: ");
        var key=Console.ReadLine(); if(key is not ("h" or "p")) return;
        Process.Start(new ProcessStartInfo($"{(key=="h"?"https":"http")}://{l.Gateway}/"){UseShellExecute=true});
    }
    static void Counters(Lan l)
    {
        var a=l.Nic.GetIPv4Statistics(); Console.WriteLine($"Adapter counters (this computer only):\nReceived: {a.BytesReceived:N0} bytes\nSent: {a.BytesSent:N0} bytes");
        Console.WriteLine("Router-wide/per-device bandwidth requires supported router telemetry; these are not router counters.");
    }
}
