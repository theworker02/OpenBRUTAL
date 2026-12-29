# FreeType 2 integration

OpenBrutal.Text loads a caller-selected native library through OpenBrutal.Interop. Use a trusted build of FreeType and trusted font data. The library and typeface remain external dependencies. Review redistribution terms for any binaries or fonts you ship.

## Lifetime and supported formats

The binding targets Windows and Linux x64. It uses CLong and CULong for native C long types. Only the required public record prefixes are read. The wrapper pins a private font copy during [memory face creation](https://freetype.org/freetype2/docs/reference/ft2-face_creation.html) and keeps it pinned until the face is destroyed. Each [glyph slot](https://freetype.org/freetype2/docs/reference/ft2-glyph_retrieval.html) is copied immediately, respecting the signed [bitmap pitch](https://freetype.org/freetype2/docs/reference/ft2-basic_types.html). Cleanup releases the face, library, pin and module before returning. Managed masks survive those releases.

Supported input is the first face of a scalable font with a suitable default character map. Rendering requests an outline and accepts 256-level grayscale coverage. Each call accepts 1–512 pixels, at most 64 MiB of font data, 8,192 UTF-16 code units and 32 MiB of decoded masks. Individual glyphs cannot exceed 2,048 pixels along either axis. These limits do not sandbox native parsing. Complex shaping, bidirectional layout, fallback chains and color emoji remain unsupported.

## Measure and render a paragraph

```csharp
string text = "AV pairs and short words\nA second line";
var face = FreeType.Rasterize(libraryPath, fontBytes, text, 36, kerning: true);
var layout = face.Layout(text, 480, 48, TextAlignment.Center);
var pixels = new byte[512 * (layout.Height + 32) * 4];
layout.Draw(pixels, 512, layout.Height + 32, 16, 52, 0xffffffff);
```

The four-argument `Rasterize` keeps the original unkerned behavior. With `kerning: true`, the loader reads horizontal adjustments for adjacent pairs in the supplied text using `FT_Get_Kerning`. It caches integer pixel offsets while the face is alive. Unrequested pairs and pairs without data use zero. Pass the actual text to include the pairs you need. A standalone alphabet only covers its own neighbors. `Measure`, `Layout` and `Draw` share these adjustments.

`Layout` accepts up to 8,192 UTF-16 code units. It preserves blank lines and recognizes LF, CRLF and CR. It collapses runs of ASCII spaces between words and trims them at line boundaries. Long words split at Unicode scalar boundaries, which may separate combining marks. A single oversized scalar occupies its own line. Widths measure advances, so visible ink can extend beyond the column. Align left, center or right with `TextAlignment`.

The drawing origin is the left column edge and first baseline. `Height` counts line boxes including the last one. Supply enough space above and below baselines for your font. Each immutable line exposes its text, width, horizontal offset and relative baseline. Drawing clips to the RGBA surface.

## Validate the native layout

The fixture compares 14 field offsets from local C headers with the managed definitions before loading the font. Use headers from the same installation as the library. Leave OPENBRUTAL_FREETYPE_ABI unset to skip the optional integration test. The managed compositing test still runs.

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
