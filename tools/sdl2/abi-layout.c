#include <stddef.h>
#include <SDL.h>

#define CHECK(test) _Static_assert((test), #test)
#define FIELD(path, offset) CHECK(offsetof(SDL_Event, path) == offset)
CHECK(sizeof(SDL_Event) == 56);
CHECK(SDL_PIXELFORMAT_RGBA32 == 0x16762004);
CHECK(SDL_INIT_VIDEO == 0x20 && SDL_RENDERER_SOFTWARE == 1 && SDL_TEXTUREACCESS_STREAMING == 1);
CHECK(SDL_WINDOW_HIDDEN == 8 && SDL_WINDOWPOS_CENTERED == 0x2fff0000);
CHECK(SDL_QUIT == 0x100 && SDL_WINDOWEVENT == 0x200);
CHECK(SDL_WINDOWEVENT_CLOSE == 14 && SDL_WINDOWEVENT_FOCUS_LOST == 13);
CHECK(SDL_WINDOWEVENT_SIZE_CHANGED == 6);
CHECK(SDL_KEYDOWN == 0x300 && SDL_KEYUP == 0x301 && SDL_TEXTEDITING_EXT == 0x305);
CHECK(SDL_MOUSEMOTION == 0x400 && SDL_MOUSEBUTTONDOWN == 0x401 && SDL_MOUSEBUTTONUP == 0x402);
CHECK(SDL_DROPFILE == 0x1000 && SDL_DROPTEXT == 0x1001);
FIELD(type,0);
FIELD(window.windowID,8);
FIELD(window.event,12);
FIELD(window.data1,16);
FIELD(window.data2,20);
FIELD(key.repeat,13);
FIELD(key.keysym.scancode,16);
FIELD(motion.x,20);
FIELD(motion.y,24);
FIELD(button.button,16);
FIELD(button.x,20);
FIELD(button.y,24);
FIELD(drop.file,8);
FIELD(editExt.text,16);
