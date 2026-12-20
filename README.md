# Airtel Router Console

Windows, .NET 8, C#. Install the Microsoft .NET 8 SDK, then double-click START.cmd or run: dotnet run --project RouterConsole.csproj. The repository contains source code, not prebuilt executables.

## Menu
1. Network / router details
2. Discover devices (IPv4 ping and Windows ARP cache)
3. Show cached neighbors
4. Test router, internet ping, DNS
5. Ping a specified local device
6. Export the last discovery to CSV
7. Open the router administration page
8. View local adapter byte counters
9. Select a different network adapter (if available)

Connect your Windows PC to your own Airtel Xstream network using Wi-Fi or Ethernet.
Use menu 2 and confirm the scan. Menu 6 saves a CSV in the working folder. Do not publish exports containing network device details.
Menu 7 opens the detected router gateway. Sign in using your authorized
credentials yourself; the program does not collect, save or guess passwords.

## Important limitations
- This is local network discovery, not a router-authenticated client list.
  Sleeping, firewalled or guest-isolated devices might not appear.
  ARP entries can be stale, and device names can be unavailable.
- IPv4 only. Networks larger than /22 are scanned only within the PC's /24.
- Local adapter counters are not router-wide or per-device usage.
- The exact Airtel hardware model and supported interface must be established
  before implementing authenticated router commands, client blocking, WAN
  statistics, Wi-Fi changes, QoS, DHCP leases or log collection.
- No packet capture, password attempts, remote control or router configuration
  changes are performed. Only use on networks you own or administer.

## Build validation
dotnet build completed without errors or warnings.
Offline self-test: dotnet run --project RouterConsole.csproj -- --self-test
Live device discovery must be verified on your actual network.

