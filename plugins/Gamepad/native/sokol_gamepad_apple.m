/* sokol_gamepad_apple.m -- GameController and CoreHaptics (iOS, macOS). ARC. Everything runs on the main thread, which is sokol's too. */
#import <GameController/GameController.h>
#import <CoreHaptics/CoreHaptics.h>
#include "sokol_gamepad.h"
#include <math.h>
#include <string.h>

/* One motor. The haptic pattern is endless and its strength is changed as it runs: a new pattern for every change would stutter. */
@interface SokolGamepadMotor : NSObject
@property CHHapticEngine* engine;
@property id<CHHapticPatternPlayer> player;
@property BOOL broken;
@end
@implementation SokolGamepadMotor
- (instancetype)initWith:(GCController*)controller locality:(GCHapticsLocality)locality {
    if ((self = [super init])) {
        self.engine = [controller.haptics createEngineWithLocality:locality];
        if (!self.engine) return nil;
        __weak SokolGamepadMotor* weak = self;
        /* Both come on another thread: when the app goes to the background, or the system's haptic service starts anew */
        self.engine.stoppedHandler = ^(CHHapticEngineStoppedReason reason) { dispatch_async(dispatch_get_main_queue(), ^{ weak.player = nil; }); };
        self.engine.resetHandler = ^{ dispatch_async(dispatch_get_main_queue(), ^{ weak.player = nil; }); };
    }
    return self;
}
- (BOOL)set:(float)strength {
    if (self.broken) return NO;
    if (strength <= 0) {
        if (self.player) { [self.player stopAtTime:0 error:nil]; self.player = nil; }
        return YES;
    }
    NSError* error = nil;
    if (!self.player) {
        CHHapticEventParameter* full = [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticIntensity value:1];
        CHHapticEvent* event = [[CHHapticEvent alloc] initWithEventType:CHHapticEventTypeHapticContinuous parameters:@[full] relativeTime:0 duration:GCHapticDurationInfinite];
        CHHapticPattern* pattern = [[CHHapticPattern alloc] initWithEvents:@[event] parameters:@[] error:&error];
        if (!error) [self.engine startAndReturnError:&error];
        if (!error) self.player = [self.engine createPlayerWithPattern:pattern error:&error];
        if (!error) [self.player startAtTime:0 error:&error];
        if (error) { self.player = nil; self.broken = YES; return NO; }
    }
    CHHapticDynamicParameter* now = [[CHHapticDynamicParameter alloc] initWithParameterID:CHHapticDynamicParameterIDHapticIntensityControl value:strength relativeTime:0];
    return [self.player sendParameters:@[now] atTime:0 error:&error];
}
@end

typedef struct { GCController* pad; SokolGamepadMotor* low; SokolGamepadMotor* high; bool motors; double until; char name[96]; sokolgamepad_state state; } sokolgamepad_slot;
static sokolgamepad_slot slots[SOKOLGAMEPAD_MAX];

static void let_go(sokolgamepad_slot* s)
{
    [s->low.engine stopWithCompletionHandler:nil]; [s->high.engine stopWithCompletionHandler:nil];
    s->pad = nil; s->low = nil; s->high = nil; s->motors = false; s->until = 0; s->name[0] = 0; memset(&s->state, 0, sizeof s->state);
}

static int kind_of(GCController* c)
{
    NSString* what = c.productCategory;
    if ([what containsString:@"DualShock"]) return SOKOLGAMEPAD_KIND_DUALSHOCK4;
    if ([what containsString:@"DualSense"]) return SOKOLGAMEPAD_KIND_DUALSENSE;
    if ([what containsString:@"Xbox"]) return SOKOLGAMEPAD_KIND_XBOX;
    if ([what containsString:@"Switch"] || [what containsString:@"Joy-Con"]) return SOKOLGAMEPAD_KIND_SWITCH;
    return SOKOLGAMEPAD_KIND_OTHER;
}

static void read_pad(sokolgamepad_slot* s)
{
    GCExtendedGamepad* g = s->pad.extendedGamepad; sokolgamepad_state* t = &s->state; uint32_t b = 0;
#define BIT(button, bit) do { if ((button).isPressed) b |= (bit); } while (0)
    BIT(g.buttonA, SOKOLGAMEPAD_SOUTH); BIT(g.buttonB, SOKOLGAMEPAD_EAST); BIT(g.buttonX, SOKOLGAMEPAD_WEST); BIT(g.buttonY, SOKOLGAMEPAD_NORTH);
    BIT(g.leftShoulder, SOKOLGAMEPAD_L1); BIT(g.rightShoulder, SOKOLGAMEPAD_R1);
    BIT(g.buttonOptions, SOKOLGAMEPAD_SELECT); BIT(g.buttonMenu, SOKOLGAMEPAD_START); BIT(g.buttonHome, SOKOLGAMEPAD_GUIDE);
    BIT(g.leftThumbstickButton, SOKOLGAMEPAD_L3); BIT(g.rightThumbstickButton, SOKOLGAMEPAD_R3);
    BIT(g.dpad.up, SOKOLGAMEPAD_UP); BIT(g.dpad.down, SOKOLGAMEPAD_DOWN); BIT(g.dpad.left, SOKOLGAMEPAD_LEFT); BIT(g.dpad.right, SOKOLGAMEPAD_RIGHT);
    BIT(s->pad.physicalInputProfile.buttons[GCInputDualShockTouchpadButton], SOKOLGAMEPAD_TOUCHPAD);
#undef BIT
    t->left_x = g.leftThumbstick.xAxis.value; t->left_y = g.leftThumbstick.yAxis.value; t->right_x = g.rightThumbstick.xAxis.value; t->right_y = g.rightThumbstick.yAxis.value;
    t->left_trigger = g.leftTrigger.value; t->right_trigger = g.rightTrigger.value;
    if (t->left_trigger >= 0.5f) b |= SOKOLGAMEPAD_L2;
    if (t->right_trigger >= 0.5f) b |= SOKOLGAMEPAD_R2;
    t->buttons = b;
    /* A controller that has not told yet answers 0 with the state unknown */
    GCDeviceBattery* battery = s->pad.battery;
    t->battery = battery && battery.batteryState != GCDeviceBatteryStateUnknown ? battery.batteryLevel : -1;
}

void sokolgamepad_init(void) { sokolgamepad_update(); }

void sokolgamepad_update(void)
{
    @autoreleasepool {
        NSArray<GCController*>* all = GCController.controllers;
        for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) if (slots[i].pad && ![all containsObject:slots[i].pad]) let_go(&slots[i]);
        for (GCController* c in all) {
            if (!c.extendedGamepad) continue; /* A remote */
            int at = -1;
            for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) if (slots[i].pad == c) at = i;
            for (int i = 0; at < 0 && i < SOKOLGAMEPAD_MAX; i++) if (!slots[i].pad) {
                at = i; slots[i].pad = c; c.playerIndex = (GCControllerPlayerIndex)i;
                strlcpy(slots[i].name, (c.vendorName ?: c.productCategory).UTF8String, sizeof slots[i].name);
                slots[i].state.connected = 1; slots[i].state.kind = kind_of(c); slots[i].state.can_rumble = c.haptics != nil;
            }
            if (at >= 0) read_pad(&slots[at]);
        }
        double now = NSProcessInfo.processInfo.systemUptime;
        for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) if (slots[i].until > 0 && now >= slots[i].until) { slots[i].until = 0; [slots[i].low set:0]; [slots[i].high set:0]; }
    }
}

bool sokolgamepad_get(int slot, sokolgamepad_state* state)
{
    if (slot < 0 || slot >= SOKOLGAMEPAD_MAX || !slots[slot].pad) { memset(state, 0, sizeof *state); return false; }
    *state = slots[slot].state; return true;
}

const char* sokolgamepad_name(int slot) { return slot < 0 || slot >= SOKOLGAMEPAD_MAX ? "" : slots[slot].name; }

bool sokolgamepad_rumble(int slot, float low, float high, int milliseconds)
{
    if (slot < 0 || slot >= SOKOLGAMEPAD_MAX || !slots[slot].state.can_rumble) return false;
    @autoreleasepool {
        sokolgamepad_slot* s = &slots[slot]; bool stop = milliseconds <= 0 || (low <= 0 && high <= 0);
        if (stop && !s->motors) return true;
        if (!s->motors) {
            NSSet<GCHapticsLocality>* has = s->pad.haptics.supportedLocalities; s->motors = true;
            if ([has containsObject:GCHapticsLocalityLeftHandle] && [has containsObject:GCHapticsLocalityRightHandle]) {
                s->low = [[SokolGamepadMotor alloc] initWith:s->pad locality:GCHapticsLocalityLeftHandle];
                s->high = [[SokolGamepadMotor alloc] initWith:s->pad locality:GCHapticsLocalityRightHandle];
            } else s->low = [[SokolGamepadMotor alloc] initWith:s->pad locality:GCHapticsLocalityDefault];
        }
        low = stop ? 0 : fminf(1, fmaxf(0, low)); high = stop ? 0 : fminf(1, fmaxf(0, high));
        BOOL good = s->high ? [s->low set:low] & [s->high set:high] : [s->low set:fmaxf(low, high)];
        s->until = stop ? 0 : NSProcessInfo.processInfo.systemUptime + milliseconds / 1000.0;
        return good;
    }
}

void sokolgamepad_shutdown(void) { for (int i = 0; i < SOKOLGAMEPAD_MAX; i++) if (slots[i].pad) let_go(&slots[i]); }
