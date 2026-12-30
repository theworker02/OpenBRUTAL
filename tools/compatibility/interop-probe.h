#ifndef OPENBRUTAL_PROBE_H
#define OPENBRUTAL_PROBE_H
#include <stdint.h>
#include <stddef.h>
#ifndef API
#define API
#endif

typedef union ob_word {
    uint32_t bits;
    float scalar;
} ob_word;

typedef struct {
    uint8_t tag;
    ob_word data;
    uint16_t codes[3];
    uintptr_t cookie;
} ob_packet;

typedef struct ob_frame {
    unsigned int mode : 3;
    signed int delta : 9;
    unsigned int : 4;
    unsigned int sequence : 16;
    uint32_t count;
    uint16_t values[];
} ob_frame;

API size_t ob_frame_size(void);
API size_t ob_frame_offset(void);
API int ob_frame_edit(ob_frame *frame, size_t bytes);
API size_t ob_layout(int index);
API ob_packet ob_adjust(ob_packet packet, float delta);
API ob_word ob_reverse(ob_word input);
API uint8_t ob_bool8(uint8_t value);
API uint32_t ob_bool32(uint32_t value);
API uintptr_t ob_pointer(uintptr_t token);
API uint32_t ob_token(uint32_t token);
API size_t ob_length(const char *input);
API const char *ob_borrowed(int present);
API int ob_apply(int value, int (*function)(int));
API int ob_scale(float *values, size_t count, float factor);
#endif
