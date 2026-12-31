<#
Erzeugt aus den SVG-Vorlagen dieses Ordners die .ico-Dateien der IDE und App.png, siehe LIESMICH.md.
Braucht nur Windows PowerShell und Microsoft Edge (zeichnet die SVG unsichtbar im Hintergrund).
#>
param([string]$Ziel = (Join-Path $PSScriptRoot '..\..\SmaHo-C IDE\Resources'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$logoSize = 512   # App.png für den Info-Dialog
$edge = @("${env:ProgramFiles(x86)}", $env:ProgramFiles) | ForEach-Object { "$_\Microsoft\Edge\Application\msedge.exe" } |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (!$edge) { throw 'Microsoft Edge wurde nicht gefunden.' }

# "Name-16.svg" ist die eigene Zeichnung für 16 px, "Name.svg" gilt für alle Größen ohne eigene
$names = @(Get-ChildItem $PSScriptRoot -Filter *.svg | Where-Object BaseName -NotMatch '-\d+$' | ForEach-Object BaseName)

$work = Join-Path ([IO.Path]::GetTempPath()) ('SmaHo-C-Symbole-' + [guid]::NewGuid())
New-Item -ItemType Directory $work | Out-Null
$sheet = $null
try {
    # Alle Symbole auf ein Blatt: eine Zeile je Symbol, eine Spalte je Größe
    $html = '<!DOCTYPE html><style>img{position:absolute}</style>'
    for ($row = 0; $row -lt $names.Count; $row++) {
        for ($column = 0; $column -lt $sizes.Count; $column++) {
            $size = $sizes[$column]
            $file = Join-Path $PSScriptRoot "$($names[$row])-$size.svg"
            if (!(Test-Path $file)) { $file = Join-Path $PSScriptRoot "$($names[$row]).svg" }
            $html += "<img src='$(([Uri](Resolve-Path $file).Path).AbsoluteUri)' style='left:$($column * 256)px;top:$($row * 256)px;width:${size}px;height:${size}px'>"
        }
    }
    # Das große Logo in einer eigenen Zeile darunter
    $logoTop = $names.Count * 256
    $html += "<img src='$(([Uri](Join-Path $PSScriptRoot 'App.svg')).AbsoluteUri)' style='left:0;top:${logoTop}px;width:${logoSize}px;height:${logoSize}px'>"
    [IO.File]::WriteAllText("$work\blatt.html", $html)

    $arguments = '--headless=new', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1', '--default-background-color=00000000',
        "--user-data-dir=`"$work\profil`"", "--window-size=$($sizes.Count * 256),$($logoTop + $logoSize)",
        "--screenshot=`"$work\blatt.png`"", "`"$(([Uri]"$work\blatt.html").AbsoluteUri)`""
    Start-Process $edge $arguments -Wait -WindowStyle Hidden
    $sheet = New-Object Drawing.Bitmap "$work\blatt.png"

    New-Item -ItemType Directory -Force $Ziel | Out-Null
    for ($row = 0; $row -lt $names.Count; $row++) {
        $images = for ($column = 0; $column -lt $sizes.Count; $column++) {
            $size = $sizes[$column]
            $part = $sheet.Clone((New-Object Drawing.Rectangle ($column * 256), ($row * 256), $size, $size), 'Format32bppArgb')
            $stream = New-Object IO.MemoryStream
            if ($size -eq 256) {
                $part.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
            }
            else {
                # Kleine Größen unkomprimiert, das verstehen alle Programme: Kopf, Pixel von unten nach oben, leere Maske
                $writer = New-Object IO.BinaryWriter $stream
                foreach ($value in 40, $size, ($size * 2)) { $writer.Write([int]$value) }
                foreach ($value in 1, 32) { $writer.Write([int16]$value) }
                foreach ($value in 1..6) { $writer.Write([int]0) }
                for ($y = $size - 1; $y -ge 0; $y--) {
                    for ($x = 0; $x -lt $size; $x++) { $writer.Write($part.GetPixel($x, $y).ToArgb()) }
                }
                $writer.Write((New-Object byte[] ([Math]::Ceiling($size / 32) * 4 * $size)))
            }
            $part.Dispose()
            , $stream.ToArray()
        }

        $ico = New-Object IO.MemoryStream
        $writer = New-Object IO.BinaryWriter $ico
        foreach ($value in 0, 1, $sizes.Count) { $writer.Write([int16]$value) }
        $offset = 6 + 16 * $sizes.Count
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $side = [byte]($sizes[$i] % 256)   # 0 steht für 256
            foreach ($value in $side, $side, 0, 0) { $writer.Write([byte]$value) }
            foreach ($value in 1, 32) { $writer.Write([int16]$value) }
            foreach ($value in $images[$i].Length, $offset) { $writer.Write([int]$value) }
            $offset += $images[$i].Length
        }
        foreach ($image in $images) { $writer.Write([byte[]]$image) }
        [IO.File]::WriteAllBytes((Join-Path (Resolve-Path $Ziel).Path "$($names[$row]).ico"), $ico.ToArray())
        "$($names[$row]).ico"
    }

    $logo = $sheet.Clone((New-Object Drawing.Rectangle 0, $logoTop, $logoSize, $logoSize), 'Format32bppArgb')
    $logo.Save((Join-Path (Resolve-Path $Ziel).Path 'App.png'), [Drawing.Imaging.ImageFormat]::Png)
    $logo.Dispose()
    'App.png'
}
finally {
    if ($sheet) { $sheet.Dispose() }
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
