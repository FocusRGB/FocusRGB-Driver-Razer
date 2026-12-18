# FocusRGB Razer driver

This standalone Windows x64/ARM64 driver targets the wired Razer BlackWidow V4
(`1532:0287`) on FocusRGB protocol 1.6 and .NET 10. Physical keyboard verification is pending.
Other product IDs, including `0099`, are excluded.

## Install and configure

1. Keep Razer Synapse running for macros, extra keys and media controls. Disable Chroma lighting
   for this keyboard and stop any other RGB software controlling it. Use one lighting writer.
2. Install `FocusRGB-Driver-Razer.zip` through FocusRGB's custom ZIP installation and enable
   the driver. USB HID access is required. Only the lighting interface `MI_03` is opened.
3. In Configure, set **Keyboard layout** to `ansi` (default, 114 keys) or `iso` (115 keys).
   Save and restart the driver. Invalid values log a diagnostic and select ANSI.
4. In Devices, place the **main** zone and apply native setup. The keys and 18 underglow LEDs
   move together, with nine LEDs along each side. Both axes of the 25 × 9 grid are divided
   by 24 so horizontal and vertical steps have equal spacing. Recheck placement after changing
   the layout.

The driver generates the informational `ledMap` from the active layout in `defaults.json`
at startup. It lists hardware matrix indices and labels. Edits in Configure have no effect
on output. A saved value can hide the refreshed map. Reopen Configure and use **Reset**
to view the active map. Reset also resets the layout field, so reselect ISO before saving
or cancel to leave settings unchanged.

Discovery repeats every five seconds. The driver uses a normalized USB serial for identity.
Missing or duplicate serials prevent output. Known disconnected keyboards appear offline.
Each frame sends all seven matrix rows for the keys and underglow together.

## Release and recovery

Release waits for the current write and requests hardware lighting mode. A failed restore
returns `unavailable`. Keep other lighting writers disabled until recovery. After about two
seconds without frames a watchdog requests hardware mode without replaying frames.

The keyboard has no guaranteed firmware timeout. A driver crash or blocked USB call can leave
the last colors displayed. Stop the driver, unplug and reconnect the keyboard to reset it,
then check normal lighting. Restart the driver and approve recovery in FocusRGB before
resuming control. Re-enable Chroma only after giving up FocusRGB control.

## Build and verify

Use the .NET SDK in `global.json` and PowerShell. The runtime dependency is
`FocusRgb.PluginSdk` 1.6.0 from nuget.org. Local builds require no sibling checkout.

```powershell
$env:MSBUILDDISABLENODEREUSE = '1'
dotnet restore Razer.slnx
dotnet build Razer.slnx -c Release --no-restore --disable-build-servers
dotnet test --solution Razer.slnx -c Release --no-build
powershell -NoProfile -ExecutionPolicy Bypass -File package.ps1
dotnet build-server shutdown
```

The ZIP and SHA-256 checksums are under `build/artifacts/`. CI runs the Python probe from
`FocusRGB/FocusRGB@spec-v1.6.0` against the test executable with `--fake-hid`. Both unit tests
and conformance use simulated HID reports.

Manual checks on the target keyboard should cover static and canvas colors, key positions,
both underglow edges, macros and media controls with Synapse running, zone exclusion,
release, frame inactivity and unplug/reconnect recovery.
