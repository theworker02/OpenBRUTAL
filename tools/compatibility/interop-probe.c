/* Independent C ABI probe. No third-party headers or runtime dependencies. */

#ifdef _WIN32
#define API __declspec(dllexport)
#else
#define API __attribute__((visibility("default")))
#endif

#include "interop-probe.h"

#ifdef _WIN32
#include "windows-probe.h"

API int __fastcall ob_fast(int a, int b, ob_fast_callback callback)
{
    return callback(a, b);
}

API int __thiscall ob_member(const int *instance, int delta)
{
    return *instance + delta;
}

API int __stdcall ob_dispatch(int value, ob_callback callback)
{
    return callback(value) + 1;
}

API int __cdecl ob_cdecl_dispatch(int value, ob_callback callback)
{
    return callback(value) - 1;
}
#endif

API size_t ob_frame_size(void) { return sizeof(ob_frame); }
API size_t ob_frame_offset(void) { return offsetof(ob_frame, values); }
API int ob_frame_edit(ob_frame *frame, size_t bytes)
{
    if (!frame || bytes < sizeof(*frame) ||
        frame->count > (bytes - offsetof(ob_frame, values)) / sizeof(uint16_t)) return 0;
    if (frame->mode != 6 || frame->delta != -121 || frame->sequence != 65535) return 0;
    frame->delta = -256;
    for (uint32_t i = 0; i < frame->count; ++i) frame->values[i] += frame->mode;
    return 1;
}

API size_t ob_layout(int index)
{
    const size_t layout[] = { sizeof(ob_packet), sizeof(ob_word), offsetof(ob_packet, data),
        offsetof(ob_packet, codes), offsetof(ob_packet, cookie), offsetof(ob_word, scalar) };
    return (unsigned)index < sizeof(layout)/sizeof(layout[0]) ? layout[index] : SIZE_MAX;
}

API ob_packet ob_adjust(ob_packet packet, float delta)
{
    packet.data.scalar += delta;
    packet.codes[2] += packet.tag;
    packet.cookie ^= 1;
    return packet;
}

API ob_word ob_reverse(ob_word input)
{
    input.bits = ~input.bits;
    return input;
}

API uint8_t ob_bool8(uint8_t value) { return value == 1 ? UINT8_MAX : 0; }
API uint32_t ob_bool32(uint32_t value) { return value == 1 ? UINT32_C(0x80000000) : 0; }
API int ob_scale(float *values, size_t count, float factor)
{
    if (!values) return 0;
    for (size_t i = 0; i < count; ++i) values[i] *= factor;
    return 1;
}
API uintptr_t ob_pointer(uintptr_t token) { return token; }
API uint32_t ob_token(uint32_t token) { return token; }
API size_t ob_length(const char *input)
{
    if (!input) return SIZE_MAX;
    const char *p=input;
    while (*p) ++p;
    return (size_t)(p-input);
}
API const char *ob_borrowed(int present)
{
    return present ? "caf\xc3\xa9" : NULL;
}
API int ob_apply(int value, int (*function)(int)) { return function(value); }
