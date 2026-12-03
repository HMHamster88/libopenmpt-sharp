# Dev-only helper: wrap a module in a minimal Unreal UMX package (version 63)
# for container-loader testing. Not part of the shipped library.
param(
    [Parameter(Mandatory = $true)][string]$Module,
    [Parameter(Mandatory = $true)][string]$Out
)

$payload = [IO.File]::ReadAllBytes((Resolve-Path $Module))

function Enc-Index([long]$value) {
    $signed = $value -lt 0
    $magnitude = [long][Math]::Abs($value)
    $bytes = New-Object System.Collections.Generic.List[byte]
    $first = [byte]($magnitude -band 0x3F)
    $rest = $magnitude -shr 6
    if ($signed) { $first = $first -bor 0x80 }
    if ($rest -ne 0) { $first = $first -bor 0x40 }
    $bytes.Add($first)
    while ($rest -ne 0) {
        $b = [byte]($rest -band 0x7F)
        $rest = $rest -shr 7
        if ($rest -ne 0) { $b = $b -bor 0x80 }
        $bytes.Add($b)
    }
    return ,$bytes
}

function Utf8-Bytes([string]$text) {
    return ,([Text.Encoding]::ASCII.GetBytes($text))
}

$names = @("music", "none")
$nameTable = New-Object System.Collections.Generic.List[byte]
foreach ($name in $names) {
    $nameBytes = Utf8-Bytes $name
    $nameTable.AddRange($nameBytes)
    $nameTable.Add(0)
    $nameTable.AddRange([BitConverter]::GetBytes([uint32]0))
}

# Import table: one entry whose object name is "music".
$importTable = New-Object System.Collections.Generic.List[byte]
$importTable.AddRange((Enc-Index 0))      # class package
$importTable.AddRange((Enc-Index 0))      # class name
$importTable.AddRange([BitConverter]::GetBytes([uint32]0)) # package (version >= 60)
$importTable.AddRange((Enc-Index 0))      # object name -> "music"

# Object payload header for packageVersion 63:
# property index ("none" = 1), then ReadIndex(0) + 4 bytes, then data size, data.
$objectData = New-Object System.Collections.Generic.List[byte]
$objectData.AddRange((Enc-Index 1))
$objectData.AddRange((Enc-Index 0))
$objectData.AddRange([byte[]](0, 0, 0, 0))
$objectData.AddRange((Enc-Index $payload.Length))
$objectData.AddRange($payload)

$headerSize = 36
$nameOffset = $headerSize
$importOffset = $nameOffset + $nameTable.Count
$exportOffset = $importOffset + $importTable.Count
$objectOffset = $exportOffset + 64  # reserve room for the export entry
$objSize = $objectData.Count

$exportTable = New-Object System.Collections.Generic.List[byte]
$exportTable.AddRange((Enc-Index -1))     # object class -> classes[0] = "music"
$exportTable.AddRange((Enc-Index 0))      # object parent
$exportTable.AddRange([BitConverter]::GetBytes([uint32]0)) # internal package
$exportTable.AddRange((Enc-Index 0))      # object name -> "music"
$exportTable.AddRange([BitConverter]::GetBytes([uint32]0)) # flags
$exportTable.AddRange((Enc-Index $objSize))
$exportTable.AddRange((Enc-Index $objectOffset))

if ($exportTable.Count -gt ($objectOffset - $exportOffset)) {
    throw "export entry does not fit in reserved space"
}

$outBytes = New-Object System.Collections.Generic.List[byte]
$outBytes.AddRange([BitConverter]::GetBytes([uint32]0x9E2A83C1L))
$outBytes.AddRange([BitConverter]::GetBytes([uint16]63))  # package version
$outBytes.AddRange([BitConverter]::GetBytes([uint16]0))   # license mode
$outBytes.AddRange([BitConverter]::GetBytes([uint32]0))   # flags
$outBytes.AddRange([BitConverter]::GetBytes([uint32]$names.Count))
$outBytes.AddRange([BitConverter]::GetBytes([uint32]$nameOffset))
$outBytes.AddRange([BitConverter]::GetBytes([uint32]1))   # export count
$outBytes.AddRange([BitConverter]::GetBytes([uint32]$exportOffset))
$outBytes.AddRange([BitConverter]::GetBytes([uint32]1))   # import count
$outBytes.AddRange([BitConverter]::GetBytes([uint32]$importOffset))

$outBytes.AddRange($nameTable)
$outBytes.AddRange($importTable)
$outBytes.AddRange($exportTable)
while ($outBytes.Count -lt $objectOffset) { $outBytes.Add(0) }
$outBytes.AddRange($objectData)

[IO.File]::WriteAllBytes($Out, $outBytes.ToArray())
Write-Output "wrote $Out ($($outBytes.Count) bytes)"

