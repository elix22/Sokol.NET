package com.sokol.gamepad;

import android.app.Activity;
import android.content.Context;
import android.hardware.BatteryState;
import android.hardware.input.InputManager;
import android.os.Build;
import android.os.CombinedVibration;
import android.os.SystemClock;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.os.VibratorManager;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.Window;

import java.lang.reflect.InvocationHandler;
import java.lang.reflect.InvocationTargetException;
import java.lang.reflect.Method;
import java.lang.reflect.Proxy;

/**
 * Game controllers through InputDevice. Their events reach the window after the native side left them alone; they are taken
 * at the window's callback, on the UI thread. The native side reads the last values once a frame from its own.
 */
public final class SokolGamepad {
    private static final int MAX = 4;
    /** The numbers of sokolgamepad_state, in its order. */
    private static final int CONNECTED = 0, KIND = 1, BUTTONS = 2, CAN_RUMBLE = 3, LX = 4, LY = 5, RX = 6, RY = 7, LT = 8, RT = 9, BATTERY = 10, COUNT = 11;
    private static final int SOUTH = 1, EAST = 1 << 1, WEST = 1 << 2, NORTH = 1 << 3, L1 = 1 << 4, R1 = 1 << 5, L2 = 1 << 6, R2 = 1 << 7, SELECT = 1 << 8,
        START = 1 << 9, L3 = 1 << 10, R3 = 1 << 11, UP = 1 << 12, DOWN = 1 << 13, LEFT = 1 << 14, RIGHT = 1 << 15, GUIDE = 1 << 16, TOUCHPAD = 1 << 17;

    private static final class Pad {
        int id, keys;
        String name;
        InputDevice device;
        boolean leftAnalog, rightAnalog;
        int leftAxis, rightAxis;
        float hatX, hatY;
        final float[] state = new float[COUNT];

        void rest() { keys = 0; hatX = hatY = 0; for (int i = LX; i <= RT; i++) state[i] = 0; }
    }

    private static final Pad[] pads = new Pad[MAX];
    private static Activity activity;
    private static Window.Callback before;
    private static InputManager.InputDeviceListener listener;
    private static long batteryAt;

    private static InputManager manager() { return (InputManager) activity.getSystemService(Context.INPUT_SERVICE); }

    public static void init(final Activity a) {
        a.runOnUiThread(new Runnable() { @Override public void run() { start(a); } });
    }

    private static void start(Activity a) {
        if (activity == a) return;
        stop();
        synchronized (pads) { activity = a; batteryAt = 0; }
        final Window.Callback under = a.getWindow().getCallback();
        before = under;
        // A proxy hands on every call of the interface, also those that later versions of Android add
        a.getWindow().setCallback((Window.Callback) Proxy.newProxyInstance(SokolGamepad.class.getClassLoader(), new Class<?>[] { Window.Callback.class }, new InvocationHandler() {
            @Override public Object invoke(Object proxy, Method method, Object[] args) throws Throwable {
                String name = method.getName();
                if (name.equals("dispatchKeyEvent") && key((KeyEvent) args[0])) return true;
                if (name.equals("dispatchGenericMotionEvent") && motion((MotionEvent) args[0])) return true;
                // What is let go while another window has the focus is never told
                if (name.equals("onWindowFocusChanged") && !(Boolean) args[0]) synchronized (pads) { for (Pad p : pads) if (p != null) p.rest(); }
                try { return method.invoke(under, args); } catch (InvocationTargetException e) { throw e.getCause(); }
            }
        }));
        listener = new InputManager.InputDeviceListener() {
            @Override public void onInputDeviceAdded(int id) { add(id); }
            @Override public void onInputDeviceRemoved(int id) { remove(id); }
            @Override public void onInputDeviceChanged(int id) { InputDevice d = InputDevice.getDevice(id); if (d == null || !isPad(d)) remove(id); else if (find(id) == null) add(id); }
        };
        manager().registerInputDeviceListener(listener, null);
        for (int id : InputDevice.getDeviceIds()) add(id);
    }

    private static void stop() {
        if (activity == null) return;
        manager().unregisterInputDeviceListener(listener);
        activity.getWindow().setCallback(before);
        synchronized (pads) { for (int i = 0; i < MAX; i++) pads[i] = null; activity = null; }
    }

    public static void shutdown() {
        final Activity a = activity;
        if (a != null) a.runOnUiThread(new Runnable() { @Override public void run() { if (activity == a) stop(); } });
    }

    /** A stick is asked for too: some phones' fingerprint readers call themselves gamepads. */
    private static boolean isPad(InputDevice d) {
        int s = d.getSources();
        return !d.isVirtual() && (s & InputDevice.SOURCE_GAMEPAD) == InputDevice.SOURCE_GAMEPAD && (s & InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK
            && has(d, MotionEvent.AXIS_X) && has(d, MotionEvent.AXIS_Y);
    }

    private static boolean has(InputDevice d, int axis) { return d.getMotionRange(axis, InputDevice.SOURCE_JOYSTICK) != null; }

    private static int kind(InputDevice d) {
        int product = d.getProductId();
        switch (d.getVendorId()) {
            case 0x054C:
                if (product == 0x05C4 || product == 0x09CC || product == 0x0BA0) return 1;
                return product == 0x0CE6 || product == 0x0DF2 ? 2 : 0;
            case 0x045E: return 3;
            case 0x057E: return 4;
            default: return 0;
        }
    }

    private static Pad find(int id) { for (Pad p : pads) if (p != null && p.id == id) return p; return null; }

    private static void add(int id) {
        InputDevice d = InputDevice.getDevice(id);
        if (d == null || !isPad(d)) return;
        synchronized (pads) {
            if (find(id) != null) return;
            for (int i = 0; i < MAX; i++) if (pads[i] == null) {
                Pad p = new Pad();
                p.id = id; p.device = d; p.name = d.getName().replaceFirst(" (Touchpad|Motion Sensors)$", ""); // Android joins the parts of a controller and may take the name of one
                p.leftAxis = has(d, MotionEvent.AXIS_LTRIGGER) ? MotionEvent.AXIS_LTRIGGER : MotionEvent.AXIS_BRAKE;
                p.rightAxis = has(d, MotionEvent.AXIS_RTRIGGER) ? MotionEvent.AXIS_RTRIGGER : MotionEvent.AXIS_GAS;
                p.leftAnalog = has(d, p.leftAxis); p.rightAnalog = has(d, p.rightAxis);
                p.state[CONNECTED] = 1; p.state[KIND] = kind(d); p.state[BATTERY] = -1; p.state[CAN_RUMBLE] = canRumble(d) ? 1 : 0;
                pads[i] = p; batteryAt = 0;
                return;
            }
        }
    }

    private static void remove(int id) { synchronized (pads) { for (int i = 0; i < MAX; i++) if (pads[i] != null && pads[i].id == id) pads[i] = null; } }

    private static int bit(int code) {
        switch (code) {
            case KeyEvent.KEYCODE_BUTTON_A: return SOUTH;
            case KeyEvent.KEYCODE_BUTTON_B: return EAST;
            case KeyEvent.KEYCODE_BUTTON_X: return WEST;
            case KeyEvent.KEYCODE_BUTTON_Y: return NORTH;
            case KeyEvent.KEYCODE_BUTTON_L1: return L1;
            case KeyEvent.KEYCODE_BUTTON_R1: return R1;
            case KeyEvent.KEYCODE_BUTTON_L2: return L2;
            case KeyEvent.KEYCODE_BUTTON_R2: return R2;
            case KeyEvent.KEYCODE_BUTTON_SELECT: return SELECT;
            case KeyEvent.KEYCODE_BUTTON_START: return START;
            case KeyEvent.KEYCODE_BUTTON_THUMBL: return L3;
            case KeyEvent.KEYCODE_BUTTON_THUMBR: return R3;
            case KeyEvent.KEYCODE_BUTTON_MODE: return GUIDE;
            case KeyEvent.KEYCODE_BUTTON_1: return TOUCHPAD; // Only from PlayStation controllers
            case KeyEvent.KEYCODE_DPAD_UP: return UP;
            case KeyEvent.KEYCODE_DPAD_DOWN: return DOWN;
            case KeyEvent.KEYCODE_DPAD_LEFT: return LEFT;
            case KeyEvent.KEYCODE_DPAD_RIGHT: return RIGHT;
            default: return 0;
        }
    }

    /** Taken events are not handled again by the system, which would make "back" of the button B. */
    private static boolean key(KeyEvent e) {
        int bit = bit(e.getKeyCode());
        if (bit == 0) return false;
        synchronized (pads) {
            Pad p = find(e.getDeviceId());
            if (p == null || (bit == TOUCHPAD && p.state[KIND] != 1 && p.state[KIND] != 2)) return false;
            if (e.getAction() == KeyEvent.ACTION_DOWN) p.keys |= bit; else if (e.getAction() == KeyEvent.ACTION_UP) p.keys &= ~bit;
            return true;
        }
    }

    private static boolean motion(MotionEvent e) {
        if ((e.getSource() & InputDevice.SOURCE_JOYSTICK) != InputDevice.SOURCE_JOYSTICK || e.getActionMasked() != MotionEvent.ACTION_MOVE) return false;
        synchronized (pads) {
            Pad p = find(e.getDeviceId());
            if (p == null) return false;
            float[] s = p.state;
            s[LX] = e.getAxisValue(MotionEvent.AXIS_X); s[LY] = -e.getAxisValue(MotionEvent.AXIS_Y);
            s[RX] = e.getAxisValue(MotionEvent.AXIS_Z); s[RY] = -e.getAxisValue(MotionEvent.AXIS_RZ);
            if (p.leftAnalog) s[LT] = e.getAxisValue(p.leftAxis);
            if (p.rightAnalog) s[RT] = e.getAxisValue(p.rightAxis);
            p.hatX = e.getAxisValue(MotionEvent.AXIS_HAT_X); p.hatY = e.getAxisValue(MotionEvent.AXIS_HAT_Y);
            return true;
        }
    }

    /** Called by the native side once a frame: the numbers of all places, one after the other. */
    public static void read(float[] all) {
        synchronized (pads) {
            long now = SystemClock.uptimeMillis();
            boolean battery = now >= batteryAt;
            if (battery) batteryAt = now + 10000;
            for (int i = 0; i < MAX; i++) {
                Pad p = pads[i];
                if (p == null) { for (int k = 0; k < COUNT; k++) all[i * COUNT + k] = 0; continue; }
                float[] s = p.state;
                if (!p.leftAnalog) s[LT] = (p.keys & L2) != 0 ? 1 : 0;
                if (!p.rightAnalog) s[RT] = (p.keys & R2) != 0 ? 1 : 0;
                int b = p.keys & ~(L2 | R2);
                if (s[LT] >= 0.5f) b |= L2;
                if (s[RT] >= 0.5f) b |= R2;
                if (p.hatX < -0.5f) b |= LEFT; else if (p.hatX > 0.5f) b |= RIGHT;
                if (p.hatY < -0.5f) b |= UP; else if (p.hatY > 0.5f) b |= DOWN;
                s[BUTTONS] = b;
                if (battery && Build.VERSION.SDK_INT >= 31) s[BATTERY] = Api31.battery(p.device);
                System.arraycopy(s, 0, all, i * COUNT, COUNT);
            }
        }
    }

    public static String name(int slot) { synchronized (pads) { return pads[slot] == null ? "" : pads[slot].name; } }

    private static boolean canRumble(InputDevice d) { return Build.VERSION.SDK_INT >= 31 ? Api31.motors(d) > 0 : d.getVibrator().hasVibrator(); }

    private static int amplitude(float v) { return Math.max(1, Math.min(255, Math.round(v * 255))); }

    @SuppressWarnings("deprecation")
    public static boolean rumble(int slot, float low, float high, int ms) {
        InputDevice d;
        synchronized (pads) { if (pads[slot] == null) return false; d = pads[slot].device; }
        try {
            if (Build.VERSION.SDK_INT >= 31) { Api31.rumble(d, low, high, ms); return true; }
            Vibrator v = d.getVibrator();
            float strong = Math.max(low, high);
            if (ms <= 0 || strong <= 0) v.cancel();
            else if (Build.VERSION.SDK_INT >= 26) v.vibrate(VibrationEffect.createOneShot(ms, amplitude(strong)));
            else v.vibrate(ms);
            return true;
        } catch (RuntimeException e) { return false; } // The controller went away meanwhile
    }

    /** A class of its own, so that older devices never load what they don't have. */
    private static final class Api31 {
        static int motors(InputDevice d) { return d.getVibratorManager().getVibratorIds().length; }

        static float battery(InputDevice d) {
            try { BatteryState b = d.getBatteryState(); float n = b.getCapacity(); return b.isPresent() && n >= 0 && n <= 1 ? n : -1; } catch (RuntimeException e) { return -1; }
        }

        static void rumble(InputDevice d, float low, float high, int ms) {
            VibratorManager m = d.getVibratorManager();
            int[] ids = m.getVibratorIds();
            if (ids.length == 0) return;
            if (ms <= 0 || (low <= 0 && high <= 0)) { m.cancel(); return; }
            if (ids.length == 1) { m.vibrate(CombinedVibration.createParallel(VibrationEffect.createOneShot(ms, amplitude(Math.max(low, high))))); return; }
            CombinedVibration.ParallelCombination both = CombinedVibration.startParallel(); // The heavy motor is the first
            if (low > 0) both.addVibrator(ids[0], VibrationEffect.createOneShot(ms, amplitude(low)));
            if (high > 0) both.addVibrator(ids[1], VibrationEffect.createOneShot(ms, amplitude(high)));
            m.vibrate(both.combine());
        }
    }

    private SokolGamepad() { }
}
