#ifndef OPENBRUTAL_WINDOWS_PROBE_H
#define OPENBRUTAL_WINDOWS_PROBE_H
#ifndef API
#define API
#endif

typedef int (__stdcall *ob_callback)(int);
API int __stdcall ob_dispatch(int value, ob_callback callback);
API int __cdecl ob_cdecl_dispatch(int value, ob_callback callback);
#endif
