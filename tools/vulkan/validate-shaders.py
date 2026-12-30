#!/usr/bin/env python3
"""Validate the exact embedded shader modules with Khronos SPIRV-Tools."""
import pathlib
import re
import struct
import subprocess
import tempfile

root = pathlib.Path(__file__).resolve().parents[2]
for module in ("TriangleShaders", "MeshShaders"):
    source = (root / f"src/OpenBrutal.Vulkan/Generated/{module}.g.cs").read_text()
    with tempfile.TemporaryDirectory() as tmp:
        stages = ["Vertex", "Fragment"]
        if module == "MeshShaders":
            stages += ["QueryFragment","Camera","QueryCamera","ResolveVertex","ResolveFragment"]
        for name in stages:
            match = re.search(rf"\b{name}\s*=>\s*\[(.*?)\];", source, re.S)
            if not match:
                raise SystemExit(f"Missing embedded module {module}.{name}")
            words = [int(x, 16) for x in re.findall(r"0x([a-f0-9]{8})u", match.group(1))]
            if not words or words[0] != 0x07230203:
                raise SystemExit(f"Invalid SPIR-V module {module}.{name}")
            path = pathlib.Path(tmp) / f"{name}.spv"
            path.write_bytes(struct.pack(f"<{len(words)}I", *words))
            subprocess.run(["spirv-val", "--target-env", "vulkan1.2" if name.startswith("Query") else "vulkan1.0", str(path)], check=True)
            print(f"Validated embedded {module}.{name} SPIR-V ({len(words)} words)")
