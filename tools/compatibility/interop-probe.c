/* Independent C ABI probe. No third-party headers or runtime dependencies. */
#include <stdint.h>
#include <stddef.h>

#ifdef _WIN32
#define API __declspec(dllexport)
#else
#define API __attribute__((visibility("default")))
#endif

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
