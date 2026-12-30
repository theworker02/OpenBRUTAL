# Configure the current process for native SDL3 contracts on Windows x64.
[CmdletBinding()]
param([string] $Cache = $env:RUNNER_TEMP)

$ErrorActionPreference = 'Stop'
if (!$IsWindows -or [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture -ne 'X64') {
    throw 'Requires Windows x64 PowerShell 7.'
}
if (!$Cache) { $Cache = [IO.Path]::GetTempPath() }
$destination = Join-Path $Cache "openbrutal-sdl-$([Guid]::NewGuid())"
New-Item -ItemType Directory -Path $destination | Out-Null
function Install-SdlFixture($suffix, $version, $digest) {
    $name = "SDL3$suffix-$version-win32-x64.zip"
    $archive = Join-Path $destination $name
    $url = "https://github.com/libsdl-org/SDL$suffix/releases/download/release-$version/$name"
    curl.exe --fail --silent --show-error --location --retry 3 $url -o $archive
    if ($LASTEXITCODE -or (Get-FileHash $archive -Algorithm SHA256).Hash -ne $digest) {
        throw "Could not verify $name"
    }
    $folder = Join-Path $destination "SDL3$suffix"
    Expand-Archive -LiteralPath $archive -DestinationPath $folder
    $env:PATH = "$folder;$env:PATH"
}
Install-SdlFixture '' '3.4.22' '274a51d063f1e66dc4a529af80e52e5f9de382be3f045b84f0560d76b277f417'
Install-SdlFixture '_image' '3.4.10' '41078c2b09c4ab7cefcd61865db03a714517f5660a3ddea984199768c8db6ce6'
Install-SdlFixture '_ttf' '3.2.2' '13455007029CF487C5AACAA6FF84406BE78FFDBED08F933ABA3668680FF245F8'
$env:SDL_VIDEO_DRIVER = 'dummy'
$env:OPENBRUTAL_REQUIRE_SDL3 = '1'
$env:OPENBRUTAL_REQUIRE_SDL3_MEDIA = '1'
if (!$env:OPENBRUTAL_FONT) { $env:OPENBRUTAL_FONT = "$env:WINDIR/Fonts/arial.ttf" }
