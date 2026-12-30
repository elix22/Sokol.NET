/* sokol_gamepad_windows.c -- XInput for Xbox and compatible controllers; PlayStation controllers, which XInput doesn't know, by HID. */
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <setupapi.h>
#include <hidsdi.h>
#include <stdio.h>
#include <stdlib.h>
#include "sokol_gamepad.h"
#include "sokol_gamepad_sony.h"

/* XInput is loaded when it runs, so the plugin needs no import library and works without it */
typedef struct { DWORD packet; WORD buttons; BYTE lt, rt; SHORT lx, ly, rx, ry; } xi_state;
typedef struct { WORD low, high; } xi_motors;
typedef struct { BYTE type, level; } xi_battery;
typedef DWORD (WINAPI *xi_get_fn)(DWORD, xi_state*);
typedef DWORD (WINAPI *xi_set_fn)(DWORD, xi_motors*);
typedef DWORD (WINAPI *xi_battery_fn)(DWORD, BYTE, xi_battery*);
static HMODULE xi; static xi_get_fn xi_get; static xi_set_fn xi_set; static xi_battery_fn xi_power;

enum { FREE, XINPUT, SONY };
typedef struct {
    int from, user, bluetooth, reading, shaking;
    HANDLE file; OVERLAPPED read, write; int in_size, out_size; uint8_t in[1024], out[1024], sequence;
    char path[512], name[96];
    ULONGLONG until, battery_at;
    sokolgamepad_state state;
} pad;
static pad pads[SOKOLGAMEPAD_MAX];
static ULONGLONG next_search; static int next_user;

static pad* free_pad(void) { for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) if (pads[i].from == FREE) return &pads[i]; return NULL; }

static void let_go(pad* p)
{
    if (p->from == SONY) {
        DWORD n; CancelIo(p->file);
        /* The buffers belong to the system until the canceled calls are over */
        if (p->reading) GetOverlappedResult(p->file, &p->read, &n, TRUE);
        GetOverlappedResult(p->file, &p->write, &n, TRUE);
        CloseHandle(p->file); CloseHandle(p->read.hEvent); CloseHandle(p->write.hEvent);
    }
    memset(p, 0, sizeof *p);
}

/* ---- PlayStation ---- */

static void open_sony(const char* path)
{
    HANDLE f; HIDD_ATTRIBUTES a; PHIDP_PREPARSED_DATA parsed = NULL; HIDP_CAPS caps; int kind; pad* p;
    for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) if (pads[i].from == SONY && !strcmp(pads[i].path, path)) return;
    if (strlen(path) >= sizeof pads[0].path) return;
    /* Without access rights first: only to ask what it is, which works for devices the system holds on to */
    f = CreateFileA(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return;
    a.Size = sizeof a;
    kind = HidD_GetAttributes(f, &a) && a.VendorID == SONY_VENDOR ? sony_kind(a.ProductID) : 0;
    memset(&caps, 0, sizeof caps);
    if (kind && HidD_GetPreparsedData(f, &parsed)) { HidP_GetCaps(parsed, &caps); HidD_FreePreparsedData(parsed); }
    CloseHandle(f);
    if (!kind || caps.UsagePage != 1 || caps.Usage != 5 || !(p = free_pad())) return;
    if (caps.InputReportByteLength > sizeof p->in || caps.OutputReportByteLength > sizeof p->out) return;
    f = CreateFileA(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, NULL);
    if (f == INVALID_HANDLE_VALUE) return;
    p->from = SONY; p->file = f; p->in_size = caps.InputReportByteLength; p->out_size = caps.OutputReportByteLength; p->bluetooth = p->in_size > 64;
    p->read.hEvent = CreateEventA(NULL, TRUE, FALSE, NULL); p->write.hEvent = CreateEventA(NULL, TRUE, TRUE, NULL);
    strcpy(p->path, path);
    strcpy(p->name, kind == SOKOLGAMEPAD_KIND_DUALSHOCK4 ? "DualShock 4" : a.ProductID == 0x0DF2 ? "DualSense Edge" : "DualSense");
    p->state.connected = 1; p->state.kind = kind; p->state.can_rumble = 1; p->state.battery = -1;
    if (p->bluetooth) { uint8_t feature[64] = { 0 }; int size; feature[0] = (uint8_t)sony_feature(kind, &size); HidD_GetFeature(f, feature, (ULONG)size); }
}

static void find_sony(void)
{
    GUID hid; HDEVINFO set; SP_DEVICE_INTERFACE_DATA one;
    HidD_GetHidGuid(&hid);
    set = SetupDiGetClassDevsA(&hid, NULL, NULL, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
    if (set == INVALID_HANDLE_VALUE) return;
    one.cbSize = sizeof one;
    for (DWORD i = 0; SetupDiEnumDeviceInterfaces(set, NULL, &hid, i, &one); i++) {
        DWORD size = 0; SP_DEVICE_INTERFACE_DETAIL_DATA_A* d;
        SetupDiGetDeviceInterfaceDetailA(set, &one, NULL, 0, &size, NULL);
        if (!size || !(d = (SP_DEVICE_INTERFACE_DETAIL_DATA_A*)malloc(size))) continue;
        d->cbSize = sizeof *d;
        if (SetupDiGetDeviceInterfaceDetailA(set, &one, d, size, NULL, NULL)) open_sony(d->DevicePath);
        free(d);
    }
    SetupDiDestroyDeviceInfoList(set);
}

static void read_sony(pad* p)
{
    /* Up to 1000 reports a second wait in the system's queue: take them all, the last one counts */
    for (int i = 0; i < 128; i++) {
        DWORD n = 0;
        if (!p->reading) {
            ResetEvent(p->read.hEvent);
            if (!ReadFile(p->file, p->in, (DWORD)p->in_size, NULL, &p->read) && GetLastError() != ERROR_IO_PENDING) { let_go(p); return; }
            p->reading = 1;
        }
        if (!GetOverlappedResult(p->file, &p->read, &n, FALSE)) {
            if (GetLastError() == ERROR_IO_INCOMPLETE) return;
            p->reading = 0; let_go(p); return; /* Gone */
        }
        p->reading = 0;
        sony_read(p->state.kind, p->in, (int)n, &p->state);
    }
}

static bool shake_sony(pad* p, float low, float high)
{
    uint8_t report[78]; int size; DWORD n;
    /* One at a time: the one before may still be on its way over Bluetooth */
    if (WaitForSingleObject(p->write.hEvent, low > 0 || high > 0 ? 0 : 50) != WAIT_OBJECT_0) return false;
    size = sony_rumble(p->state.kind, p->bluetooth != 0, &p->sequence, low, high, report);
    memset(p->out, 0, sizeof p->out); memcpy(p->out, report, (size_t)size);
    ResetEvent(p->write.hEvent);
    /* Windows wants the size the device names, which is larger than the report */
    if (WriteFile(p->file, p->out, (DWORD)(p->out_size > size ? p->out_size : size), &n, &p->write) || GetLastError() == ERROR_IO_PENDING) return true;
    SetEvent(p->write.hEvent); return false;
}

/* ---- Xbox ---- */

static float stick(SHORT v) { return v < 0 ? v / 32768.0f : v / 32767.0f; }

static void read_xbox(pad* p, const xi_state* x, ULONGLONG now)
{
    static const struct { WORD xi; uint32_t bit; } map[] = {
        { 0x0001, SOKOLGAMEPAD_UP }, { 0x0002, SOKOLGAMEPAD_DOWN }, { 0x0004, SOKOLGAMEPAD_LEFT }, { 0x0008, SOKOLGAMEPAD_RIGHT },
        { 0x0010, SOKOLGAMEPAD_START }, { 0x0020, SOKOLGAMEPAD_SELECT }, { 0x0040, SOKOLGAMEPAD_L3 }, { 0x0080, SOKOLGAMEPAD_R3 },
        { 0x0100, SOKOLGAMEPAD_L1 }, { 0x0200, SOKOLGAMEPAD_R1 }, { 0x1000, SOKOLGAMEPAD_SOUTH }, { 0x2000, SOKOLGAMEPAD_EAST },
        { 0x4000, SOKOLGAMEPAD_WEST }, { 0x8000, SOKOLGAMEPAD_NORTH } };
    sokolgamepad_state* s = &p->state; uint32_t b = 0;
    for (int i = 0; i < (int)(sizeof map / sizeof *map); i++) if (x->buttons & map[i].xi) b |= map[i].bit;
    s->left_x = stick(x->lx); s->left_y = stick(x->ly); s->right_x = stick(x->rx); s->right_y = stick(x->ry);
    s->left_trigger = x->lt / 255.0f; s->right_trigger = x->rt / 255.0f;
    s->buttons = b | (x->lt >= 128 ? SOKOLGAMEPAD_L2 : 0) | (x->rt >= 128 ? SOKOLGAMEPAD_R2 : 0);
    if (xi_power && now >= p->battery_at) {
        xi_battery power; p->battery_at = now + 10000; s->battery = -1;
        if (!xi_power((DWORD)p->user, 0, &power) && (power.type == 2 || power.type == 3)) s->battery = power.level / 3.0f;
    }
}

/* ---- */

void sokolgamepad_init(void)
{
    static const char* const dlls[] = { "xinput1_4.dll", "xinput1_3.dll", "xinput9_1_0.dll" };
    for (int i = 0; !xi && i < 3; i++) xi = LoadLibraryExA(dlls[i], NULL, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (xi) {
        xi_get = (xi_get_fn)(void*)GetProcAddress(xi, "XInputGetState"); xi_set = (xi_set_fn)(void*)GetProcAddress(xi, "XInputSetState");
        xi_power = (xi_battery_fn)(void*)GetProcAddress(xi, "XInputGetBatteryInformation");
    }
    next_search = 0; sokolgamepad_update();
}

void sokolgamepad_update(void)
{
    ULONGLONG now = GetTickCount64(); xi_state x; bool search = now >= next_search;
    for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) {
        pad* p = &pads[i];
        if (p->from == SONY) read_sony(p);
        else if (p->from == XINPUT) { if (xi_get((DWORD)p->user, &x)) let_go(p); else read_xbox(p, &x, now); }
        if (p->until && now >= p->until) { p->until = 0; sokolgamepad_rumble(i, 0, 0, 0); }
    }
    if (!search) return;
    next_search = now + 1000;
    /* Asking XInput for an empty place takes milliseconds: one place at a time */
    if (xi_get) {
        bool taken = false; pad* p = free_pad();
        for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) taken |= pads[i].from == XINPUT && pads[i].user == next_user;
        if (!taken && p && !xi_get((DWORD)next_user, &x)) {
            p->from = XINPUT; p->user = next_user; strcpy(p->name, "Xbox controller");
            p->state.connected = 1; p->state.kind = SOKOLGAMEPAD_KIND_XBOX; p->state.can_rumble = xi_set != NULL; p->state.battery = -1;
            read_xbox(p, &x, now);
        }
        next_user = (next_user + 1) & 3;
        if (next_user) next_search = now + 250;
    }
    if (!next_user || !xi_get) find_sony();
}

bool sokolgamepad_get(int slot, sokolgamepad_state* state)
{
    if (slot < 0 || slot >= SOKOLGAMEPAD_MAX || pads[slot].from == FREE) { memset(state, 0, sizeof *state); return false; }
    *state = pads[slot].state; return true;
}

const char* sokolgamepad_name(int slot) { return slot < 0 || slot >= SOKOLGAMEPAD_MAX ? "" : pads[slot].name; }

static float within(float v) { return v > 0 ? v < 1 ? v : 1 : 0; }
bool sokolgamepad_rumble(int slot, float low, float high, int milliseconds)
{
    pad* p; bool good;
    if (slot < 0 || slot >= SOKOLGAMEPAD_MAX || !pads[slot].state.can_rumble) return false;
    p = &pads[slot];
    if (milliseconds <= 0) low = high = 0;
    low = within(low); high = within(high);
    if (p->from == SONY) good = shake_sony(p, low, high);
    else { xi_motors m; m.low = (WORD)(low * 65535); m.high = (WORD)(high * 65535); good = !xi_set((DWORD)p->user, &m); }
    if (low > 0 || high > 0) { if (good) p->until = GetTickCount64() + (ULONGLONG)milliseconds; }
    else if (!good) p->until = GetTickCount64() + 20; /* It must stop: again at a later update */
    else p->until = 0;
    return good;
}

void sokolgamepad_shutdown(void)
{
    for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) if (pads[i].from != FREE) { sokolgamepad_rumble(i, 0, 0, 0); let_go(&pads[i]); }
}
