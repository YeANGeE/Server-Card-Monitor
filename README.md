# Spectrum Resource Monitor

A Windows tray app for monitoring NVIDIA GPUs and storage on Linux servers over SSH. The first launch has an empty server list. Local preferences and SSH credentials are never included in a release.

## Run

1. Extract the entire Windows x64 ZIP into a permanent folder and open **ResourceMonitor.exe**. Requires Windows 10 or 11, .NET Framework 4.8 and the Windows OpenSSH Client.
2. Verify the server's SSH fingerprint with its administrator. Use the Windows OpenSSH client to connect once and confirm that key-based login works. Existing SSH aliases, jump hosts and ssh-agent are supported. The app uses strict host key checking.
3. Select the **Settings** gear beside Minimize, then **Add**. Enter a display name and an IP address, hostname or SSH alias. You can paste an endpoint such as \`192.0.2.10:2222\` or \`[2001:db8::10]:2222\`. Bare IPv6 addresses use the separate port field. If both fields specify a port, they must agree. Leave the account and port blank to use your SSH configuration. You may select a private key file or supply a custom known-hosts path. Only their paths are stored locally.
4. Save and click **Install / repair** on that server's card. It installs the bundled agent under `~/.local/share/spectrum-resource-monitor` using your SSH account. No sudo is needed. Linux requires Python 3.7+, a compatible NVIDIA driver with recent NVML memory and process APIs, GNU df, and util-linux flock. Remote diagnostics from SSH, NVML and the operating system are shown verbatim.
5. Click **Refresh** for one server or use the page-level refresh button for all servers. The storage page has its own repair and refresh actions. Close the window to keep monitoring in the tray. Double-click the tray icon to reopen, or select **Exit** from its menu.

## GPU processes

Click the list button next to a GPU number to see the processes on that card and the Linux account that owns each process. The popover updates when the next GPU sample arrives. Executable and identifiable script names retain their original extensions.

If you are upgrading from an earlier version, click **Install / repair** on each server in the GPU view to update its agent.

## Preferences and alerts

Settings has sliders and matching editable number fields. Both inputs change the same value. GPU sampling defaults to 30 seconds (range 5–86400), storage sampling to 300 seconds (15–86400), background transparency to 14% with a 50% maximum by default. Set the maximum from 0 to 100%. The transparency slider divides the selected range into 100 equal steps. Typed values round to the nearest step; a zero maximum sets transparency to zero. Save applies the intervals to configured agents and remembers the settings. Cancel discards edits. The SSH port can also be entered or adjusted with a slider; leave it blank to inherit the SSH profile. Future numeric preferences should use the same NumericSetting control in Settings.

The remote agent runs under the SSH account and samples both resources independently. After a server restarts, the next successful desktop connection starts its agent again. Clients sharing an account and host also share that agent’s sampling intervals. The desktop retrieves cached results at the shorter configured interval. Manual refresh requests a current measurement. Clocks on the client and server should agree.

An idle GPU must have no reported processes, zero utilization and at most 64 MiB used in two consecutive scheduled samples. Each idle period triggers one Windows notification. Mute applies to this session. Use the dashboard button or right-click the tray icon and select **Turn off notifications**. Both controls show the same localized tooltip and restore alerts with another click. The tray menu includes a notification test. Windows notification preferences and Focus settings control delivery.

Settings offers nine interface options in country-name order. China groups Simplified Chinese (Chinese mainland), Traditional Chinese (Hong Kong and Macao, China) and Traditional Chinese (Taiwan, China). France, Germany, Japan, South Korea, Spain and the United States follow. The two Traditional Chinese variants have distinct vocabulary. The initial language follows the Windows UI language if supported, otherwise English. Enable **Start at Windows sign-in** to start minimized. Preferences and notification history are local to the Windows account under `%LOCALAPPDATA%\SpectrumResourceMonitor`.

## Build from source

Run `.\build.ps1` from PowerShell on 64-bit Windows with .NET Framework 4.8 installed. The portable application is written to `dist`. No third-party packages or network access are required to build.

