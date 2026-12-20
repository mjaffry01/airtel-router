# Airtel Router Console

Windows, .NET 8, C#. Install the Microsoft .NET 8 SDK, then double-click **START.cmd** to open the Windows desktop dashboard. To use the original console, double-click **START-CONSOLE.cmd** or run `dotnet run --project RouterConsole.csproj`. The repository contains source code, not prebuilt executables.

## Desktop dashboard (v1.5)

- Select an active IPv4 network adapter, run local discovery or view cached neighbors. Cancel a running discovery with Stop.
- Review the device name, likely make/model/type, MAC vendor, IP address, MAC, response status, latency and identification confidence in the device table. Select a row for more detail.
- Select **Verify name & make** in the Devices tab or family device chooser to record a physically checked device identity. Enter a device name, manufacturer, and optional model/type. The chooser now displays these details, the IP, MAC vendor and confidence in separate columns.
- Export the list to CSV, or download the public IEEE CSV files in your browser and import them into the local registry.
- Run gateway/internet/DNS diagnostics and inspect your computer's adapter counters.
- Prepare block/unblock with the selected MAC, then manually verify and apply a supported deny rule in the authenticated router UI. The desktop dashboard makes no automatic router changes.
- A dedicated router/website activity tab explains why live per-device website monitoring has not yet been verified.

### Family safety

1. Open **Family safety** and create a profile for each device, using a child nickname and device type. Select **Assign discovered device** to choose a MAC from the device list, then verify it on the router or device. Save the profile.
2. Set a daily time-limit plan and optional overnight downtime. A zero-minute value means no limit has been planned. Follow the Family Link or Apple Screen Time button to configure the actual restrictions using your authorized parent account.
3. List YouTube channels to block, one per line. Use the official channel-blocking guide with a supervised child's account. Use the watch-history guide and review history on the child's own signed-in device. The Android app-activity guide explains how to review time spent in individual apps using Family Link. The dashboard does not collect this history or app usage.
4. Use Prepare block/unblock or Open router schedules to open the authenticated router administration page and manually configure only the intended device. Verify the target and resulting rule; Wi-Fi controls do not limit offline apps or mobile data.
5. Save and record manual verification after you apply and test the rules. Editing a saved policy clears its verification flags. A confirmation is your own record, not a live enforcement or compliance check.

Profiles are stored locally at `%LOCALAPPDATA%\AirtelRouterConsole\family-profiles.json` in plain JSON under your Windows account. Do not share the file. No passwords or viewing history are stored, and no family rules are uploaded to GitHub. Demo mode does not read or write this file. The dashboard is a planning and guided-administration tool, not an automated parental-control agent.

Run manually: `dotnet run --project Desktop/RouterDesktop.csproj`. To view synthetic sample data without scanning: `dotnet run --project Desktop/RouterDesktop.csproj -- --demo` (clearly labeled demo). Device information is not proof of ownership or active browsing.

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
10. Device access control (guided block/unblock)
11. Download or import the local MAC vendor assignment database
12. Website activity availability (router log capability check)

Connect your Windows PC to your own Airtel Xstream network using Wi-Fi or Ethernet.
Use menu 2 and confirm the scan. Menu 6 saves a CSV in the working folder. Do not publish exports containing network device details.
Menu 7 opens the detected router gateway. Sign in using your authorized
credentials yourself; the program does not collect, save or guess passwords.

## Device identification

Discovery, the neighbor cache, the access control chooser and CSV exports show the estimated device make, model, type, MAC assignment vendor and identification confidence. Hostname matching is a heuristic, not hardware attestation. A private/randomized MAC cannot reliably be associated with a vendor, and a network adapter vendor (e.g. Intel) is not necessarily the computer manufacturer. Xiaomi and Zyxel MAC matches are explicitly marked possible, not verified makes. The application does not infer an exact phone model from a vendor prefix.

Verified labels are stored locally in `%LOCALAPPDATA%\AirtelRouterConsole\device-labels.json`, keyed by normalized MAC (not IP). They are displayed in the desktop list, family chooser and desktop CSV export. Use **Forget label** to remove a saved identity; it does not change family rules. If the private Wi-Fi MAC changes, verify the new address and save a new label. Demo labels never persist. Corrupt label files are protected against overwrite.

Option 11 downloads the public IEEE MA-L, MA-M and MA-S CSV files into the local `vendor-data/` directory; the download is optional and limited to one attempt in 24 hours. No device MAC addresses are uploaded. You can also download CSVs from the [IEEE public listings](https://standards.ieee.org/products-programs/regauth/) and import `oui.csv`, `mam.csv` and `oui36.csv` individually. The local files persist across launches, and lookups prefer the longest registered prefix. A small starter set and hostname rules work without downloads; broader coverage requires the full IEEE files.

## Website activity limitation

Option 12 explains the available router log/traffic monitor path and opens the administration page. It is not a live website monitor. The AOT5221ZY's per-client DNS/domain logging has not been verified. With device users' knowledge and permission, an administrator can inspect supported router logs. DNS queries indicate domain requests, not active viewing; HTTPS encrypts paths and content, and encrypted DNS/VPNs may hide domains. The application does not capture packets, intercept TLS, or infer visited websites from NAT sessions.

## Device access control (v1.1)

1. Run discovery (option 2), then select option 10. Alternatively enter a MAC address verified in the router's live Network Map; this also supports an offline device you want to unblock.
2. Choose block or unblock, select the target, and type the requested confirmation word. Own-adapter and detected-gateway MACs, multicast and invalid addresses are rejected.
3. Open the router in your browser and authenticate yourself. On Airtel/Zyxel AOT5221ZY firmware R_2.29, **Security > Filter** and **Security > Parental Control** were observed. The exact rule types were not verified. Only proceed if the interface exposes a device-specific deny rule.
4. To block, add the exact MAC to a deny/block rule; to unblock, remove or disable only its existing deny rule. Review the exact target before applying. Verify the result in the router afterward.

This is an assisted workflow, not an authenticated router API integration. The console does not apply rules, store passwords, or claim a device was blocked. Do not change an entire allow list, firewall, or Wi-Fi configuration. Random/private MACs can change; verify the target before each operation.

## Important limitations
- This is local network discovery, not a router-authenticated client list.
  Sleeping, firewalled or guest-isolated devices might not appear.
  ARP entries can be stale, and device names can be unavailable.
- IPv4 only. Networks larger than /22 are scanned only within the PC's /24.
- Local adapter counters are not router-wide or per-device usage.
- AOT5221ZY access-control navigation is supported as a guide. A verified, supported authenticated API is still required for automated router commands, client blocking, WAN statistics, Wi-Fi changes, QoS, DHCP leases or log collection.
- No packet capture, password attempts, remote control or router configuration
  changes are performed. Only use on networks you own or administer.

## Build validation
Offline self-tests:
- `dotnet run --project RouterConsole.csproj -- --self-test`
- `dotnet run --project Desktop/RouterDesktop.csproj -- --self-test`

Build both projects using the .NET 8 SDK on Windows. The v1.5 changes require verification on a Windows desktop.
Live device discovery must be verified on your actual network.

