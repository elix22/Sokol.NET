/* sokol_gamepad_web.c -- the browsers' Gamepad API. A browser shows a controller to the page only after a button on it was pressed there. */
#include "sokol_gamepad.h"
#include <emscripten.h>
#include <string.h>

static sokolgamepad_state states[SOKOLGAMEPAD_MAX];
static char names[SOKOLGAMEPAD_MAX][96];

/* The fields in the order of sokolgamepad_state */
EM_JS(void, sokolgamepad_js_read, (int slot, sokolgamepad_state* state, char* name, int size), {
    var list = navigator.getGamepads ? navigator.getGamepads() : [];
    var g = list[slot], at = state >> 2;
    var was = HEAP32[at] !== 0;
    if (!g || !g.connected) { if (was) { HEAP32.fill(0, at, at + 11); HEAPU8[name] = 0; } return; }
    if (!was) {
        var id = g.id.toLowerCase(), kind = 0;
        var sony = id.indexOf('054c') >= 0;
        if (sony && (id.indexOf('05c4') >= 0 || id.indexOf('09cc') >= 0 || id.indexOf('0ba0') >= 0) || id.indexOf('dualshock') >= 0) kind = 1;
        else if (sony && (id.indexOf('0ce6') >= 0 || id.indexOf('0df2') >= 0) || id.indexOf('dualsense') >= 0) kind = 2;
        else if (id.indexOf('045e') >= 0 || id.indexOf('xbox') >= 0 || id.indexOf('xinput') >= 0) kind = 3;
        else if (id.indexOf('057e') >= 0 || id.indexOf('pro controller') >= 0) kind = 4;
        HEAP32[at] = 1; HEAP32[at + 1] = kind; HEAPF32[at + 10] = -1;
        /* "Name (STANDARD GAMEPAD Vendor: 054c Product: 09cc)" in Chrome, "054c-09cc-Name" in Firefox */
        var cut = g.id.lastIndexOf('Vendor:'), shown = cut > 0 ? g.id.slice(0, g.id.lastIndexOf('\x28', cut)) : g.id.split('-').slice(-1)[0];
        stringToUTF8(shown.trim(), name, size);
    }
    var bits = 0, count = Math.min(g.buttons.length, 18);
    for (var i = 0; i < count; i++) if (i === 6 || i === 7 ? g.buttons[i].value >= 0.5 : g.buttons[i].pressed) bits |= 1 << i;
    HEAPU32[at + 2] = bits;
    HEAP32[at + 3] = g.vibrationActuator && g.vibrationActuator.playEffect ? 1 : 0;
    HEAPF32[at + 4] = g.axes[0] || 0; HEAPF32[at + 5] = -(g.axes[1] || 0); HEAPF32[at + 6] = g.axes[2] || 0; HEAPF32[at + 7] = -(g.axes[3] || 0);
    HEAPF32[at + 8] = g.buttons[6] ? g.buttons[6].value : 0; HEAPF32[at + 9] = g.buttons[7] ? g.buttons[7].value : 0;
});

EM_JS(int, sokolgamepad_js_rumble, (int slot, float low, float high, int ms), {
    var g = navigator.getGamepads ? navigator.getGamepads()[slot] : null, v = g && g.vibrationActuator;
    if (!v || !v.playEffect) return 0;
    var done = low > 0 || high > 0 ? v.playEffect('dual-rumble', { duration: Math.min(ms, 5000), strongMagnitude: low, weakMagnitude: high }) : v.reset ? v.reset() : null;
    if (done && done.catch) done.catch(function() {});
    return 1;
});

_Static_assert(sizeof(sokolgamepad_state) == 11 * 4, "sokolgamepad_js_read writes these fields by number");

void sokolgamepad_init(void) { sokolgamepad_update(); }
void sokolgamepad_shutdown(void) { memset(states, 0, sizeof states); memset(names, 0, sizeof names); }
void sokolgamepad_update(void) { for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) sokolgamepad_js_read(i, &states[i], names[i], sizeof names[i]); }

bool sokolgamepad_get(int slot, sokolgamepad_state* state)
{
    if (slot < 0 || slot >= SOKOLGAMEPAD_MAX) { memset(state, 0, sizeof *state); return false; }
    *state = states[slot]; return state->connected != 0;
}
const char* sokolgamepad_name(int slot) { return slot < 0 || slot >= SOKOLGAMEPAD_MAX ? "" : names[slot]; }

static float within(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
bool sokolgamepad_rumble(int slot, float low, float high, int milliseconds)
{
    if (slot < 0 || slot >= SOKOLGAMEPAD_MAX || !states[slot].can_rumble) return false;
    if (milliseconds <= 0) low = high = 0;
    return sokolgamepad_js_rumble(slot, within(low), within(high), milliseconds) != 0;
}
