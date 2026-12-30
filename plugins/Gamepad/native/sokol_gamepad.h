/* sokol_gamepad.h -- game controllers for Sokol.NET.
   Android (InputDevice), iOS/macOS (GameController + CoreHaptics), Windows (XInput + Sony HID), Linux (evdev), Web (Gamepad API).

   Polling: call sokolgamepad_update() once a frame, on the thread that called sokolgamepad_init(), then read with sokolgamepad_get().
   A controller keeps its slot from the moment it connects until it disconnects. */
#ifndef SOKOL_GAMEPAD_H
#define SOKOL_GAMEPAD_H

#include <stdbool.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define SOKOLGAMEPAD_MAX 4

/* Bits of sokolgamepad_state.buttons, in the order of the W3C "standard" mapping. Named by place, as the letters and signs differ by maker. */
enum {
    SOKOLGAMEPAD_SOUTH = 1 << 0,  /* PlayStation cross,    Xbox A */
    SOKOLGAMEPAD_EAST  = 1 << 1,  /* PlayStation circle,   Xbox B */
    SOKOLGAMEPAD_WEST  = 1 << 2,  /* PlayStation square,   Xbox X */
    SOKOLGAMEPAD_NORTH = 1 << 3,  /* PlayStation triangle, Xbox Y */
    SOKOLGAMEPAD_L1 = 1 << 4, SOKOLGAMEPAD_R1 = 1 << 5,
    SOKOLGAMEPAD_L2 = 1 << 6, SOKOLGAMEPAD_R2 = 1 << 7,        /* the triggers, pressed at least half way */
    SOKOLGAMEPAD_SELECT = 1 << 8, SOKOLGAMEPAD_START = 1 << 9, /* Share/Create and Options, View and Menu */
    SOKOLGAMEPAD_L3 = 1 << 10, SOKOLGAMEPAD_R3 = 1 << 11,
    SOKOLGAMEPAD_UP = 1 << 12, SOKOLGAMEPAD_DOWN = 1 << 13, SOKOLGAMEPAD_LEFT = 1 << 14, SOKOLGAMEPAD_RIGHT = 1 << 15,
    SOKOLGAMEPAD_GUIDE = 1 << 16, SOKOLGAMEPAD_TOUCHPAD = 1 << 17
};

enum { SOKOLGAMEPAD_KIND_OTHER, SOKOLGAMEPAD_KIND_DUALSHOCK4, SOKOLGAMEPAD_KIND_DUALSENSE, SOKOLGAMEPAD_KIND_XBOX, SOKOLGAMEPAD_KIND_SWITCH };

typedef struct sokolgamepad_state {
    int32_t  connected;
    int32_t  kind;
    uint32_t buttons;
    int32_t  can_rumble;
    float    left_x, left_y, right_x, right_y;     /* -1..1, right and up are positive */
    float    left_trigger, right_trigger;          /* 0..1 */
    float    battery;                              /* 0..1, -1 when unknown */
} sokolgamepad_state;

void sokolgamepad_init(void);
void sokolgamepad_shutdown(void);
void sokolgamepad_update(void);
/* false, and an empty state, when no controller has this slot. */
bool sokolgamepad_get(int slot, sokolgamepad_state* state);
/* What the system calls the controller, UTF-8. Never null; valid until the next update. */
const char* sokolgamepad_name(int slot);
/* low: the heavy motor, high: the light one, 0..1 each. Replaces what still runs; 0, 0 stops it. false when it can't. */
bool sokolgamepad_rumble(int slot, float low, float high, int milliseconds);

#ifdef __cplusplus
}
#endif
#endif
