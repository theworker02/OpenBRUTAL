#include <stdio.h>
#include <stddef.h>
#include <ft2build.h>
#include FT_FREETYPE_H

#define FIELD(record, member, key) printf("%s %zu\n", key, offsetof(record, member))

int main(void) {
    FIELD(FT_FaceRec, glyph, "Face.Glyph");
    FIELD(FT_GlyphSlotRec, glyph_index, "Slot.Index");
    FIELD(FT_Vector, x, "Vector.X");
    FIELD(FT_Vector, y, "Vector.Y");
    FIELD(FT_GlyphSlotRec, advance, "Slot.AdvanceX");
    FIELD(FT_GlyphSlotRec, bitmap, "Slot.Image");
    FIELD(FT_GlyphSlotRec, bitmap_left, "Slot.Left");
    FIELD(FT_GlyphSlotRec, bitmap_top, "Slot.Top");
    FIELD(FT_Bitmap, rows, "Bitmap.Rows");
    FIELD(FT_Bitmap, width, "Bitmap.Width");
    FIELD(FT_Bitmap, pitch, "Bitmap.Pitch");
    FIELD(FT_Bitmap, buffer, "Bitmap.Buffer");
    FIELD(FT_Bitmap, num_grays, "Bitmap.Grays");
    FIELD(FT_Bitmap, pixel_mode, "Bitmap.Mode");
    return 0;
}
