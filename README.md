# Lehawk's IPSetter

Sets a network interface to a static IP or DHCP, pings a device so you can see when it comes up, and scans a network. For Windows 11 and macOS 13 or later.

## Download

Get the latest version from the [Releases page](https://github.com/OtisLehawk/IPSetter/releases/latest).

- **Windows:** download `IPSetter.exe` and run it. It asks for administrator rights. The app is not code-signed, so Windows may warn you: choose **More info**, then **Run anyway**.
- **macOS:** download `IPSetter-macOS.zip`, unzip it and move IPSetter to Applications. The app is not notarized by Apple, so the first launch is blocked: open **System Settings > Privacy & Security** and choose **Open Anyway**.

The IP Scanner needs [Nmap](https://nmap.org/download.html) installed.

## Features

- Preset or typed IP, subnet and gateway, or DHCP
- Connected interfaces marked with a green dot
- Optional ping of the gateway or a custom IP
- IP Scanner with port checks, comments and open-in-browser
- Shortcuts to network settings and to ping Google

On macOS the scanner has no operating system guess (`-O`), because Nmap only allows it when run as root.

## Releasing

Push a tag such as `v1.0`, or create a release with a new tag on GitHub. The Build workflow compiles both apps and attaches them to the release.
