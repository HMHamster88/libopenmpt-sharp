param(
    [Parameter(Mandatory = $true)][string]$Module,
    [Parameter(Mandatory = $true)][int]$Frame,
    [int]$Rate = 48000
)

$env:PROBE_RATE = "$Rate"
try {
    for ($ch = 0; $ch -lt 32; $ch++) {
        $n = (& .oracle\probe\probe.exe $Module 0 posdump $ch ($Frame - 1) $Frame 1 2>$null |
              Select-String '^POS ' | Select-Object -Last 1).Line
        if (-not $n) { continue }
        $m = (& dotnet tools\ModuleDump\bin\Release\net8.0\ModuleDump.dll --rate $Rate --frames ($Frame - 1) $Frame $ch $Module 2>&1 |
              Select-String '^F ' | Select-Object -Last 1).Line
        if (-not $m) { continue }

        function Field($line, $name) {
            $mm = [regex]::Match($line, "$name=(-?\d+)")
            if ($mm.Success) { return $mm.Groups[1].Value } else { return '' }
        }

        $nlen = Field $n ' len'; $mlen = Field $m 'len'
        if ($nlen -eq '0' -and $mlen -eq '0') { continue }

        $fields = [ordered]@{
            left = @((Field $n 'left'), (Field $m 'lv'))
            row = @((Field $n 'row'), (Field $m 'row'))
            tick = @((Field $n 'tick'), (Field $m 'tick'))
            smp = @((Field $n 'smp'), (Field $m 'smp'))
            pos = @((Field $n 'pos'), (Field $m 'pos'))
            inc = @((Field $n 'inc'), (Field $m 'inc'))
            per = @((Field $n 'period'), (Field $m 'period'))
            newL = @((Field $n 'newL'), (Field $m 'nl'))
            ramp = @((Field $n 'ramp'), (Field $m 'nr'))
            len = @($nlen, $mlen)
            fl = @((Field $n 'flags'), (Field $m 'flags'))
            vol = @((Field $n 'vol'), (Field $m 'vol'))
            rl = @((Field $n 'rlv'), (Field $m 'rl'))
            pan = @((Field $n 'pan'), (Field $m 'rpan'))
        }
        $diff = $false
        foreach ($k in $fields.Keys) {
            if ($fields[$k][0] -ne $fields[$k][1]) { $diff = $true }
        }
        if ($diff) {
            $parts = foreach ($k in $fields.Keys) {
                if ($fields[$k][0] -ne $fields[$k][1]) {
                    "$k=$($fields[$k][0])/$($fields[$k][1])"
                }
            }
            "ch$ch  " + ($parts -join '  ')
        }
    }
}
finally {
    Remove-Item Env:PROBE_RATE -ErrorAction SilentlyContinue
}
