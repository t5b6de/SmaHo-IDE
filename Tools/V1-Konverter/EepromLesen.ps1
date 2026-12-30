<#
.SYNOPSIS
Liest das EEPROM einer SmaHo-C-Steuerung (Firmware 1.x und 2.x) in eine 64-KB-Datei.

.DESCRIPTION
Sendet ausschließlich INFO_REQ (0x05) und READ_EE (0x0A). Die Firmware 1.x nimmt Schreibbefehle ohne Schutz an,
deshalb gibt es hier bewusst keinen Weg, einen anderen Befehl zu senden. ENTER_CFG ist zum Lesen nicht nötig.
Die Datei entsteht erst, wenn alle 512 Seiten mit richtiger Prüfsumme gelesen sind.
#>
param(
    [Parameter(Mandatory)] [string] $Adresse,
    [int] $Port = 8234,
    [string] $Datei = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) "SmaHo-EEPROM-$(Get-Date -Format 'yyyy-MM-dd-HHmmss').bin")
)

$ErrorActionPreference = 'Stop'
$pageCount = 512
$pageSize = 128
$maxAttempts = 5
$timeoutMs = 1000

if (Test-Path -LiteralPath $Datei) { throw "Die Datei gibt es schon, sie wird nicht überschrieben: $Datei" }

function Get-Crc8([byte[]] $Data, [int] $Offset, [int] $Count) {
    $crc = 0
    for ($i = $Offset; $i -lt $Offset + $Count; $i++) {
        $crc = $crc -bxor $Data[$i]
        for ($bit = 0; $bit -lt 8; $bit++) {
            if ($crc -band 1) { $crc = ($crc -shr 1) -bxor 0x8C } else { $crc = $crc -shr 1 }
        }
    }
    $crc
}

# Einzige Stellen, die etwas senden
function Send-InfoRequest { $stream.Write([byte[]](0x5A, 1, 0x05), 0, 3) }
function Send-ReadRequest([int] $Page) { $stream.Write([byte[]](0x5A, 3, 0x0A, ($Page -shr 8), ($Page -band 0xFF)), 0, 5) }

# Wartet auf ein Paket mit diesem Befehl und überspringt alle anderen; $null bei Zeitüberschreitung
function Receive-Packet([byte] $Command, [int] $DataLength) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($clock.ElapsedMilliseconds -lt $timeoutMs) {
        while ($script:buffer.Count -ge 2) {
            $length = $script:buffer[1]
            if ($script:buffer[0] -ne 0x5A -or $length -lt 1 -or $length -gt 150) { $script:buffer.RemoveAt(0); continue }
            if ($script:buffer.Count -lt 2 + $length) { break }
            $packet = $script:buffer.GetRange(2, $length).ToArray()
            $script:buffer.RemoveRange(0, 2 + $length)
            if ($packet[0] -eq $Command -and $length -eq 1 + $DataLength) { return , $packet }
        }

        if ($client.Client.Poll(20000, [Net.Sockets.SelectMode]::SelectRead)) {
            $count = $stream.Read($chunk, 0, $chunk.Length)
            if ($count -eq 0) { throw 'Die Steuerung hat die Verbindung beendet.' }
            for ($i = 0; $i -lt $count; $i++) { $script:buffer.Add($chunk[$i]) }
        }
    }
    $null
}

$script:buffer = New-Object 'System.Collections.Generic.List[byte]'
$chunk = New-Object byte[] 1024
$image = New-Object byte[] ($pageCount * $pageSize)
$client = New-Object Net.Sockets.TcpClient
try {
    if (-not $client.ConnectAsync($Adresse, $Port).Wait(5000)) { throw "Keine Verbindung zu ${Adresse}:$Port." }
    $client.NoDelay = $true
    $stream = $client.GetStream()

    $info = $null
    for ($attempt = 1; $null -eq $info -and $attempt -le $maxAttempts; $attempt++) {
        Send-InfoRequest
        $info = Receive-Packet 0xA5 4
    }
    if ($null -eq $info) { throw 'Die Steuerung antwortet nicht. Ist ioBroker noch verbunden?' }
    $version = "$($info[3]).$($info[4])"
    Write-Host "Verbunden: Hardware $($info[1]).$($info[2]), Software $version"

    for ($page = 0; $page -lt $pageCount; $page++) {
        $isRead = $false
        for ($attempt = 1; -not $isRead -and $attempt -le $maxAttempts; $attempt++) {
            if ($attempt -gt 1) { $script:buffer.Clear() }
            Send-ReadRequest $page
            $answer = Receive-Packet 0xAA 131
            if ($null -ne $answer -and (256 * $answer[1] + $answer[2]) -eq $page -and (Get-Crc8 $answer 3 $pageSize) -eq $answer[131]) {
                [Array]::Copy($answer, 3, $image, $page * $pageSize, $pageSize)
                $isRead = $true
            }
        }
        if (-not $isRead) { throw "Seite $page ließ sich nach $maxAttempts Versuchen nicht lesen. Es wurde keine Datei geschrieben." }
        Write-Progress -Activity 'EEPROM lesen' -Status "Seite $($page + 1) von $pageCount" -PercentComplete (100 * ($page + 1) / $pageCount)
    }
    Write-Progress -Activity 'EEPROM lesen' -Completed
}
finally {
    $client.Close()
}

$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Datei)
[IO.File]::WriteAllBytes($target, $image)
Write-Host "Fertig: $target ($($image.Length) Byte, Software $version)"
if (@($image | Where-Object { $_ -ne 0xFF }).Count -eq 0) { Write-Warning 'Das EEPROM ist leer (alles 0xFF).' }
