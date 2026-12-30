import tempfile
import unittest
from pathlib import Path
from bind import generate


class Bindings(unittest.TestCase):
    def render(self, declaration, *symbols):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "input file.h"
            path.write_text(declaration, encoding="utf8")
            return generate(path, "fixture", "Native", symbols or ["sample"])

    def test_typedef_and_selection(self):
        text = self.render("""
            typedef unsigned short Count;
            typedef int (*Callback)(int);
            void sample(Count count, const float *input, Callback callback);
            void ignored(int x, ...);
        """)
        self.assertIn("void @sample(ushort arg0, float* arg1, delegate* unmanaged[Cdecl]<int, int> arg2)", text)
        self.assertNotIn("ignored", text)

    def test_recursive_record(self):
        text = self.render("""
            typedef struct Node { struct Node *next; int value; } Node;
            struct Ignored { int bits:2; };
            void sample(Node *p);
        """)
        self.assertEqual(text.count("internal struct @Node"), 1)
        self.assertIn("public @Node* @next;", text)
        self.assertNotIn("Ignored", text)

    def test_packed(self):
        text = self.render("struct __attribute__((packed)) S { char bytes[5]; int x; }; void sample(struct S *p);")
        self.assertIn("Pack = 1", text)
        self.assertIn("fixed byte @bytes[5]", text)

    def test_bitfields(self):
        text = self.render("struct Bits { unsigned a:32; unsigned :0; signed b:5; }; void sample(struct Bits *p);")
        self.assertIn("0xffffffffu", text)
        self.assertIn("[FieldOffset(4)] private uint __bits1", text)
        self.assertIn(">> 27", text)

    def test_flexible(self):
        text = self.render("struct Data { int n; char tail[]; }; void sample(struct Data *s);")
        self.assertIn("tailOffset = 4", text)
        self.assertIn("Span<byte> @tail", text)

    def test_unsupported(self):
        for source in ["int other(void);", "int sample(int x, ...);", "long sample(void);",
                       "struct Item { short a:3; }; struct Item sample(void);",
                       "static inline int sample(void) { return 1; }", "int sample();",
                       "int sample(void); int sample(void);", "int sample(_Bool value);",
                       "struct S { int n; char tail[]; }; void sample(struct S s);",
                       "struct S { _Alignas(8) int a; }; void sample(struct S *s);",
                       "#pragma pack(2)\nstruct S { int a; }; void sample(struct S *s);"]:
            with self.subTest(source=source), self.assertRaises(ValueError):
                self.render(source)

    def test_conventions(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "abi.h"
            path.write_text("typedef int (__stdcall *Fn)(int); int __cdecl sample(Fn cb);")
            target = "x86_64-pc-windows-msvc"
            text = generate(path, "fixture", "Native", ["sample"], target=target)
            self.assertIn("typeof(CallConvCdecl)", text)
            self.assertIn("delegate* unmanaged[Stdcall]<int, int>", text)
            path.write_text("typedef int (__fastcall *Fn)(int); int __thiscall sample(int *self, Fn cb);")
            text = generate(path, "fixture", "Native", ["sample"], target=target)
            self.assertIn("typeof(CallConvThiscall)", text)
            self.assertIn("delegate* unmanaged[Cdecl]<int, int>", text)
            path.write_text("int __vectorcall sample(int);")
            with self.assertRaises(ValueError):
                generate(path, "fixture", "Native", ["sample"], target=target)

    def test_no_arguments(self):
        self.assertIn("int @sample();", self.render("int sample(void);"))


if __name__ == "__main__":
    unittest.main()
