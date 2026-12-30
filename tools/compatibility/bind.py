"""Generate C# LibraryImport declarations for explicitly selected C11 functions."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

TYPES = {
    "void": "void", "int": "int", "unsigned int": "uint",
    "float": "float", "double": "double", "signed char": "sbyte",
    "unsigned char": "byte", "short": "short", "unsigned short": "ushort",
    "long long": "long", "unsigned long long": "ulong",
    "int8_t": "sbyte", "uint8_t": "byte", "int16_t": "short", "uint16_t": "ushort",
    "int32_t": "int", "uint32_t": "uint", "int64_t": "long", "uint64_t": "ulong",
    "size_t": "nuint", "ptrdiff_t": "nint", "uintptr_t": "nuint", "intptr_t": "nint"
}


def convention(spelling, windows_x64):
    """Extract only a trailing ABI attribute on this function, not on a nested argument."""
    match = re.search(r" __attribute__\(\((\w+)\)\)$", spelling)
    if not match:
        return spelling, "Cdecl"
    styles = {"cdecl": "Cdecl", "stdcall": "Stdcall",
              "thiscall": "Thiscall"}
    if match[1] in ("fastcall", "thiscall") and not windows_x64:
        raise ValueError("fastcall and thiscall require explicit --target x86_64-pc-windows-msvc")
    # Windows x64 ignores __fastcall. The CLR rejects CallConvFastcall at invocation.
    if match[1] == "fastcall":
        return spelling[:match.start()], "Cdecl"
    if match[1] not in styles:
        raise ValueError(f"unsupported calling convention {match[1]}")
    return spelling[:match.start()], styles[match[1]]


def record_layouts(command):
    """Use the same target and preprocessor as the AST. All dump units are bits."""
    args = command[:-3] + ["-Xclang", "-fdump-record-layouts-complete",
                           "-Xclang", "-fdump-record-layouts-simple", command[-1]]
    output = subprocess.run(args, stdout=subprocess.PIPE, check=True, text=True).stdout
    layouts = {}
    for block in output.split("*** Dumping AST Record Layout"):
        match = re.search(r"Type:\s*([^\n]+).*?\bSize:\s*(\d+).*?\bAlignment:\s*(\d+)"
                          r".*?FieldOffsets:\s*\[([^]]*)\]", block, re.S)
        if match:
            key, size, align, offsets = match.groups()
            layouts[key.strip()] = (int(size), int(align), [int(i) for i in offsets.split(",") if i.strip()])
    return layouts


def bit_property(label, kind, width, offset, storage):
    shift = offset % 32
    if kind not in ("int", "uint") or width < 1 or width + shift > 32:
        raise ValueError(f"unsupported bitfield {label}")
    mask = f"0x{(1 << width) - 1:08x}u"
    word = f"__bits{offset // 32}"
    lines = []
    if word not in storage:
        storage.add(word)
        lines.append(f"        [FieldOffset({offset // 32 * 4})] private uint {word};")
    read = f"(({word} >> {shift}) & {mask})"
    if kind == "int":
        read = f"unchecked((int)({read} << {32-width})) >> {32-width}"
    lines.extend([f"        public {kind} @{label}", "        {",
                  f"            readonly get => {read};",
                  f"            set => {word} = ({word} & ~({mask} << {shift})) | "
                  f"((unchecked((uint)value) & {mask}) << {shift});", "        }"])
    return lines


class Types:
    """Collect only the record graph reachable from requested declarations."""

    def __init__(self, nodes, reserved, command):
        self.command = command
        self.windows_x64 = "--target=x86_64-pc-windows-msvc" in command
        self.layouts = None
        self.flexible = set()
        self.aliases = {}
        self.records = {}
        self.emitted = {}
        self.reserved = set(reserved)
        names = {}
        for node in nodes:
            if node["kind"] == "TypedefDecl":
                self.aliases[node["name"]] = node["type"]["qualType"]
                for child in node.get("inner", []):
                    tag = child.get("ownedTagDecl", {})
                    if tag.get("kind") == "RecordDecl":
                        names[tag["id"]] = node["name"]
        for node in nodes:
            if node["kind"] == "RecordDecl" and node.get("completeDefinition"):
                name = node.get("name") or names.get(node["id"])
                if name:
                    self.records[node["tagUsed"] + " " + name] = (name, node)

    def special_record(self, key, name, fields):
        if self.layouts is None:
            self.layouts = record_layouts(self.command)
        if key not in self.layouts:
            raise ValueError(f"expected a named tag with Clang layout for {key}")
        size, alignment, offsets = self.layouts[key]
        if (not key.startswith("struct ") or alignment != 32 or size % 32 or
                len(fields) != len(offsets) or any(f["kind"] != "FieldDecl" for f in fields)):
            raise ValueError(f"unsupported packing or alignment in {key}")
        lines = [f"    [StructLayout(LayoutKind.Explicit, Size = {size // 8})]",
                 f"    internal struct @{name}", "    {"]
        storage = set()
        aligned = False
        for field, offset in zip(fields, offsets):
            label = field.get("name", "")
            spelling = field["type"]["qualType"]
            if field.get("isBitfield") and not label:
                continue  # Clang has already accounted for padding.
            if (not re.fullmatch(r"[A-Za-z_]\w*", label) or label == name or label.startswith("__bits")):
                raise ValueError(f"unsupported member in {key}")
            if field.get("isBitfield"):
                children = field.get("inner", [])
                if len(children) != 1 or "value" not in children[0]:
                    raise ValueError(f"unsupported bit width in {key}")
                lines += bit_property(label, self.managed(spelling), int(children[0]["value"]), offset, storage)
                aligned = True
                continue
            if field.get("inner") or offset % 8:
                raise ValueError(f"unsupported member layout in {key}")
            flexible = spelling.endswith("[]")
            base = spelling[:-2] if flexible else spelling
            kind = "byte" if base == "char" else self.managed(base)
            if kind not in {"byte", "sbyte", "short", "ushort", "int", "uint", "float"}:
                raise ValueError(f"unsupported member type {spelling} in {key}")
            if flexible:
                self.flexible.add("@" + name)
                lines += [f"        public const int {label}Offset = {offset // 8};",
                          f"        public static global::System.Span<{kind}> @{label}(global::System.Span<byte> storage, int count)",
                          "        {",
                          "            global::System.ArgumentOutOfRangeException.ThrowIfNegative(count);",
                          f"            if (storage.Length < {size // 8}) throw new global::System.ArgumentException(nameof(storage));",
                          f"            var bytes = storage.Slice({label}Offset, checked(count * sizeof({kind})));",
                          f"            return MemoryMarshal.Cast<byte, {kind}>(bytes);", "        }"]
            else:
                aligned |= kind in {"int", "uint", "float"}
                lines.append(f"        [FieldOffset({offset // 8})] public {kind} @{label};")
        if not aligned:
            raise ValueError(f"cannot preserve alignment of {key}")
        self.emitted[key] = lines + ["    }", ""]

    def record(self, key):
        name, node = self.records[key]
        if key in self.emitted:
            return "@" + name
        if name in self.reserved or not re.fullmatch(r"[a-zA-Z_]\w*", name):
            raise ValueError(f"conflicting or unsupported record name {name}")
        # Reserve before descending so pointers can refer back to their containing type.
        self.reserved.add(name)
        self.emitted[key] = []
        union = node["tagUsed"] == "union"
        layout = "Explicit" if union else "Sequential"
        members = node.get("inner", [])
        if any(f.get("isBitfield") or f.get("type", {}).get("qualType", "").endswith("[]") for f in members):
            self.special_record(key, name, members)
            return "@" + name
        pack = ", Pack = 1" if any(n["kind"] == "PackedAttr" for n in members) else ""
        lines = [f"    [StructLayout(LayoutKind.{layout}{pack})]", f"    internal struct @{name}", "    {"]
        for field in members:
            if field["kind"] == "PackedAttr":
                continue
            label = field.get("name", "")
            if (field["kind"] != "FieldDecl" or field.get("isBitfield") or label == name
                    or not re.fullmatch(r"[a-zA-Z_]\w*", label) or field.get("inner")):
                raise ValueError(f"unsupported layout in {key}: {field['kind']} {label}")
            if union:
                lines.append("        [FieldOffset(0)]")
            spelling = field["type"]["qualType"]
            array = re.fullmatch(r"(.+)\[([1-9][0-9]*)\]", spelling)
            if array:
                base, count = array.groups()
                kind = "byte" if base == "char" else self.managed(base)
                if kind not in {"sbyte","byte","short","ushort","int","uint","long","ulong","float","double"}:
                    raise ValueError(f"unsupported fixed buffer {spelling}")
                lines.append(f"        public fixed {kind} @{label}[{count}];")
            else:
                lines.append(f"        public {self.managed(spelling)} @{label};")
        if len(lines) == 3:
            raise ValueError(f"empty {key}")
        self.emitted[key] = lines + ["    }", ""]
        return "@" + name

    def managed(self, spelling, seen=(), indirect=False):
        name = re.sub(r"\b(const|restrict|volatile)\b", "", spelling)
        name = " ".join(name.split())
        if name in TYPES:
            return TYPES[name]
        if name in self.records:
            result = self.record(name)
            if result in self.flexible and not indirect:
                raise ValueError(f"flexible record requires pointer passing: {name}")
            return result
        if name in self.aliases and name not in seen:
            return self.managed(self.aliases[name], (*seen, name), indirect)
        if name.endswith("*"):
            base = name[:-1].strip()
            return ("byte" if base == "char" else self.managed(base, seen, True)) + "*"
        name, abi = convention(name, self.windows_x64)
        callback = re.fullmatch(r"([^()]+)\(\*\)\(([^()]+)\)", name)
        if callback:
            result, params = callback.groups()
            args = [] if params == "void" else params.split(",")
            types = [self.managed(t, seen) for t in args + [result]]
            return f"delegate* unmanaged[{abi}]<" + ", ".join(types) + ">"
        raise ValueError(f"unsupported C type {spelling!r}")


def generate(header, library, classname, symbols, clang="clang", target=None):
    for identifier in [classname, *symbols]:
        if not re.fullmatch(r"[A-Za-z_][A-Za-z_0-9]*", identifier):
            raise ValueError(f"invalid identifier {identifier!r}")
    if not re.fullmatch(r"[A-Za-z0-9_.+-]+", library):
        raise ValueError("expected a library name")
    if not symbols or len(set(symbols)) != len(symbols) or classname in symbols:
        raise ValueError("expected distinct functions and class name")
    command = [clang, "-x", "c", "-std=c11", "-Werror", "-fsyntax-only",
               "-Xclang", "-ast-dump=json", str(Path(header).resolve())]
    if target is not None:
        if target not in ("x86_64-pc-windows-msvc", "x86_64-unknown-linux-gnu"):
            raise ValueError(f"unsupported target {target}")
        command.insert(1, "--target=" + target)
    tree = json.loads(subprocess.run(command, stdout=subprocess.PIPE, check=True).stdout)
    types = Types(tree["inner"], [classname, *symbols], command)
    functions = {}
    for node in tree["inner"]:
        name = node.get("name")
        if node["kind"] == "FunctionDecl" and name in symbols:
            if name in functions:
                raise ValueError(f"multiple declarations for {name}")
            functions[name] = node

    lines = ["// <auto-generated/>", "using System.Runtime.CompilerServices;",
             "using System.Runtime.InteropServices;", "",
             f"internal static unsafe partial class @{classname}", "{"]
    start = len(lines)
    for symbol in symbols:
        if symbol not in functions:
            raise ValueError(f"missing function {symbol}")
        fn = functions[symbol]
        signature, abi = convention(fn["type"]["qualType"], types.windows_x64)
        children = fn.get("inner", [])
        if (fn.get("variadic") or fn.get("inline") or fn.get("storageClass") == "static"
                or signature.endswith("()") or not signature.endswith(")")
                or fn.get("mangledName", symbol) != symbol
                or any(n["kind"] in ("CompoundStmt", "AsmLabelAttr") for n in children)):
            raise ValueError(f"unsupported declaration for {symbol}: {signature}")
        result, _, rest = signature.partition("(")
        if not rest or rest.startswith("*"):
            raise ValueError(f"unsupported function type for {symbol}")
        ret = types.managed(result)
        args = [types.managed(n["type"]["qualType"]) for n in children if n["kind"] == "ParmVarDecl"]
        parameters = ", ".join(f"{kind} arg{i}" for i, kind in enumerate(args))
        lines.extend([f'    [LibraryImport("{library}", EntryPoint = "{symbol}")]',
                      f"    [UnmanagedCallConv(CallConvs = [typeof(CallConv{abi})])]",
                      f"    internal static partial {ret} @{symbol}({parameters});", ""])
    lines[start:start] = [line for record in types.emitted.values() for line in record]
    return "\n".join(lines + ["}", ""])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("header", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("symbols", nargs="+")
    parser.add_argument("--library", required=True)
    parser.add_argument("--class-name", default="NativeMethods")
    parser.add_argument("--clang", default="clang")
    parser.add_argument("--target", help="Clang target triple for x64 Windows or Linux")
    parser.add_argument("--verify", action="store_true")
    args = parser.parse_args()
    try:
        source = generate(args.header, args.library, args.class_name, args.symbols, args.clang, args.target)
        if args.verify:
            if args.output.read_text(encoding="utf8") != source:
                raise ValueError(f"stale bindings: {args.output}")
        else:
            if args.header.resolve() == args.output.resolve() or args.output.suffix != ".cs":
                raise ValueError("choose a separate .cs output")
            args.output.write_text(source, encoding="utf8", newline="\n")
    except (ValueError, OSError, subprocess.CalledProcessError) as error:
        sys.exit(str(error))


if __name__ == "__main__":
    main()
