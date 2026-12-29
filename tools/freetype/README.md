# FreeType 2 integration

OpenBrutal.Text loads a caller-selected native library through OpenBrutal.Interop. Use a trusted build of FreeType and trusted font data. The library and typeface remain external dependencies. Review redistribution terms for any binaries or fonts you ship.

## Lifetime and supported formats

The binding targets Windows and Linux x64. It uses CLong and CULong for native C long types. Only the required public record prefixes are read. The wrapper pins a private font copy during [memory face creation](https://freetype.org/freetype2/docs/reference/ft2-face_creation.html) and keeps it pinned until the face is destroyed. Each [glyph slot](https://freetype.org/freetype2/docs/reference/ft2-glyph_retrieval.html) is copied immediately, respecting the signed [bitmap pitch](https://freetype.org/freetype2/docs/reference/ft2-basic_types.html). Cleanup releases the face, library, pin and module before returning. Managed masks survive those releases.

Supported input is the first face of a scalable font with a suitable default character map. Rendering requests an outline and accepts 256-level grayscale coverage. Each call accepts 1–512 pixels, at most 64 MiB of font data, 8,192 UTF-16 code units and 32 MiB of decoded masks. Individual glyphs cannot exceed 2,048 pixels along either axis. These limits do not sandbox native parsing. No shaping, kerning, bidirectional layout, line breaking, fallback chain or color emoji support is provided.

## Validate the native layout

The fixture compares 11 field offsets from local C headers with the managed definitions before loading the font. Use headers from the same installation as the library. Leave OPENBRUTAL_FREETYPE_ABI unset to skip the optional integration test. The managed compositing test still runs.

Windows PowerShell with MSYS2 UCRT64 installed:

```powershell
$env:PATH = "C:\msys64\ucrt64\bin;$env:PATH"
$env:OPENBRUTAL_FREETYPE = 'C:\msys64\ucrt64\bin\libfreetype-6.dll'
$env:OPENBRUTAL_FONT = 'C:\Windows\Fonts\arialbd.ttf'
$env:OPENBRUTAL_FREETYPE_ABI = Join-Path $env:TEMP 'openbrutal-ft.txt'
gcc -IC:/msys64/ucrt64/include/freetype2 tools/freetype/abi-layout.c -o "$env:TEMP\openbrutal-ft.exe"
& "$env:TEMP\openbrutal-ft.exe" | Set-Content -Encoding ascii $env:OPENBRUTAL_FREETYPE_ABI
dotnet run --project tests/OpenBrutal.Tests -c Release
```

Linux with gcc, FreeType development headers and DejaVu installed:

```sh
mkdir -p artifacts
gcc -I/usr/include/freetype2 tools/freetype/abi-layout.c -o artifacts/ft-layout
artifacts/ft-layout > artifacts/ft-layout.txt
export OPENBRUTAL_FREETYPE_ABI="$PWD/artifacts/ft-layout.txt"
export OPENBRUTAL_FREETYPE=libfreetype.so.6
export OPENBRUTAL_FONT=/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf
dotnet run --project tests/OpenBrutal.Tests -c Release
```

Look for the explicit FreeType verification line in the test output.
