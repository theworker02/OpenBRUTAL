# OpenBRUTAL texture archive v1

[Reader and writer](../../src/OpenBrutal.Graphics/TextureArchive.cs) · [Playground cache](../../samples/OpenBrutal.Playground/TerrainDemo.cs)

An OBT record stores one RGBA8 image, either alone or with its full mip chain. Loading restores the original pixel bytes without running the mip filter again.

```csharp
using OpenBrutal.Graphics;

var source = TextureData.Checker(64, 4).WithMipmaps();
using var stream = new MemoryStream();
string digest = TextureArchive.Write(stream, source);
stream.Position = 0;
var texture = TextureArchive.Read(stream);
var thumbnail = texture.GetMipLevel(2);
```

## Layout

Integers are little-endian. Pixel channels are in red, green, blue, alpha byte order.

| Offset | Bytes | Field |
|---|---:|---|
| 0 | 4 | ASCII OBT and a zero byte |
| 4 | 4 | Version 1 |
| 8 | 2 | Width, 1–4,096 |
| 10 | 2 | Height, 1–4,096 |
| 12 | 1 | Level count, including the base |
| 13 | 1 | RGB encoding, 0 linear or 1 sRGB |
| 14 | 1 | PNG rendering intent, 0–3 for sRGB and 0 for linear |
| 15 | 1 | Reserved zero |
| 16 | 32 | Optional build key, zero-filled when omitted |
| 48 | variable | Top-down, tightly packed levels, largest first |
| End − 32 | 32 | SHA-256 over the header and all pixels |

For a complete chain, halve each dimension with integer division and a minimum of one until both reach one. The reader requires either one level or this exact count. Both APIs leave the stream open and process one record at a time. A short read raises `EndOfStreamException`. Invalid metadata, unexpected build keys and digest mismatches raise `InvalidDataException`.

## Cache behavior

The Playground hashes the UTF-8 script text with a recipe identifying the format, size, encoding and module version IDs of the host, evaluator and graphics library. Rebuilding those modules can invalidate the cache. A matching filename triggers a full verification of the stored key, content, dimensions and stream length. Cache hits skip script execution and mip generation.

The host writes a new entry through a temporary file in the cache directory. It never replaces an existing entry. A corrupt entry raises an error. Use a fresh directory to rebuild while preserving the failed entry for inspection. Old entries remain until the owner removes them. The digest detects accidental changes and provides no proof of authorship.
