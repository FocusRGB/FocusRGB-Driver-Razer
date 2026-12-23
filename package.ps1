$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$root = Join-Path $PSScriptRoot 'build/artifacts'
$publish = Join-Path $root 'publish/FocusRgb.Driver.Razer/release'
dotnet publish "$PSScriptRoot/src" -c Release --no-build --disable-build-servers
if ($LASTEXITCODE) { throw 'Publish failed' }

function Write-Checksums($files, $path, $base) {
    $lines = foreach ($file in $files) {
        $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        $name = if ($base) { $file.Substring($base.Length + 1).Replace('\', '/') } else { Split-Path $file -Leaf }
        "$hash  $name"
    }
    [IO.File]::WriteAllText($path, ($lines -join "`n") + "`n")
}

$names = 'focusrgb-plugin.json','focusrgb-settings.schema.json','LICENSE','FocusRgb.PluginSdk.dll',
    'models/blackwidow-v4-ansi.json','models/blackwidow-v4-iso.json',
    'FocusRgb.Driver.Razer.dll','FocusRgb.Driver.Razer.runtimeconfig.json','FocusRgb.Driver.Razer.deps.json'
$files = foreach ($name in $names) { Get-Item -LiteralPath (Join-Path $publish $name) }
$sums = Join-Path $publish 'SHA256SUMS'
Write-Checksums $files.FullName $sums $publish
$zip = Join-Path $root 'FocusRGB-Driver-Razer.zip'
$output = [IO.File]::Create($zip)
try {
    $archive = [IO.Compression.ZipArchive]::new($output, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in ($names + 'SHA256SUMS')) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $publish $name), $name)
        }
    } finally { $archive.Dispose() }
} finally { $output.Dispose() }

$manifest = Join-Path $publish 'focusrgb-plugin.json'
Write-Checksums @($zip, $manifest) (Join-Path $root 'SHA256SUMS')
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    foreach ($name in ($names + 'SHA256SUMS')) {
        if (!$archive.GetEntry($name)) { throw "Missing $name" }
    }
    $plugin = Get-Content $manifest -Raw | ConvertFrom-Json
    $settings = Get-Content "$publish/focusrgb-settings.schema.json" -Raw | ConvertFrom-Json
    if ($plugin.id -cne 'driver-razer' -or $plugin.contractVersion -cne '1.8' -or $plugin.schemaVersion -ne 1 -or
        $plugin.displayName -cne 'Razer' -or $plugin.devices.Count -ne 1 -or
        $plugin.devices[0].id -cne 'blackwidow-v4' -or $plugin.devices[0].type -cne 'Keyboard' -or
        $plugin.devices[0].displayName -cne 'Razer BlackWidow V4' -or
        ($plugin.roles -join ',') -cne 'driver' -or ($plugin.resources -join ',') -cne 'usb.hid' -or
        ($plugin.operatingSystems -join ',') -cne 'windows' -or ($plugin.architectures -join ',') -cne 'x64,arm64' -or
        $plugin.license -cne 'MIT' -or !$archive.GetEntry($plugin.entryPoint) -or
        $settings.schemaVersion -ne 1 -or $settings.fields[0].id -cne 'layout' -or $settings.fields.Count -ne 1 -or
        $settings.fields[0].type -cne 'string' -or $settings.fields[0].default -cne 'ansi' -or
        ($settings.fields[0].options.value -join ',') -cne 'ansi,iso' -or $settings.layout.Count -ne 3 -or
        $settings.layout[0].type -cne 'field' -or $settings.layout[0].id -cne 'layout') {
        throw 'Invalid driver manifest or settings schema'
    }
    foreach ($layout in 'ansi','iso') {
        $view = @($settings.layout | Where-Object { $_.visibleWhen.equals -ceq $layout })
        $asset = "models/blackwidow-v4-$layout.json"
        if ($view.Count -ne 1 -or $view[0].type -cne 'device-view' -or $view[0].visibleWhen.field -cne 'layout' -or
            $view[0].selectedDevice -cne 'blackwidow-v4' -or $view[0].ledsFile -cne $asset) {
            throw "Invalid device view for $layout"
        }
        $map = Get-Content -LiteralPath (Join-Path $publish $asset) -Raw | ConvertFrom-Json
        $count = if ($layout -eq 'ansi') { 132 } else { 133 }
        if ($map.zones.Count -ne 1 -or $map.zones[0].zoneId -cne 'main' -or $map.zones[0].leds.Count -ne $count) {
            throw "Invalid LED map for $layout"
        }
    }
    $checksums = Get-Content -LiteralPath $sums
    foreach ($entry in $archive.Entries) {
        $stream = $entry.Open()
        try {
            $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
            $expected = (Get-FileHash -LiteralPath (Join-Path $publish $entry.FullName) -Algorithm SHA256).Hash
            if ($entry.FullName -ne 'SHA256SUMS' -and $checksums -cnotcontains "$($actual.ToLowerInvariant())  $($entry.FullName)") {
                throw "Invalid checksum for $($entry.FullName)"
            }
            if ($actual -ne $expected) { throw "Corrupt entry $($entry.FullName)" }
        } finally { $stream.Dispose() }
    }
    Write-Output "Verified $zip"
} finally { $archive.Dispose() }
