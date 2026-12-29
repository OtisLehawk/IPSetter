# Lehawk's IPSetter

Sets a network interface to a static IP or DHCP, pings a device so you can see when it comes up, and scans a network. For Windows 11 and macOS 13 or later.

![The IP Setter tab](docs/images/ip-setter.png)

*Screenshots show the Windows app. The macOS app has the same two tabs, with small differences noted below.*

- [Download](#download)
- [Set an IP address](#set-an-ip-address)
- [Ping a gateway or device](#ping-a-gateway-or-device)
- [Scan a network](#scan-a-network)
- [Shortcuts](#shortcuts)
- [Updates](#updates)
- [Windows and macOS differences](#windows-and-macos-differences)
- [Building](#building)

## Download

Get the latest version from the [Releases page](https://github.com/OtisLehawk/IPSetter/releases/latest).

- **Windows:** download `IPSetter-Windows.exe` and run it. It asks for administrator rights, which Windows requires to change IP settings. The app is not code-signed, so Windows may warn you: choose **More info**, then **Run anyway**.
- **macOS:** download `IPSetter-macOS.zip`, unzip it and move IPSetter to Applications. The app is not notarized by Apple, so the first launch is blocked: open **System Settings > Privacy & Security** and choose **Open Anyway**.

The IP Scanner also needs [Nmap](https://nmap.org/download.html). The IP Setter works without it.

## Set an IP address

1. Choose a network interface.
2. Pick a preset, type an IP address, or tick **DHCP**.
3. Check the subnet and gateway.
4. Click **Apply**.

The **Apply** button turns green and says **Applied** when the change was accepted.

If another device on the network already has the address you typed, the app warns you before changing anything. It can only check this in advance when the new address is on the network you are already connected to. Otherwise, Windows or macOS checks after the change.

**Current IP Address** updates every second, so you can see when the change takes effect. **Cancel** closes the app. DNS servers are not changed.

### Interfaces

Connected interfaces are listed first, with a green dot and their current address. The list updates when you plug in or remove an adapter. **Refresh** updates it by hand.

![The interface list, with connected adapters marked by a green dot](docs/images/interfaces.png)

### Preset IPs

Choosing a preset fills in the IP address box. Nothing changes on your computer until you click **Apply**, and you can edit the address first.

![The preset IP list, with descriptions](docs/images/presets.png)

The app starts with these presets:

| Preset | Description | Gateway, with the default last number of `1` |
| --- | --- | --- |
| `192.168.88.250` | Mikrotik | `192.168.88.1` |
| `192.168.1.250` | Common/Ubiquiti | `192.168.1.1` |
| `192.168.0.250` | TP-Link/D-Link | `192.168.0.1` |
| `169.254.1.250` | Cambium | `169.254.1.1` |

A preset sets only the IP address. The subnet and gateway keep whatever is selected.

Click the green gear beside the list to add, change or remove presets. Each one can have a description, which appears beside the address in the list.

![The preset editor](docs/images/preset-editor.png)

- **To add a preset**, type in the empty last row (Windows) or click **Add** (macOS).
- **To remove one**, select it and click **Remove** (Windows) or click its red minus button (macOS).
- **Restore defaults** brings back the original list.

Your changes are kept when you click **Save**, and are still there the next time you open the app.

### Subnet and gateway

- **Subnet** offers `/30` to `/16`. The default is `/24` (`255.255.255.0`).
- **Gateway** is only the last number of the address. The first three come from the IP address: with `192.168.1.250` and a gateway of `1`, the gateway is `192.168.1.1`.
- Leave the gateway blank to set no gateway.

### DHCP

Ticking **DHCP** clears the IP address and turns off the preset, address, subnet and gateway boxes. Click **Apply** to have the interface get its address automatically.

## Ping a gateway or device

The **Ping** row pings one address every second, so you can see when a device comes up. It is optional and does not change any settings.

![The ping row, first pinging the gateway and then a custom IP](docs/images/ping.png)

| Dot | Meaning |
| --- | --- |
| Green | The device replied. The reply time is shown beside it. |
| Red | No reply |
| Grey | Waiting for the first result, or there is no address to ping |

**Gateway** is ticked to begin with. What it pings depends on what you have entered:

- **With a valid IP address entered**, it pings the gateway you are about to set, even before you click **Apply**.
- **With DHCP ticked or no valid IP address**, it pings the selected interface's current gateway.
- **If there is no gateway**, it shows "no gateway".

The small **globe** beside the result opens the address being pinged in your browser, so you can go straight to the login page of a router or device.

**Custom IP** pings any address you type instead, such as a new device at `192.168.1.20`. Typing here unticks **Gateway**, and ticking **Gateway** clears the custom address.

If a device shows red but you think it is on:

- Before you click **Apply**, your computer may not be on the same network as the new gateway.
- Some devices block ping.
- Your computer chooses which interface the ping goes through. With two interfaces on the same subnet, it may not be the one you selected.

## Scan a network

The **IP Scanner** tab lists the devices on a network and checks which ports they have open.

![The IP Scanner tab with results](docs/images/ip-scanner.png)

1. Install [Nmap](https://nmap.org/download.html). On Windows, use the default folder and keep Npcap ticked.
2. Check **Targets**. It is filled in with your own network the first time you open the tab.
3. Add any extra ports you want to check.
4. Click **Scan**. Results appear as they are found, and **Stop** ends the scan early.

Only scan networks you own or have permission to scan.

### Targets and ports

| Box | You can enter |
| --- | --- |
| **Targets** | A single address (`192.168.1.5`), a range (`192.168.1.1-10`) or a subnet (`192.168.1.0/24`). Separate several with commas, up to 65,536 addresses in total. |
| **Ports** | Single ports or ranges, such as `22, 8000-8100` |

Ports 80 and 443 are also checked unless you untick **Always check 80/443**. With no ports at all, the scan only checks which devices are up.

### Status colors

| Color | Status | Meaning |
| --- | --- | --- |
| Amber | Port open | A port you typed is open |
| Blue | Web | Port 80 or 443 is open |
| Green | Up | The device is up, with none of those ports open |
| Red | Down | No device was found at that address |
| Grey | Unknown | No reply while using `-Pn`, so the scanner cannot tell |

### Working with the results

- **Your Ports** shows whether each port you typed is open, closed (the device refused) or filtered (no reply, often a firewall). If you typed more than four, it lists only the open ones.
- **Open in browser** opens the selected device's web page. If several ports could have one, you choose from a list. Double-clicking a row opens the most likely page.
- **Comments** are saved and shown again in later scans. They follow the device's MAC address, so they stay with it if its IP changes. Without a MAC address, they follow the IP.
- **Right-click** a row to open it in a browser, or copy its IP or MAC address.
- **Click a column header** to sort.
- **Hide offline** hides devices that are down.
- **Export CSV** saves the list, with your comments, to a file that opens in Excel or another spreadsheet app. It matches what is on screen, so sort or hide offline devices first if you want.

MAC addresses and manufacturers are only visible for devices on your own subnet.

### Advanced options

![The advanced options](docs/images/advanced-options.png)

| Option | What it does |
| --- | --- |
| `-T4` | Faster timing, on by default. May miss devices on slow links. |
| `-Pn` | Checks ports without pinging first, to find devices that ignore ping. Slower. |
| `-sV` | Identifies the software and version on open ports. Slower. |
| `-O` | Guesses each device's operating system. Windows only. |
| `-n` | Skips name lookups. Faster, but the Name column stays empty. |

`-sV` and `-O` need at least one port to scan.

## Shortcuts

At the bottom right of the IP Setter tab:

- **Gear:** opens your computer's network settings.
- **Globe:** opens a terminal and pings Google, to check your internet connection.

At the bottom left is the app's version. Click it to [check for updates](#updates).

## Updates

Click the version number at the bottom left of the IP Setter tab. A window shows the installed and latest versions of IPSetter and Nmap.

![The Updates window](docs/images/updates.png)

If there is a newer IPSetter, click **Update and restart**. The app downloads it, checks that the file matches the one published on GitHub, replaces itself and opens again. Your presets and comments are kept.

- The app only checks for updates when you open this window.
- Nmap is not updated by the app. If it is missing or out of date, a button opens its download page.
- Versions 1.2.1 and older do not have this feature, so update those by hand once from the [Releases page](https://github.com/OtisLehawk/IPSetter/releases/latest).
- **macOS:** keep IPSetter in the Applications folder. It cannot update itself while running from Downloads.

## Windows and macOS differences

| | Windows | macOS |
| --- | --- | --- |
| Interface list | Also shows the hardware name | Also shows the device name, such as `en0` |
| Operating system guess (`-O`) | Available | Not available, because Nmap only allows it when run as root |
| Changes settings with | `netsh` | `networksetup` |

## Building

- **Windows:** run `windows\build.cmd`. It uses the C# compiler included with Windows, so there is nothing to install. See the [Windows README](windows/README.md) for more.
- **macOS:** open `IPSetter.xcodeproj` in Xcode and build.
