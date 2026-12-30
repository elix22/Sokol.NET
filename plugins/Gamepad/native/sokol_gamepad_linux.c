/* sokol_gamepad_linux.c -- evdev (/dev/input/event*). The kernel's drivers give every controller the same names for its buttons and axes.
   The system gives the person at the screen the right to read controllers (udev's uaccess); without it there are none. */
#define _GNU_SOURCE
#include "sokol_gamepad.h"
#include <dirent.h>
#include <errno.h>
#include <fcntl.h>
#include <linux/input.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/ioctl.h>
#include <time.h>
#include <unistd.h>

typedef struct { int min, max; } range;
typedef struct {
    int used, fd, event, effect, lost;
    range axis[ABS_CNT]; float at[ABS_CNT]; int rx, ry, lt, rt;
    unsigned char keys[KEY_CNT / 8 + 1];
    char name[96], battery[300]; double battery_at;
    sokolgamepad_state state;
} pad;
static pad pads[SOKOLGAMEPAD_MAX];
static double next_search;

#define HAS(bits, n) ((bits)[(n) >> 3] >> ((n) & 7) & 1)
static double seconds(void) { struct timespec t; clock_gettime(CLOCK_MONOTONIC, &t); return (double)t.tv_sec + (double)t.tv_nsec * 1e-9; }

static void let_go(pad* p) { close(p->fd); memset(p, 0, sizeof *p); }

static int kind_of(const struct input_id* id)
{
    if (id->vendor == 0x054C) switch (id->product) {
        case 0x05C4: case 0x09CC: case 0x0BA0: return SOKOLGAMEPAD_KIND_DUALSHOCK4;
        case 0x0CE6: case 0x0DF2: return SOKOLGAMEPAD_KIND_DUALSENSE;
    }
    return id->vendor == 0x045E ? SOKOLGAMEPAD_KIND_XBOX : id->vendor == 0x057E ? SOKOLGAMEPAD_KIND_SWITCH : SOKOLGAMEPAD_KIND_OTHER;
}

/* Everything as it is now: at the start, and when events were lost */
static void read_all(pad* p)
{
    struct input_absinfo a;
    memset(p->keys, 0, sizeof p->keys); ioctl(p->fd, EVIOCGKEY(sizeof p->keys), p->keys);
    for (int i = 0; i < ABS_CNT; i++) if (p->axis[i].max > p->axis[i].min && ioctl(p->fd, EVIOCGABS(i), &a) >= 0) p->at[i] = (float)a.value;
}

static void read_battery(pad* p, double now)
{
    FILE* f; int n;
    if (now < p->battery_at) return;
    p->battery_at = now + 10; p->state.battery = -1;
    if (p->battery[0] && (f = fopen(p->battery, "r"))) { if (fscanf(f, "%d", &n) == 1) p->state.battery = (float)n / 100; fclose(f); }
}

static void find_battery(pad* p)
{
    char folder[128]; DIR* d; struct dirent* e;
    snprintf(folder, sizeof folder, "/sys/class/input/event%d/device/device/power_supply", p->event);
    if (!(d = opendir(folder))) return;
    while ((e = readdir(d))) if (e->d_name[0] != '.' && strlen(e->d_name) < 128) { snprintf(p->battery, sizeof p->battery, "%s/%.128s/capacity", folder, e->d_name); break; }
    closedir(d);
}

static void open_pad(int number)
{
    char path[64]; int fd, can_write = 1; pad* p = NULL; struct input_id id = { 0 };
    unsigned char keys[KEY_CNT / 8 + 1] = { 0 }, axes[ABS_CNT / 8 + 1] = { 0 }, effects[FF_CNT / 8 + 1] = { 0 }; struct input_absinfo a;
    for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) { if (pads[i].used && pads[i].event == number) return; if (!pads[i].used && !p) p = &pads[i]; }
    if (!p) return;
    snprintf(path, sizeof path, "/dev/input/event%d", number);
    if ((fd = open(path, O_RDWR | O_NONBLOCK | O_CLOEXEC)) < 0) { can_write = 0; if ((fd = open(path, O_RDONLY | O_NONBLOCK | O_CLOEXEC)) < 0) return; }
    ioctl(fd, EVIOCGBIT(EV_KEY, sizeof keys), keys); ioctl(fd, EVIOCGBIT(EV_ABS, sizeof axes), axes);
    /* BTN_GAMEPAD is what the kernel's rules ask of a gamepad. The touchpad and motion sensors of one are devices of their own without it. */
    if (!HAS(keys, BTN_GAMEPAD) || !HAS(axes, ABS_X) || !HAS(axes, ABS_Y)) { close(fd); return; }
    memset(p, 0, sizeof *p); p->used = 1; p->fd = fd; p->event = number; p->effect = -1;
    ioctl(fd, EVIOCGNAME(sizeof p->name - 1), p->name); ioctl(fd, EVIOCGID, &id); ioctl(fd, EVIOCGBIT(EV_FF, sizeof effects), effects);
    for (int i = 0; i < ABS_CNT; i++) if (HAS(axes, i) && ioctl(fd, EVIOCGABS(i), &a) >= 0) { p->axis[i].min = a.minimum; p->axis[i].max = a.maximum; }
    /* Triggers on Z and RZ, right stick on RX and RY; or, with triggers called gas and brake, the right stick on Z and RZ */
    if (HAS(axes, ABS_GAS) && HAS(axes, ABS_BRAKE) && !HAS(axes, ABS_RX)) { p->lt = ABS_BRAKE; p->rt = ABS_GAS; p->rx = ABS_Z; p->ry = ABS_RZ; }
    else { p->lt = ABS_Z; p->rt = ABS_RZ; p->rx = ABS_RX; p->ry = ABS_RY; }
    p->state.connected = 1; p->state.kind = kind_of(&id); p->state.battery = -1; p->state.can_rumble = can_write && HAS(effects, FF_RUMBLE);
    find_battery(p); read_all(p);
}

static float axis(const pad* p, int i) { const range* r = &p->axis[i]; return r->max > r->min ? 2 * (p->at[i] - (float)r->min) / (float)(r->max - r->min) - 1 : 0; }
static float trigger(const pad* p, int i, int button)
{
    const range* r = &p->axis[i]; return r->max > r->min ? (p->at[i] - (float)r->min) / (float)(r->max - r->min) : HAS(p->keys, button) ? 1.0f : 0.0f;
}

static void read_pad(pad* p)
{
    static const struct { int key; uint32_t bit; } map[] = {
        { BTN_SOUTH, SOKOLGAMEPAD_SOUTH }, { BTN_EAST, SOKOLGAMEPAD_EAST }, { BTN_TL, SOKOLGAMEPAD_L1 }, { BTN_TR, SOKOLGAMEPAD_R1 },
        { BTN_SELECT, SOKOLGAMEPAD_SELECT }, { BTN_START, SOKOLGAMEPAD_START }, { BTN_MODE, SOKOLGAMEPAD_GUIDE },
        { BTN_THUMBL, SOKOLGAMEPAD_L3 }, { BTN_THUMBR, SOKOLGAMEPAD_R3 }, { BTN_DPAD_UP, SOKOLGAMEPAD_UP }, { BTN_DPAD_DOWN, SOKOLGAMEPAD_DOWN },
        { BTN_DPAD_LEFT, SOKOLGAMEPAD_LEFT }, { BTN_DPAD_RIGHT, SOKOLGAMEPAD_RIGHT } };
    struct input_event e[64]; ssize_t n; sokolgamepad_state* s = &p->state; uint32_t b = 0; float hx, hy;
    while ((n = read(p->fd, e, sizeof e)) > 0)
        for (int i = 0; i < (int)(n / (ssize_t)sizeof *e); i++) {
            if (e[i].type == EV_SYN) { if (e[i].code == SYN_DROPPED) p->lost = 1; else if (e[i].code == SYN_REPORT && p->lost) { p->lost = 0; read_all(p); } }
            else if (p->lost) continue;
            else if (e[i].type == EV_KEY && e[i].code < KEY_CNT) { unsigned char* k = &p->keys[e[i].code >> 3], bit = (unsigned char)(1 << (e[i].code & 7)); if (e[i].value) *k |= bit; else *k &= (unsigned char)~bit; }
            else if (e[i].type == EV_ABS && e[i].code < ABS_CNT) p->at[e[i].code] = (float)e[i].value;
        }
    if (n == 0 || (n < 0 && errno != EAGAIN && errno != EINTR)) { let_go(p); return; }
    for (int i = 0; i < (int)(sizeof map / sizeof *map); i++) if (HAS(p->keys, map[i].key)) b |= map[i].bit;
    /* The driver of Xbox controllers calls X north and Y west, after the letters, not the places */
    if (HAS(p->keys, BTN_NORTH)) b |= s->kind == SOKOLGAMEPAD_KIND_XBOX ? SOKOLGAMEPAD_WEST : SOKOLGAMEPAD_NORTH;
    if (HAS(p->keys, BTN_WEST)) b |= s->kind == SOKOLGAMEPAD_KIND_XBOX ? SOKOLGAMEPAD_NORTH : SOKOLGAMEPAD_WEST;
    hx = axis(p, ABS_HAT0X); hy = axis(p, ABS_HAT0Y);
    if (hx < -0.5f) b |= SOKOLGAMEPAD_LEFT;
    if (hx > 0.5f) b |= SOKOLGAMEPAD_RIGHT;
    if (hy < -0.5f) b |= SOKOLGAMEPAD_UP;
    if (hy > 0.5f) b |= SOKOLGAMEPAD_DOWN;
    s->left_x = axis(p, ABS_X); s->left_y = -axis(p, ABS_Y); s->right_x = axis(p, p->rx); s->right_y = -axis(p, p->ry);
    s->left_trigger = trigger(p, p->lt, BTN_TL2); s->right_trigger = trigger(p, p->rt, BTN_TR2);
    s->buttons = b | (s->left_trigger >= 0.5f ? SOKOLGAMEPAD_L2 : 0) | (s->right_trigger >= 0.5f ? SOKOLGAMEPAD_R2 : 0);
}

void sokolgamepad_init(void) { next_search = 0; sokolgamepad_update(); }

void sokolgamepad_update(void)
{
    double now = seconds();
    if (now >= next_search) {
        DIR* d = opendir("/dev/input"); struct dirent* e; int n; next_search = now + 1;
        if (d) { while ((e = readdir(d))) if (sscanf(e->d_name, "event%d", &n) == 1) open_pad(n); closedir(d); }
    }
    for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) if (pads[i].used) { read_battery(&pads[i], now); read_pad(&pads[i]); }
}

bool sokolgamepad_get(int slot, sokolgamepad_state* state)
{
    if (slot < 0 || slot >= SOKOLGAMEPAD_MAX || !pads[slot].used) { memset(state, 0, sizeof *state); return false; }
    *state = pads[slot].state; return true;
}

const char* sokolgamepad_name(int slot) { return slot < 0 || slot >= SOKOLGAMEPAD_MAX ? "" : pads[slot].name; }

static unsigned short strength(float v) { return (unsigned short)(fminf(1, fmaxf(0, v)) * 65535); }
bool sokolgamepad_rumble(int slot, float low, float high, int milliseconds)
{
    struct ff_effect e; struct input_event go; pad* p; bool stop = milliseconds <= 0 || (low <= 0 && high <= 0);
    if (slot < 0 || slot >= SOKOLGAMEPAD_MAX || !pads[slot].state.can_rumble) return false;
    p = &pads[slot]; if (stop && p->effect < 0) return true;
    memset(&go, 0, sizeof go); go.type = EV_FF;
    if (!stop) {
        memset(&e, 0, sizeof e); e.type = FF_RUMBLE; e.id = (short)p->effect; e.replay.length = (unsigned short)(milliseconds > 32767 ? 32767 : milliseconds);
        e.u.rumble.strong_magnitude = strength(low); e.u.rumble.weak_magnitude = strength(high);
        if (ioctl(p->fd, EVIOCSFF, &e) < 0) return false;
        p->effect = e.id; go.value = 1;
    }
    go.code = (unsigned short)p->effect;
    return write(p->fd, &go, sizeof go) == (ssize_t)sizeof go;
}

void sokolgamepad_shutdown(void) { for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) if (pads[i].used) let_go(&pads[i]); }
