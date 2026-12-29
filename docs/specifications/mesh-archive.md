# OpenBRUTAL mesh archive v1

[Summit example](../../samples/OpenBrutal.Playground/SummitDemo.cs) · [Writer and reader](../../src/OpenBrutal.Graphics/MeshArchive.cs)

One OBM record stores an indexed triangle mesh. The host supplies lighting, textures, camera and transforms separately. An archive contains no executable script.

```csharp
using OpenBrutal.Graphics;

var hill = HeightField.Build(129, 129, (u, v) =>
    MathF.Sin(u * MathF.PI) * MathF.Sin(v * MathF.PI));
using var stream = new MemoryStream();
string digest = MeshArchive.Write(stream, hill);
stream.Position = 0;
MeshData loaded = MeshArchive.Read(stream);
```

`HeightField.Build` accepts 2–1,024 samples per axis. It visits rows from low to high V and columns from low to high U, including both endpoints. X and Z span −1 to 1. Y holds the callback result. Each cell contributes two triangles, with area-weighted vertex normals facing upward. The archive size cap applies separately.

## Binary layout

All numeric fields are little-endian. Let V be the vertex count and I the index count.

| Offset in bytes | Size | Contents |
|---|---:|---|
| 0 | 4 | ASCII OBM followed by a zero byte |
| 4 | 4 | Unsigned version number 1 |
| 8 | 4 | Unsigned V |
| 12 | 4 | Unsigned I |
| 16 | 32 × V | Eight float32 values per vertex, in position XYZ, unit normal XYZ, UV order |
| 16 + 32 × V | 4 × I | Unsigned zero-based vertex indices in triangle order |
| 16 + 32 × V + 4 × I | 32 | SHA-256 of the preceding header and payload |

Both counts must be positive. I must be a multiple of three. Vertex and index bytes combined must fit in 32 MiB. The reader rejects nonfinite values, out-of-range indices and normals whose squared length differs from one by more than 0.00001. It preserves valid normal bits on load.

`Write` returns the digest as lowercase hexadecimal. The digest detects accidental changes. It does not authenticate the author. Both methods leave the stream open and advance by one record on success. The reader supports consecutive records and nonseekable streams. Truncation raises `EndOfStreamException`. Unsupported versions, invalid counts, digest mismatches and malformed geometry raise `InvalidDataException`.
