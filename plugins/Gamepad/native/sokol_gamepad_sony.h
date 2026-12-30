/* sokol_gamepad_sony.h -- the HID reports of the DualShock 4 and the DualSense, for systems that don't decode them themselves (Windows).
   Pure functions, no system calls. Facts about the reports as in the Linux kernel's description of the devices. */
#ifndef SOKOL_GAMEPAD_SONY_H
#define SOKOL_GAMEPAD_SONY_H
#include "sokol_gamepad.h"
#include <string.h>

#define SONY_VENDOR 0x054C
static int sony_kind(int product)
{
    switch (product) {
        case 0x05C4: case 0x09CC: case 0x0BA0: return SOKOLGAMEPAD_KIND_DUALSHOCK4;
        case 0x0CE6: case 0x0DF2: return SOKOLGAMEPAD_KIND_DUALSENSE;
        default: return SOKOLGAMEPAD_KIND_OTHER;
    }
}

/* CRC-32 of a one-byte prefix and the report, which Bluetooth reports end with */
static uint32_t sony_crc(uint8_t prefix, const uint8_t* data, int size)
{
    uint32_t crc = 0xFFFFFFFFu;
    for (int i = -1; i < size; i++) { crc ^= i < 0 ? prefix : data[i]; for (int k = 0; k < 8; k++) crc = crc >> 1 ^ (0xEDB88320u & (0u - (crc & 1))); }
    return ~crc;
}
static bool sony_crc_good(const uint8_t* r, int size)
{
    uint32_t c = sony_crc(0xA1, r, size - 4);
    return r[size - 4] == (uint8_t)c && r[size - 3] == (uint8_t)(c >> 8) && r[size - 2] == (uint8_t)(c >> 16) && r[size - 1] == (uint8_t)(c >> 24);
}

static float sony_axis(uint8_t v) { float f = ((float)v - 128) / 127; return f < -1 ? -1 : f; }
static uint32_t sony_buttons(uint8_t a, uint8_t b, uint8_t c)
{
    static const uint32_t pad[8] = { SOKOLGAMEPAD_UP, SOKOLGAMEPAD_UP | SOKOLGAMEPAD_RIGHT, SOKOLGAMEPAD_RIGHT, SOKOLGAMEPAD_RIGHT | SOKOLGAMEPAD_DOWN,
        SOKOLGAMEPAD_DOWN, SOKOLGAMEPAD_DOWN | SOKOLGAMEPAD_LEFT, SOKOLGAMEPAD_LEFT, SOKOLGAMEPAD_LEFT | SOKOLGAMEPAD_UP };
    uint32_t n = (a & 15) < 8 ? pad[a & 15] : 0;
    if (a & 0x10) n |= SOKOLGAMEPAD_WEST;
    if (a & 0x20) n |= SOKOLGAMEPAD_SOUTH;
    if (a & 0x40) n |= SOKOLGAMEPAD_EAST;
    if (a & 0x80) n |= SOKOLGAMEPAD_NORTH;
    if (b & 0x01) n |= SOKOLGAMEPAD_L1;
    if (b & 0x02) n |= SOKOLGAMEPAD_R1;
    if (b & 0x10) n |= SOKOLGAMEPAD_SELECT;
    if (b & 0x20) n |= SOKOLGAMEPAD_START;
    if (b & 0x40) n |= SOKOLGAMEPAD_L3;
    if (b & 0x80) n |= SOKOLGAMEPAD_R3;
    if (c & 0x01) n |= SOKOLGAMEPAD_GUIDE;
    if (c & 0x02) n |= SOKOLGAMEPAD_TOUCHPAD;
    return n;
}

/* Reads one input report, its id first. false when it isn't one with the controls in it.
   The controller starts with short reports on Bluetooth (id 1, 10 bytes) and sends the long ones once sony_feature() was asked of it. */
static bool sony_read(int kind, const uint8_t* r, int size, sokolgamepad_state* s)
{
    const uint8_t *sticks, *b; uint8_t l2, r2; int charge = -1;
    if (kind == SOKOLGAMEPAD_KIND_DUALSHOCK4) {
        const uint8_t* d;
        if (r[0] == 0x11 && size >= 78 && sony_crc_good(r, 78)) d = r + 3;
        else if (r[0] == 0x01 && size >= 10) d = r + 1;
        else return false;
        sticks = d; b = d + 4; l2 = d[7]; r2 = d[8];
        if (r[0] == 0x11 || size >= 64) charge = d[29];  /* On a cable 0-10 plus "full", else 0-8 */
        if (charge >= 0) { int cable = charge & 0x10, n = charge & 15; s->battery = cable ? (n >= 10 ? 1 : n / 10.0f) : (n >= 8 ? 1 : n / 8.0f); }
    } else {
        if ((r[0] == 0x31 && size >= 78 && sony_crc_good(r, 78)) || (r[0] == 0x01 && size >= 64)) {
            const uint8_t* d = r + (r[0] == 0x31 ? 2 : 1); int n;
            sticks = d; b = d + 7; l2 = d[4]; r2 = d[5];
            charge = d[52]; n = charge & 15; s->battery = charge >> 4 == 2 || n >= 10 ? 1 : n / 10.0f;
        } else if (r[0] == 0x01 && size >= 10) { sticks = r + 1; b = r + 5; l2 = r[8]; r2 = r[9]; }
        else return false;
    }
    s->left_x = sony_axis(sticks[0]); s->left_y = -sony_axis(sticks[1]); s->right_x = sony_axis(sticks[2]); s->right_y = -sony_axis(sticks[3]);
    s->left_trigger = l2 / 255.0f; s->right_trigger = r2 / 255.0f;
    s->buttons = sony_buttons(b[0], b[1], b[2]) | (l2 >= 128 ? SOKOLGAMEPAD_L2 : 0) | (r2 >= 128 ? SOKOLGAMEPAD_R2 : 0);
    return true;
}

/* Asking for this feature report (its id and size, the id included) switches a Bluetooth controller to long reports */
static int sony_feature(int kind, int* size)
{
    if (kind == SOKOLGAMEPAD_KIND_DUALSHOCK4) { *size = 37; return 0x02; }
    *size = 41; return 0x05;
}

/* Writes the output report for the motors into out (78 bytes) and tells its size. */
static int sony_rumble(int kind, bool bluetooth, uint8_t* sequence, float low, float high, uint8_t* out)
{
    uint8_t heavy = (uint8_t)(low * 255 + 0.5f), light = (uint8_t)(high * 255 + 0.5f); uint8_t* d; int size;
    memset(out, 0, 78);
    if (kind == SOKOLGAMEPAD_KIND_DUALSHOCK4) {
        if (bluetooth) { out[0] = 0x11; out[1] = 0xC0; d = out + 3; size = 78; } else { out[0] = 0x05; d = out + 1; size = 32; }
        d[0] = 0x01; d[3] = light; d[4] = heavy;    /* Only the motors: the light keeps its color */
    } else {
        if (bluetooth) { out[0] = 0x31; out[1] = (uint8_t)(*sequence << 4); *sequence = (*sequence + 1) & 15; out[2] = 0x10; d = out + 3; size = 78; }
        else { out[0] = 0x02; d = out + 1; size = 48; }
        d[0] = 0x03; d[2] = light; d[3] = heavy;
    }
    if (bluetooth) { uint32_t c = sony_crc(0xA2, out, 74); for (int i = 0; i < 4; i++) out[74 + i] = (uint8_t)(c >> 8 * i); }
    return size;
}
#endif
