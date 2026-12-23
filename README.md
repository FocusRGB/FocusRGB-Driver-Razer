# FocusRGB Razer driver

This standalone Windows x64/ARM64 driver targets the wired Razer BlackWidow V4
(`1532:0287`) on FocusRGB protocol 1.8 and .NET 10. Physical keyboard verification is pending.
Other product IDs, including `0099`, are excluded.

## Install and configure

1. Keep Razer Synapse running for macros, extra keys and media controls. Disable Chroma lighting
   for this keyboard and stop any other RGB software controlling it. Use one lighting writer.
2. Install `FocusRGB-Driver-Razer.zip` through FocusRGB's custom ZIP installation. Select
   **Razer BlackWidow V4** and enable **Razer**. If an earlier installation has no model
   selection, reinstall and select the keyboard. The driver requires this selection before
   scanning USB HID devices. Only the lighting interface `MI_03` is opened.
3. In Configure, choose **ANSI** (default, 114 keys) or **ISO** (115 keys) from **Keyboard layout**.
   The map switches immediately, even while the driver is stopped. Hover over an LED to see
   its label, ID, zone and physical index. Click to pin its details. Save and restart the
   driver to apply the layout to hardware. Invalid layout values log a diagnostic and use ANSI.
4. In Devices, place the **main** zone and apply native setup. The keys and 18 underglow LEDs
   move together, with nine LEDs along each side. Both axes of the 24 × 9 grid are divided
   by 23 so horizontal and vertical steps have equal spacing. Recheck placement after changing
   the layout.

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
`FocusRgb.PluginSdk` 1.8.0 from nuget.org. Local builds require no sibling checkout.

```powershell
$env:MSBUILDDISABLENODEREUSE = '1'
dotnet restore Razer.slnx
dotnet build Razer.slnx -c Release --no-restore --disable-build-servers
dotnet test --solution Razer.slnx -c Release --no-build
powershell -NoProfile -ExecutionPolicy Bypass -File package.ps1
dotnet build-server shutdown
```

The ZIP and SHA-256 checksums are under `build/artifacts/`. The package check verifies
the manifest, settings schema, both maps under `models/` and archived file hashes.

For the same fake-HID conformance check as CI, use Python 3.13 and the conformance kit
from `FocusRGB/FocusRGB@spec-v1.8.0` (shown here in a sibling FocusRGB checkout).

```powershell
python ../FocusRGB/sdk/conformance/plugin-conformance.py --plugin-id driver-razer --contract 1.8 --device blackwidow-v4 `
  -- dotnet build/artifacts/bin/FocusRgb.Driver.Razer.Tests/release/FocusRgb.Driver.Razer.Tests.dll --fake-hid
```

Manual checks on the target keyboard should cover static and canvas colors, key positions,
both underglow edges, macros and media controls with Synapse running, zone exclusion,
release, frame inactivity and unplug/reconnect recovery.
