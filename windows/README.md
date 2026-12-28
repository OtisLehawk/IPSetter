# IPSetter for Windows 11

Sets a static IP or DHCP on a selected network interface, and scans networks for devices.

## Build

Double-click `build.cmd`, or run it from a terminal. It uses the C# compiler included with Windows, so nothing needs to be installed. The result is `bin\IPSetter.exe`.

## Run

Run `bin\IPSetter.exe` and accept the administrator prompt (Windows requires it to change IP settings).

## IP Setter extras

- The gear beside **Preset IPs** edits the list. It is saved in `%AppData%\IPSetter\presets.xml`.
- The interface list marks connected adapters with a green dot and shows their address and hardware name.
- **Ping** (below the divider, optional) shows a green dot and the reply time, or a red dot and "no reply". With **Gateway** ticked it pings the gateway you are about to apply, or the adapter's current one with DHCP or no address typed. Typing a custom IP unticks Gateway and pings that instead. Hover over the word **Ping** for the same explanation. Pings follow Windows routing, so with two adapters on the same subnet a reply may come through the other one.

## IP Scanner

Requires [Nmap](https://nmap.org/download.html#windows), installed with Npcap in its default Program Files folder. It is not bundled, because its license does not allow redistribution with other apps.

- **Targets:** `192.168.1.0/24`, `192.168.1.1-10` or single addresses, separated by commas (up to 65,536 addresses).
- **Ports:** single ports or ranges, such as `22, 8000-8100`. 80 and 443 are added unless unticked. With no ports at all, the scan only checks which hosts are up.
- **Your Ports** column: shows each typed port as open, closed or filtered (for more than four ports, only the open ones).
- **Open in browser** opens the selected host on its open port, or offers a list if it has several.
- **Advanced options** holds the extra Nmap flags.
- **Status:** amber = a port you typed is open, blue = 80 or 443 open, green = up, red = down, grey = unknown (`-Pn` with no reply).
- **MAC address and manufacturer** are only visible for devices on your own subnet.
- **Comments** are saved in `%APPDATA%\IPSetter\comments.xml` and follow the device's MAC address.
- Click a column header to sort, double-click a row to open its web page, right-click to copy the IP or MAC.

## Differences from the macOS app

- Always dark themed.
- Uses `netsh` in place of `networksetup`.
- Errors from `netsh` are shown in a dialog, and only successful static changes count toward the stats.
- A blank gateway field sets no gateway.
- "Ping Google" pings continuously until you close the window or press Ctrl+C.
- DNS servers are not changed.
