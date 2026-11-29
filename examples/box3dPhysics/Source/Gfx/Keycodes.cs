// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/keycodes.h: Box2D-style key / modifier / mouse aliases over sokol_app.
// All are int, so compare against (int)e.key_code / (int)e.mouse_button / (int)e.modifiers.

namespace Box3DSamples;

public static class Keycodes
{
    public const int KEY_A = (int)sapp_keycode.SAPP_KEYCODE_A;
    public const int KEY_B = (int)sapp_keycode.SAPP_KEYCODE_B;
    public const int KEY_D = (int)sapp_keycode.SAPP_KEYCODE_D;
    public const int KEY_F = (int)sapp_keycode.SAPP_KEYCODE_F;
    public const int KEY_G = (int)sapp_keycode.SAPP_KEYCODE_G;
    public const int KEY_K = (int)sapp_keycode.SAPP_KEYCODE_K;
    public const int KEY_L = (int)sapp_keycode.SAPP_KEYCODE_L;
    public const int KEY_M = (int)sapp_keycode.SAPP_KEYCODE_M;
    public const int KEY_O = (int)sapp_keycode.SAPP_KEYCODE_O;
    public const int KEY_P = (int)sapp_keycode.SAPP_KEYCODE_P;
    public const int KEY_Q = (int)sapp_keycode.SAPP_KEYCODE_Q;
    public const int KEY_R = (int)sapp_keycode.SAPP_KEYCODE_R;
    public const int KEY_S = (int)sapp_keycode.SAPP_KEYCODE_S;
    public const int KEY_T = (int)sapp_keycode.SAPP_KEYCODE_T;
    public const int KEY_V = (int)sapp_keycode.SAPP_KEYCODE_V;
    public const int KEY_W = (int)sapp_keycode.SAPP_KEYCODE_W;
    public const int KEY_SPACE = (int)sapp_keycode.SAPP_KEYCODE_SPACE;
    public const int KEY_COMMA = (int)sapp_keycode.SAPP_KEYCODE_COMMA;
    public const int KEY_PERIOD = (int)sapp_keycode.SAPP_KEYCODE_PERIOD;
    public const int KEY_ESCAPE = (int)sapp_keycode.SAPP_KEYCODE_ESCAPE;
    public const int KEY_TAB = (int)sapp_keycode.SAPP_KEYCODE_TAB;
    public const int KEY_LEFT_SHIFT = (int)sapp_keycode.SAPP_KEYCODE_LEFT_SHIFT;
    public const int KEY_RIGHT_SHIFT = (int)sapp_keycode.SAPP_KEYCODE_RIGHT_SHIFT;
    public const int KEY_LEFT_CONTROL = (int)sapp_keycode.SAPP_KEYCODE_LEFT_CONTROL;
    public const int KEY_RIGHT_CONTROL = (int)sapp_keycode.SAPP_KEYCODE_RIGHT_CONTROL;
    public const int KEY_LEFT_BRACKET = (int)sapp_keycode.SAPP_KEYCODE_LEFT_BRACKET;
    public const int KEY_RIGHT_BRACKET = (int)sapp_keycode.SAPP_KEYCODE_RIGHT_BRACKET;
    public const int KEY_PAUSE = (int)sapp_keycode.SAPP_KEYCODE_PAUSE;

    public const int MOD_SHIFT = SAPP_MODIFIER_SHIFT;
    public const int MOD_CTRL = SAPP_MODIFIER_CTRL;
    public const int MOD_ALT = SAPP_MODIFIER_ALT;

    public const int MOUSE_LEFT = (int)sapp_mousebutton.SAPP_MOUSEBUTTON_LEFT;
    public const int MOUSE_RIGHT = (int)sapp_mousebutton.SAPP_MOUSEBUTTON_RIGHT;
    public const int MOUSE_MIDDLE = (int)sapp_mousebutton.SAPP_MOUSEBUTTON_MIDDLE;
}
