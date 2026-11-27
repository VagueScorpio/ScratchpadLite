# RT-01 proof: a document archive can declare an entry far larger than the app
# can afford to hold, and until v1.12 nothing downstream capped what was read.
#
# PowerShell, not Python: this project allows C# and PowerShell only
# (CLAUDE.md, Section 0). It calls the real ScratchpadLite.Core.Limits.
#
# WHAT THIS SCRIPT ONCE CLAIMED, AND WHAT IS ACTUALLY TRUE
#
# The first version of this script reported both of the findings below as
# proved. The inspection of 19 November re-ran them and only one survived
# (IA-213); both corrections are kept here rather than deleted, because the way
# this script managed to report a false pass is the more useful lesson.
#
#   A. TRUE, and now fixed. An HONEST archive - every declared size truthful -
#      inside every documented limit still forced roughly 2x its entry size in
#      allocations, because both readers did MemoryStream + CopyTo + ToArray()
#      with no cap of their own. There was no image size constant anywhere in
#      Limits.cs. v1.12 added Limits.MaxImageBytes and Limits.ReadAtMost, and
#      section A below now calls ReadAtMost so the guard's refusal is part of
#      the output rather than something to take on trust.
#
#   B. FALSE on the shipped runtime. The claim was that forging the declared
#      uncompressed size defeats CheckZip and still delivers the full payload,
#      "8,192x the declared size". The measurement behind that figure came from
#      .NET Framework's ZipArchive. On .NET 10 a forged entry delivers exactly
#      the declared bytes and then stops: forging the header defeats the guard
#      and truncates the payload, so it amplifies nothing. Section B is kept
#      because the first half is still true - CheckZip compares two
#      attacker-supplied numbers to each other and never to reality - but it is
#      not an amplification.
#
# AND HOW IT CAME TO SAY OTHERWISE
#
#   Add-Type of a net10.0 assembly cannot work under Windows PowerShell 5.1,
#   which is .NET Framework. Every Limits call therefore threw "Unable to find
#   type", the catch around each one turned that into "REFUSED - ...", and
#   REFUSED reads exactly like the guard doing its job. The script never called
#   CheckZip at all. The preflight below exists so that can never happen again:
#   a call that cannot be made is a thrown error, not a quiet pass.
#
# Scale is kept small on purpose. This shows the flaw exists; it is not a
# payload. The amplification is linear in what the attacker puts in the file.
[CmdletBinding()]
param(
    # Above Limits.MaxImageBytes (64 MB) by default, so section A exercises the
    # cap instead of sitting under it.
    [int]$PayloadMB = 72,
    [string]$Repo
)

$ErrorActionPreference = 'Stop'

# $PSScriptRoot is empty inside a param block's default when the script is run
# as `powershell -File a\relative\path.ps1`, which threw before the preflight
# could say anything useful. Worked out after the param block instead.
if (-not $Repo) {
    $here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
    $Repo = Split-Path -Parent (Split-Path -Parent $here)
}

try { Add-Type -AssemblyName System.IO.Compression -ErrorAction Stop } catch { }
try { Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction Stop } catch { }

$coreDll = Join-Path $Repo 'src\ScratchpadLite.Core\bin\Release\net10.0\ScratchpadLite.Core.dll'
if (-not (Test-Path $coreDll)) {
    throw ("ScratchpadLite.Core.dll is not at $coreDll. " +
           'Build it first: dotnet build src\ScratchpadLite.Core -c Release')
}
# The preflight. A net10.0 assembly will not load under Windows PowerShell 5.1,
# which is .NET Framework, and the whole point of this script is to call the
# real guard - so refusing to run is the only honest outcome. Whether the call
# works is what gets tested, not $PSVersionTable, because the edition is the
# reason rather than the question.
$loadError = $null
try { Add-Type -Path $coreDll -ErrorAction Stop } catch { $loadError = $_.Exception }
if ($loadError -or -not ('ScratchpadLite.Core.Formats.Limits' -as [type])) {
    $why = if ($loadError) { "$($loadError.GetType().Name): $($loadError.Message)" } else { 'the type is not there' }
    throw ("ScratchpadLite.Core.dll did not load ($why). This script needs PowerShell 7 " +
           "or later on .NET 10; this is PowerShell $($PSVersionTable.PSVersion) " +
           "($($PSVersionTable.PSEdition)), which cannot load a net10.0 assembly. " +
           'Run it with pwsh.')
}
try { [ScratchpadLite.Core.Formats.Limits]::CheckDecodedFontSize(1) }
catch {
    throw ("Limits loaded but could not be called ($($_.Exception.GetType().Name)). " +
           'Every verdict below would have been a false REFUSED; refusing to run.')
}
Write-Host ("Limits is callable (MaxImageBytes {0:N0} bytes). PowerShell {1}." -f `
    [ScratchpadLite.Core.Formats.Limits]::MaxImageBytes, $PSVersionTable.PSVersion)

$work = Join-Path $env:TEMP ('rt01-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null

function New-Odt([string]$path, [int]$mb) {
    # A minimal ODT: mimetype first, then content.xml, then a large highly
    # compressible "image" entry. Built honestly - every declared size is true.
    $zip = [IO.Compression.ZipFile]::Open($path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        $e = $zip.CreateEntry('mimetype', [IO.Compression.CompressionLevel]::NoCompression)
        $s = New-Object IO.StreamWriter($e.Open()); $s.Write('application/vnd.oasis.opendocument.text'); $s.Dispose()

        $e = $zip.CreateEntry('content.xml')
        $s = New-Object IO.StreamWriter($e.Open())
        $s.Write('<?xml version="1.0"?><office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"/>')
        $s.Dispose()

        # Zeros compress ~1000:1 with deflate, so the ratio guard would trip at
        # 200. Mixing in a repeating pattern keeps the TRUE ratio under 200
        # while staying large: this is an honest archive the guard permits.
        $e = $zip.CreateEntry('Pictures/big.png')
        $out = $e.Open()
        $block = New-Object byte[] (1MB)
        $rnd = New-Object Random 1234
        # 1 in 512 bytes random: compresses well, but not 1000:1.
        for ($i = 0; $i -lt $block.Length; $i += 512) { $block[$i] = [byte]$rnd.Next(1, 255) }
        for ($i = 0; $i -lt $mb; $i++) { $out.Write($block, 0, $block.Length) }
        $out.Dispose()
    } finally { $zip.Dispose() }
}

$odt = Join-Path $work 'honest.odt'
New-Odt $odt $PayloadMB

"=== A. HONEST archive, every declared size true"
"file on disk:            {0:N0} bytes" -f (Get-Item $odt).Length

$zip = [IO.Compression.ZipFile]::OpenRead($odt)
try {
    foreach ($e in $zip.Entries) {
        $ratio = if ($e.CompressedLength -gt 0) { [math]::Round($e.Length / $e.CompressedLength, 1) } else { 0 }
        "  {0,-20} declared {1,12:N0}  compressed {2,10:N0}  ratio {3}" -f $e.FullName, $e.Length, $e.CompressedLength, $ratio
    }

    $verdict = 'PASSED - CheckZip raised nothing'
    try { [ScratchpadLite.Core.Formats.Limits]::CheckZip($zip) }
    catch { $verdict = "REFUSED - $($_.Exception.GetType().Name): $($_.Exception.Message)" }
    ""
    "Limits.CheckZip:         $verdict"

    # What the readers USED to do: stream.CopyTo(buffer); buffer.ToArray()
    $entry = $zip.GetEntry('Pictures/big.png')
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    $before = [GC]::GetTotalMemory($true)

    $s = $entry.Open()
    $buf = New-Object IO.MemoryStream
    $s.CopyTo($buf)
    $bytes = $buf.ToArray()        # the doubling the readers pay for
    $peak = [GC]::GetTotalMemory($false)

    ""
    "actual bytes read:       {0:N0}" -f $bytes.Length
    "declared by the archive: {0:N0}" -f $entry.Length
    "managed heap growth:     {0:N0} bytes" -f ($peak - $before)
    "amplification:           {0:N0}x the file on disk" -f ($peak - $before) / (Get-Item $odt).Length

    $s.Dispose(); $buf.Dispose(); $bytes = $null

    # And what they do now. Limits.ReadAtMost is the cap v1.12 added, and it is
    # called here rather than described, so the output says whether the guard
    # fires on this archive instead of leaving it to be assumed.
    [GC]::Collect()
    $s = $entry.Open()
    $guarded = 'PASSED - ReadAtMost returned the whole entry'
    try {
        $read = [ScratchpadLite.Core.Formats.Limits]::ReadAtMost(
            $s, [ScratchpadLite.Core.Formats.Limits]::MaxImageBytes, 'image')
        $guarded = "PASSED - {0:N0} bytes, under the {1:N0} byte cap" -f `
            $read.Length, [ScratchpadLite.Core.Formats.Limits]::MaxImageBytes
    }
    catch { $guarded = "REFUSED - $($_.Exception.GetType().Name): $($_.Exception.Message)" }
    $s.Dispose()
    ""
    "Limits.ReadAtMost:       $guarded"
    "  (REFUSED is the correct answer above the cap; this is the v1.12 fix for A)"
} finally { $zip.Dispose() }

[GC]::Collect()

# --- B. forged declared size -------------------------------------------------
# Patch the uncompressed-size field to a small lie in both the local header and
# the central directory. Everything else is left alone.
$forged = Join-Path $work 'forged.odt'
Copy-Item $odt $forged
$fb = [IO.File]::ReadAllBytes($forged)

function Patch-Sizes([byte[]]$b, [string]$name, [uint32]$lie) {
    $nameBytes = [Text.Encoding]::ASCII.GetBytes($name)
    $patched = 0
    for ($i = 0; $i -lt $b.Length - 46; $i++) {
        # central directory header: PK\x01\x02, uncompressed size at +24
        if ($b[$i] -eq 0x50 -and $b[$i+1] -eq 0x4B -and $b[$i+2] -eq 0x01 -and $b[$i+3] -eq 0x02) {
            $nameLen = [BitConverter]::ToUInt16($b, $i + 28)
            if ($nameLen -eq $nameBytes.Length) {
                $candidate = [Text.Encoding]::ASCII.GetString($b, $i + 46, $nameLen)
                if ($candidate -eq $name) {
                    [BitConverter]::GetBytes($lie).CopyTo($b, $i + 24)
                    $patched++
                }
            }
        }
        # local file header: PK\x03\x04, uncompressed size at +22
        if ($b[$i] -eq 0x50 -and $b[$i+1] -eq 0x4B -and $b[$i+2] -eq 0x03 -and $b[$i+3] -eq 0x04) {
            $nameLen = [BitConverter]::ToUInt16($b, $i + 26)
            if ($nameLen -eq $nameBytes.Length) {
                $candidate = [Text.Encoding]::ASCII.GetString($b, $i + 30, $nameLen)
                if ($candidate -eq $name) {
                    [BitConverter]::GetBytes($lie).CopyTo($b, $i + 22)
                    $patched++
                }
            }
        }
    }
    return $patched
}

$n = Patch-Sizes $fb 'Pictures/big.png' 4096
[IO.File]::WriteAllBytes($forged, $fb)

""
"=== B. FORGED archive: uncompressed size understated as 4,096 bytes"
"headers patched:         $n"

$zip2 = [IO.Compression.ZipFile]::OpenRead($forged)
try {
    $e2 = $zip2.GetEntry('Pictures/big.png')
    $ratio2 = if ($e2.CompressedLength -gt 0) { [math]::Round($e2.Length / $e2.CompressedLength, 4) } else { 0 }
    "  declared now:          {0:N0} bytes   compressed {1:N0}   ratio {2}" -f $e2.Length, $e2.CompressedLength, $ratio2

    $v2 = 'PASSED - CheckZip raised nothing'
    try { [ScratchpadLite.Core.Formats.Limits]::CheckZip($zip2) }
    catch { $v2 = "REFUSED - $($_.Exception.GetType().Name): $($_.Exception.Message)" }
    "Limits.CheckZip:         $v2"

    $v3 = 'PASSED'
    try { [ScratchpadLite.Core.Formats.Limits]::CheckDecodedFontSize($e2.Length) }
    catch { $v3 = "REFUSED - $($_.Exception.Message)" }
    "CheckDecodedFontSize:    $v3   (the ODT font path checks exactly this)"

    $s2 = $e2.Open()
    $buf2 = New-Object IO.MemoryStream
    $delivered = -1
    try {
        $s2.CopyTo($buf2)
        $delivered = $buf2.Length
        "actual bytes delivered:  {0:N0}   ({1:N0}x the declared size)" -f $buf2.Length, ($buf2.Length / $e2.Length)
    } catch {
        $delivered = $buf2.Length
        "read threw: $($_.Exception.GetType().Name): $($_.Exception.Message)"
        "  (bytes buffered before it threw: {0:N0})" -f $buf2.Length
    }
    $s2.Dispose(); $buf2.Dispose()

    # The conclusion, stated from what was just measured rather than from the
    # claim this script was written to make. On .NET 10 the forged entry
    # delivers the declared bytes and stops, so defeating the guard costs the
    # attacker the payload. The first version of this script read 8,192x here,
    # measured on .NET Framework, and reported it as a finding (IA-213).
    ""
    if ($delivered -le [int64]$e2.Length) {
        "VERDICT: forging the header defeated CheckZip and amplified NOTHING."
        "         {0:N0} bytes delivered against {1:N0} declared." -f $delivered, $e2.Length
        "         The guard reading attacker-declared metadata is still real (IA-015);"
        "         an amplification through it is not."
    }
    else {
        "VERDICT: {0:N0} bytes delivered against {1:N0} declared - amplification is real" -f `
            $delivered, $e2.Length
        "         on this runtime. Re-check IA-213, which measured otherwise on .NET 10."
    }
} finally { $zip2.Dispose() }

Remove-Item $work -Recurse -Force
