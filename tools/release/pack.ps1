#requires -Version 7.0
param([string]$OutputDirectory = "$PSScriptRoot/../../artifacts/release")
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$version = ([xml](Get-Content "$root/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
if ("version: $version" -notin (Get-Content "$root/CITATION.cff")) { throw 'Outdated citation version' }
if (!(Select-String -SimpleMatch "version = {$version}" -Path "$root/CITATION.bib")) { throw 'Outdated BibTeX version' }
$output = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
$name = "OpenBRUTAL-Playground-$version.zip"
$temp = Join-Path $root "artifacts/$([guid]::NewGuid())"
$stage = "$temp/package"
$check = "$temp/check"

dotnet publish "$root/samples/OpenBrutal.Playground/OpenBrutal.Playground.csproj" -m:1 -p:UseSharedCompilation=false -c Release --self-contained false `
    -p:UseAppHost=false -p:DebugType=None -p:DebugSymbols=false --artifacts-path "$temp/build" -o $stage
if ($LASTEXITCODE) { throw 'Playground publish failed' }
Copy-Item "$root/CITATION.cff","$root/CITATION.bib","$root/LICENSE","$root/NOTICE","$root/CHANGELOG.md","$PSScriptRoot/START-HERE.md" $stage
New-Item -ItemType Directory "$stage/samples" | Out-Null
Copy-Item "$root/samples/scripts" "$stage/samples" -Recurse
[IO.Compression.ZipFile]::CreateFromDirectory($stage, "$temp/$name")
[IO.Compression.ZipFile]::ExtractToDirectory("$temp/$name", $check)

Push-Location $check
try {
    $result = dotnet OpenBrutal.Playground.dll --script samples/scripts/health.obr 100 40 0.25
    if ($LASTEXITCODE -or "$result".Trim() -ne '70') { throw "Unexpected health result: $result" }
    dotnet OpenBrutal.Playground.dll --inspect samples/scripts/docking.obr 14 6 docking.html 6
    if ($LASTEXITCODE -or !(Test-Path docking.html)) { throw 'Inspector smoke test failed' }
    dotnet OpenBrutal.Playground.dll --horizon samples/scripts/horizon.obr preview.svg 4
    if ($LASTEXITCODE -or !(Test-Path preview.svg)) { throw 'Horizon smoke test failed' }
    $lumen = dotnet OpenBrutal.Playground.dll --lumen samples/scripts/lumen.obr lumen.png 4
    if ($LASTEXITCODE -or $lumen -notlike '120 frames, 5 windows,*' -or !(Test-Path lumen.png)) {
        throw 'Lumen smoke test failed'
    }
    $relay = dotnet OpenBrutal.Playground.dll --relay samples/scripts/relay.obr
    if ($LASTEXITCODE -or $relay -notlike '240 confirmed frames, 2 paddle hits,*') { throw 'Relay smoke test failed' }
    $route = dotnet OpenBrutal.Playground.dll --passages samples/scripts/passages.obr 3
    if ($LASTEXITCODE -or $route[-1] -ne 'Cost 46, 46 moves.') { throw 'Passages smoke test failed' }
    dotnet OpenBrutal.Playground.dll --texture samples/scripts/sundown.obr lake.png
    if ($LASTEXITCODE -or !(Test-Path lake.png)) { throw 'Texture smoke test failed' }
} finally {
    Pop-Location
}
Copy-Item "$temp/$name" $output -Force
Get-FileHash "$output/$name" -Algorithm SHA256
