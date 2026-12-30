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

    def test_unsupported(self):
        for source in ["int other(void);", "int sample(int x, ...);", "long sample(void);",
                       "struct Item { int a; }; struct Item sample(void);",
                       "static inline int sample(void) { return 1; }", "int sample();",
                       "int sample(void); int sample(void);", "int sample(_Bool value);"]:
            with self.subTest(source=source), self.assertRaises(ValueError):
                self.render(source)

    def test_no_arguments(self):
        self.assertIn("int @sample();", self.render("int sample(void);"))


if __name__ == "__main__":
    unittest.main()
