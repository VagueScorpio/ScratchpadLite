# Scratchpad Lite build script (Section 11.2).
#
#   powershell -ExecutionPolicy Bypass -File build\build.ps1
#
# Switches:
#   -SkipTests        publish without running the test projects first
#   -MeasureVariants  also run the three-way publish measurement in Section 11.1
#
# PowerShell is the only scripting language used here, because it is already on
# every Windows PC (Section 0: no other runtimes, even for helpers).

[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$MeasureVariants
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$distRoot = Join-Path $repo 'dist'
$distApp = Join-Path $distRoot 'ScratchpadLite'

function Step($text) { Write-Host "`n=== $text ===" -ForegroundColor Cyan }

# ---------------------------------------------------------------- 1. version --
Step 'Version'
$propsPath = Join-Path $repo 'Directory.Build.props'
$version = ([xml](Get-Content $propsPath)).Project.PropertyGroup.Version
if (-not $version) { throw "No <Version> found in $propsPath" }
Write-Host "Version $version (from Directory.Build.props)"

# A pushed tag names the release; <Version> names the two zips inside it, and
# nothing compared the two (IA-211). Pushing v1.12 without bumping the props
# file produced a release called v1.12 carrying ScratchpadLite-v1.11-*.zip, and
# the workflow's fail_on_unmatched_files could not notice, because dist\*.zip
# still matched. Checked here rather than in the workflow so a local run of the
# same script sees the same rule.
if ($env:GITHUB_REF_NAME -and $env:GITHUB_REF_NAME -like 'v*') {
    if ($env:GITHUB_REF_NAME -ne "v$version") {
        throw ("Tag $($env:GITHUB_REF_NAME) does not match <Version> $version in " +
               'Directory.Build.props. Bump the version and retag, or delete the tag.')
    }
    Write-Host "Tag $($env:GITHUB_REF_NAME) matches <Version>."
}

# Both zips are written with these helpers rather than Compress-Archive, which
# stores backslash entry names against ZIP APPNOTE 4.4.17.1 (IA-215). Info-ZIP
# warns and extracts anyway, .NET extracts silently, but a published archive
# should not need either tool's goodwill.
#
# Windows PowerShell 5.1 needs the assembly loading; PowerShell 7, which is what
# the CI job uses, already has the type and refuses this name. Either way the
# check below is what decides.
try { Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction Stop } catch { }
if (-not ('System.IO.Compression.ZipFile' -as [type])) {
    throw 'System.IO.Compression.ZipFile is not available, so the zips cannot be written.'
}

function New-ZipFromDirectory($sourceDir, $destination, $prefix) {
    $base = (Resolve-Path $sourceDir).Path.TrimEnd('\')
    $archive = [IO.Compression.ZipFile]::Open($destination, 'Create')
    try {
        foreach ($file in Get-ChildItem $sourceDir -Recurse -File -Force | Sort-Object FullName) {
            $relative = $file.FullName.Substring($base.Length + 1).Replace('\', '/')
            $name = if ($prefix) { "$prefix/$relative" } else { $relative }
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive, $file.FullName, $name, 'Optimal') | Out-Null
        }
    }
    finally { $archive.Dispose() }
}

function Get-Median($values) {
    # Four runs have no single middle value, and the old Floor(count / 2) index
    # returned the third smallest of four - a figure biased upward by
    # construction, and the one published in CHANGELOG.txt as evidence against
    # the 1.0 s budget (IA-216). The historical numbers are left as they were
    # recorded: they were measured with the old formula, and retro-editing them
    # would misreport what was run.
    $sorted = @($values | Sort-Object)
    $half = [int][math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2 -eq 1) { return $sorted[$half] }
    return ($sorted[$half - 1] + $sorted[$half]) / 2
}

function Copy-TextDocument($from, $to) {
    # .gitattributes states the intent in as many words - keep text files CRLF
    # "in the working tree and in the shipped zip" - and Copy-Item shipped
    # whatever endings happened to be on disk, which sent five of the six
    # documents out LF (IA-214). Normalised on the way into dist, so the
    # guarantee holds however the tree was last saved.
    #
    # The bytes go through ISO-8859-1, which maps every byte to one character
    # and back again unchanged. That keeps a UTF-8 em dash, and a BOM if there
    # is one, exactly as it was: the only bytes this touches are CR and LF.
    $latin1 = [Text.Encoding]::GetEncoding(28591)
    $text = $latin1.GetString([IO.File]::ReadAllBytes($from))
    $text = [regex]::Replace($text, "`r`n|`r|`n", "`r`n")
    [IO.File]::WriteAllBytes($to, $latin1.GetBytes($text))
}

# ------------------------------------------------------------------ 2. tests --
if ($SkipTests) {
    Write-Warning 'Tests skipped (-SkipTests). A phase gate must never skip them.'
}
else {
    Step 'Tests'
    foreach ($project in @('tests\ScratchpadLite.Core.Tests', 'tests\ScratchpadLite.App.Tests')) {
        Write-Host "dotnet test $project"
        dotnet test (Join-Path $repo $project) -c Release --nologo
        if ($LASTEXITCODE -ne 0) { throw "Tests failed in $project" }
    }
}

# ---------------------------------------------------------------- 3. publish --
Step 'Publish'
if (Test-Path $distRoot) { Remove-Item $distRoot -Recurse -Force }
dotnet publish (Join-Path $repo 'src\ScratchpadLite.App') -c Release -r win-x64 -o $distApp --nologo
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }

# ------------------------------------------------------------------ 4. fonts --
# The bundle is copied in, and nothing in the repo fonts folder is ever changed.
Step 'Font bundle'
$distFonts = Join-Path $distApp 'fonts'
New-Item -ItemType Directory -Path $distFonts -Force | Out-Null
Copy-Item (Join-Path $repo 'src\ScratchpadLite.App\Resources\font-folder-README.txt') `
    (Join-Path $distFonts 'README.txt') -Force

$repoFonts = Join-Path $repo 'fonts'
$bundle = @(Get-ChildItem $repoFonts -Recurse -File -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -ne 'README.txt' })
if ($bundle.Count -eq 0) {
    Write-Host 'The fonts folder holds no bundle yet; shipping the README only.'
}
else {
    foreach ($f in $bundle) {
        $relative = $f.FullName.Substring($repoFonts.Length).TrimStart('\')
        $target = Join-Path $distFonts $relative
        New-Item -ItemType Directory -Path (Split-Path $target -Parent) -Force | Out-Null
        Copy-Item $f.FullName $target -Force
    }
    $bundleMb = [math]::Round(($bundle | Measure-Object -Sum Length).Sum / 1MB, 1)
    Write-Host "Copied $($bundle.Count) font files ($bundleMb MB)"
}

# --------------------------------------------------------- 5. font licenses --
Step 'FONT_LICENSES.txt'
# Section 6.6.6: regenerated from the bundle through FontInspector, flagging any
# font with no license text and any whose license forbids redistribution.
#
# The published .exe generates it, rather than this script reading font tables
# itself: the reader already exists in Core, and a second one in PowerShell
# would be a second thing to keep right. --font-licenses writes the file and
# exits without showing a window.
$licenses = Join-Path $repo 'FONT_LICENSES.txt'
$publishedExe = Join-Path $distApp 'ScratchpadLite.exe'

if (Test-Path $publishedExe) {
    Start-Process -FilePath $publishedExe `
        -ArgumentList '--font-licenses', "`"$licenses`"" `
        -Wait -NoNewWindow

    if (Test-Path $licenses) {
        $flagged = Select-String -Path $licenses -Pattern 'NEEDS A DECISION' -Quiet
        if ($flagged) {
            Write-Warning 'Some bundled fonts are flagged. See the top of FONT_LICENSES.txt.'
        } else {
            Write-Host 'Regenerated, nothing flagged.'
        }
    } else {
        Write-Warning 'FONT_LICENSES.txt was not written; see data\logs.'
    }
} else {
    Write-Warning 'No published .exe yet, so FONT_LICENSES.txt was not regenerated.'
}

# ------------------------------------------------------------------- 6. docs --
Step 'Documents'
$docs = @{
    'README.md'                 = 'README.txt'
    'USER_GUIDE.md'             = 'USER_GUIDE.md'
    'CHANGELOG.txt'             = 'CHANGELOG.txt'
    'THIRD_PARTY_LICENSES.txt'  = 'THIRD_PARTY_LICENSES.txt'
    'FONT_LICENSES.txt'         = 'FONT_LICENSES.txt'
    'QA_CHECKLIST.md'           = 'QA_CHECKLIST.md'
}
foreach ($source in $docs.Keys) {
    $from = Join-Path $repo $source
    if (Test-Path $from) { Copy-TextDocument $from (Join-Path $distApp $docs[$source]) }
    else { Write-Warning "missing: $source" }
}

# ---------------------------------------------------------- 7. startup check --
Step 'Startup check'
$exe = Join-Path $distApp 'ScratchpadLite.exe'

function Measure-Startup($exePath, $runs) {
    # Two things to get right here, both learned the hard way in Phase 0.
    #
    # The app is a GUI executable, so `& $exe` does not wait for it: without
    # -Wait, five launches run at once and the numbers are meaningless.
    #
    # And a GUI executable has no stdout to pipe. The app writes the result to
    # data\startup-measure.txt as well as to the console, and that file is what
    # is read here.
    $measureFile = Join-Path (Split-Path $exePath -Parent) 'data\startup-measure.txt'
    $values = @()

    for ($i = 1; $i -le $runs; $i++) {
        if (Test-Path $measureFile) { Remove-Item $measureFile -Force }

        # -Wait has no timeout, and this is a GUI executable: a modal dialog or
        # a hung single-instance handshake on a runner blocked the job until
        # GitHub's six-hour default (IA-218). Waited on explicitly instead, with
        # the same 60 s per launch a 1.0 s budget can afford to call dead.
        $process = Start-Process -FilePath $exePath -ArgumentList '--measure-startup' `
            -NoNewWindow -PassThru
        if (-not $process.WaitForExit(60000)) {
            Write-Warning "run $i did not exit within 60 s; killed"
            try { $process.Kill() } catch { }
            $process.WaitForExit(5000) | Out-Null
            continue
        }

        if ((Test-Path $measureFile) -and ((Get-Content $measureFile -Raw) -match 'startup_ms=([\d\.]+)')) {
            $ms = [double]$Matches[1]
            $values += $ms
            $label = if ($i -eq 1) { ' (first run: also prepares the fonts)' } else { '' }
            Write-Host ("  run {0}: {1:F0} ms{2}" -f $i, $ms, $label)
        }
        else {
            Write-Warning "run $i produced no measurement"
        }
    }

    return $values
}

$runs = Measure-Startup $exe 5
if ($runs.Count -ge 2) {
    # Runs 2 to 5 only: the first run also prepares the fonts (Section 11.2).
    $warm = @($runs[1..($runs.Count - 1)] | Sort-Object)
    $median = Get-Median $warm
    Write-Host ("Median of runs 2-{0}: {1:F0} ms   (spread {2:F0} to {3:F0} ms)" -f `
        $runs.Count, $median, $warm[0], $warm[-1])

    # The spread is printed because the median of four runs moves by more than
    # the differences being looked for. In Phase 9 the same build measured 726
    # ms here and 692 ms over nine runs; without the spread the first number
    # looks like a regression and is not one.
    if ($median -gt 1000) {
        Write-Warning "Startup is over the 1.0 s warm budget (Section 2.1). Report what caused it before continuing."
    }
}

# ---------------------------------------------------- 7a. idle memory check --
# Reported, never gated. There is no memory ceiling in this project: the rule is
# to keep it as small as it can be and to know the number every build, so the
# trend is visible. See "Memory has no ceiling, only a direction" in README.md.
Step 'Idle memory'
$app = Start-Process -FilePath $exe -PassThru
try {
    Start-Sleep -Seconds 8
    $app.Refresh()

    if ($app.HasExited) {
        Write-Warning 'The app exited on its own; idle memory was not measured.'
    } else {
        Write-Host ("Working set: {0:F1} MB   private bytes: {1:F1} MB" -f `
            ($app.WorkingSet64 / 1MB), ($app.PrivateMemorySize64 / 1MB))
    }
} finally {
    if (-not $app.HasExited) {
        $null = $app.CloseMainWindow()
        if (-not $app.WaitForExit(10000)) { $app.Kill() }
    }
}

# --------------------------------------- 7b. three-way publish measurement ----
if ($MeasureVariants) {
    Step 'Publish variants (Section 11.1)'
    $variants = @(
        @{ Name = 'compression off, native libraries inside the exe'
           Args = @('-p:EnableCompressionInSingleFile=false', '-p:IncludeNativeLibrariesForSelfExtract=true') }
        @{ Name = 'compression off, native libraries beside the exe'
           Args = @('-p:EnableCompressionInSingleFile=false', '-p:IncludeNativeLibrariesForSelfExtract=false') }
        @{ Name = 'compression on (comparison only)'
           Args = @('-p:EnableCompressionInSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true') }
    )

    foreach ($v in $variants) {
        $out = Join-Path $distRoot ('variant-' + [guid]::NewGuid().ToString('N').Substring(0, 6))
        dotnet publish (Join-Path $repo 'src\ScratchpadLite.App') -c Release -r win-x64 -o $out --nologo @($v.Args) | Out-Null
        $variantExe = Join-Path $out 'ScratchpadLite.exe'
        $sizeMb = [math]::Round((Get-Item $variantExe).Length / 1MB, 1)
        Write-Host "`n$($v.Name): exe $sizeMb MB"
        $vr = Measure-Startup $variantExe 5
        if ($vr.Count -ge 2) {
            Write-Host ("  median: {0:F0} ms" -f (Get-Median $vr[1..($vr.Count - 1)]))
        }
    }
    Write-Host "`nUse the fastest. If that is the variant with native libraries beside the exe, it breaks one-file: ask before choosing it."
}

# -------------------------------------------------------------------- 8. zip --
Step 'Zip'
# The data folder is created by the startup check above, and must not ship.
$distData = Join-Path $distApp 'data'
if (Test-Path $distData) { Remove-Item $distData -Recurse -Force }
Get-ChildItem $distRoot -Directory | Where-Object { $_.Name -like 'variant-*' } | Remove-Item -Recurse -Force

$zip = Join-Path $distRoot "ScratchpadLite-v$version-windows-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
New-ZipFromDirectory $distApp $zip 'ScratchpadLite'

# ------------------------------------------------------------ 8b. source zip --
# Section 0 asks for a zip of the whole source tree at every phase gate, with a
# listing of every file in it - changed or not - so a gate can be checked
# against what was actually built rather than against a diff.
#
# The tree is walked rather than asked of git, because a file written during
# this phase and not yet committed is still part of this phase's source. Build
# output, the dist folder, the runtime data folder and the font and fixture
# binaries are left out; fonts\README.txt stays, because it ships.
Step 'Source zip'

# The source zip is built by walking the file system, deliberately, so that
# uncommitted work still ships at a phase gate. The cost of that is this list:
# anything not meant to be published has to be named here, and four times now
# something has been added to the tree that was not (the blueprint, then
# .optimization, then redteam and audit, then .claude). Add new working folders
# here when you create them.
#
# .claude is the fourth and the one that showed what the real failure is. A
# Claude Code session puts a git worktree under .claude\worktrees, which is a
# whole second copy of this project. Measured on 2026-12-03 with one present:
# this filter selected 461 files where a release ships 230. No release was
# affected, because the workflow builds from a fresh clone that has no
# worktrees - but a local run of this script would have shipped both copies.
$excludedDirs = @('bin', 'obj', 'dist', '.git', '.vs', 'node_modules', '.optimization', 'redteam', 'audit', '.claude')

$sourceFiles = Get-ChildItem $repo -Recurse -File -Force | Where-Object {
    $relative = $_.FullName.Substring($repo.Length + 1)
    $parts = $relative -split '\\'

    $inExcludedDir = $false
    foreach ($part in $parts[0..([math]::Max(0, $parts.Count - 2))]) {
        if ($excludedDirs -contains $part -or $part -eq 'data') { $inExcludedDir = $true }
    }

    $isFontBinary = $relative -like 'fonts\*' -and $_.Name -ne 'README.txt'
    $isFixture = $relative -like 'tests\Fixtures\*' -and $_.Name -ne 'README.txt'
    # The blueprint is deliberately not published. .gitignore keeps it out of
    # the public repository on the grounds that publishing the spec is the
    # user's call; the source zip is attached to a public release, so leaving
    # it in here would publish it anyway through the other door.
    #
    # Matched on the file name, at any depth, not on 'docs\*Blueprint*.md'.
    # The walk is recursive and the old pattern was anchored at the repository
    # root, so a copy of the tree one level down - which is exactly what a
    # worktree or a folder copied inside itself is - would not have matched it.
    # What actually kept the blueprint out of every release so far is that it
    # is gitignored and a git worktree therefore never contained one, not this
    # line. That is too thin a thing to rely on twice.
    $isBlueprint = $_.Name -like '*Blueprint*.md'

    # The maintainer's own list of outstanding work, for the same reason and
    # through the same door: .gitignore keeps it out of the public repository,
    # and this keeps it out of the zip attached to a public release. Note that
    # the walk above uses -Force, so being gitignored is not enough on its own.
    # Matched on the name at any depth, for the reason given above.
    $isPrivateNotes = $_.Name -eq 'WHATS_LEFT.md'

    $isBundle = $_.Name -like 'ScratchpadLite-v*.zip'

    -not ($inExcludedDir -or $isFontBinary -or $isFixture -or $isBundle -or
          $isBlueprint -or $isPrivateNotes)
}

# FILES.txt used to be written into the repository root and deleted seventeen
# lines later, with no try/finally under $ErrorActionPreference = 'Stop'. Any
# failure in between - a locked file, a full disk, a refused archive - left it
# behind as untracked litter that the NEXT source zip would then ship as a
# project file (IA-219). It is written into dist\ now and staged from there, so
# the repository root is never touched and nothing has to be cleaned up.
$listing = Join-Path $distRoot 'FILES.txt'
$lines = @(
    "Scratchpad Lite v$version - every file in the source bundle",
    ('=' * 60),
    ''
)
$lines += $sourceFiles |
    ForEach-Object { '{0,10}  {1}' -f $_.Length, $_.FullName.Substring($repo.Length + 1) } |
    Sort-Object
$lines += ''
$lines += "$($sourceFiles.Count) files, $([math]::Round(($sourceFiles | Measure-Object -Sum Length).Sum / 1KB)) KB"
Set-Content -Path $listing -Value $lines -Encoding utf8

$sourceZip = Join-Path $distRoot "ScratchpadLite-v$version.zip"
if (Test-Path $sourceZip) { Remove-Item $sourceZip -Force }

# Staged into a folder first, so the zip keeps the tree's shape rather than a
# flat list of files.
$staging = Join-Path $distRoot "src-v$version"
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
foreach ($file in $sourceFiles) {
    $relative = $file.FullName.Substring($repo.Length + 1)
    $target = Join-Path $staging $relative
    New-Item -ItemType Directory -Path (Split-Path $target -Parent) -Force | Out-Null
    Copy-Item $file.FullName $target -Force
}
New-Item -ItemType Directory -Path $staging -Force | Out-Null
Copy-Item $listing (Join-Path $staging 'FILES.txt') -Force

New-ZipFromDirectory $staging $sourceZip ''
Remove-Item $staging -Recurse -Force
Remove-Item $listing -Force

Write-Host ("{0} files listed in FILES.txt inside the zip" -f $sourceFiles.Count)

# ----------------------------------------------------------------- 9. report --
Step 'Report'
$exeMb = [math]::Round((Get-Item $exe).Length / 1MB, 1)
$zipMb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
$fontMb = if ($bundle.Count -gt 0) { [math]::Round(($bundle | Measure-Object -Sum Length).Sum / 1MB, 1) } else { 0 }

Write-Host "exe:         $exeMb MB"
Write-Host "font bundle: $fontMb MB"
Write-Host "zip:         $zipMb MB"
Write-Host "zip:         $zip"
Write-Host "sha256:      $((Get-FileHash $zip -Algorithm SHA256).Hash)"
Write-Host ""
Write-Host ("source zip:  {0} MB" -f [math]::Round((Get-Item $sourceZip).Length / 1MB, 2))
Write-Host "source zip:  $sourceZip"
Write-Host "sha256:      $((Get-FileHash $sourceZip -Algorithm SHA256).Hash)"
