# IPSetter for Windows 11

Sets a static IP or DHCP on a selected network interface.

## Build

Double-click `build.cmd`, or run it from a terminal. It uses the C# compiler included with Windows, so nothing needs to be installed. The result is `bin\IPSetter.exe`.

## Run

Run `bin\IPSetter.exe` and accept the administrator prompt (Windows requires it to change IP settings).

## Differences from the macOS app

- Always dark themed.
- Uses `netsh` in place of `networksetup`.
- Errors from `netsh` are shown in a dialog, and only successful static changes count toward the stats.
- A blank gateway field sets no gateway.
- "Ping Google" pings continuously until you close the window or press Ctrl+C.
- DNS servers are not changed.
