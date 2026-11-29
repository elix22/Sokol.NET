// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/text.h / text.c (ResolveTextScreenPos is the header-inline helper).
//
// Text label storage, world space and screen space.
//
// The renderer doesn't rasterize text itself: labels accumulate in a fixed
// per-frame array, ResetTextArena clears the array at the start of each
// frame (called from ResetFrameArena), and the consumers drain the array
// after the scene renders. World entries are drawn by world_text (WorldTextSubmit,
// post-tone map pass), screen entries by the GUI shell, which passes their pixel
// position through as-is.

using System.Diagnostics;
using System.Text.Unicode;

namespace Box3DSamples;

// Whether an entry carries a world position to project or a screen pixel to use directly.
public enum TextSpace
{
    TEXT_SPACE_WORLD = 0,
    TEXT_SPACE_SCREEN = 1,
}

public unsafe struct TextEntry
{
    public TextSpace space;
    public b3Vec3 worldPos; // valid when space == TEXT_SPACE_WORLD
    public int screenX;     // framebuffer pixels, origin top-left, when space == TEXT_SPACE_SCREEN
    public int screenY;
    public Vec4 color;      // linear RGBA
    public byte* text;      // C: const char*. UTF-8, NUL-terminated, points into the per-frame text arena
}

public static unsafe partial class Text
{
    // Bare C enum names.
    public const TextSpace TEXT_SPACE_WORLD = TextSpace.TEXT_SPACE_WORLD;
    public const TextSpace TEXT_SPACE_SCREEN = TextSpace.TEXT_SPACE_SCREEN;

    // Per-frame array of label entries. Cap and per-entry text length are sized
    // for the highest-density label scene we expect (Box3D's body names + joint
    // types + contact IDs on a busy demo). Bump if a real scene saturates. The
    // text fits inline so an entry stays small and we don't need a second arena
    // for the strings.
    private const int TEXT_CAPACITY = 1024;
    private const int TEXT_BUFFER_SIZE = 64; // 63 chars + NUL

    private struct TextSlot
    {
        public TextSpace space;
        public b3Vec3 worldPos;
        public int screenX;
        public int screenY;
        public Vec4 color;
        public fixed byte text[TEXT_BUFFER_SIZE];
    }

    // C: static arrays. Native memory so the entry text pointers stay valid
    // (the GC never moves them) for the life of the program.
    private static readonly TextSlot* s_slots = (TextSlot*)NativeMemory.AllocZeroed((nuint)TEXT_CAPACITY, (nuint)sizeof(TextSlot));
    private static readonly TextEntry* s_entries = (TextEntry*)NativeMemory.AllocZeroed((nuint)TEXT_CAPACITY, (nuint)sizeof(TextEntry));
    private static int s_count;

    // Wipe the per-frame text array. Called from ResetFrameArena.
    public static void ResetTextArena()
    {
        s_count = 0;
    }

    // Claim a slot and copy the text in, truncating at the cap boundary. Returns
    // the slot or null on overflow. Caller fills the space-specific fields.
    private static TextSlot* AppendSlot(Vec4 color, string? text)
    {
        if (text == null)
            return null;
        if (s_count >= TEXT_CAPACITY)
            return null;

        TextSlot* slot = &s_slots[s_count];
        slot->color = color;
        // C: strncpy + explicit NUL at the cap boundary. Here: UTF-16 -> UTF-8
        // into the inline buffer, at most TEXT_BUFFER_SIZE - 1 bytes. A string
        // longer than the cap is cut on a whole character (C cuts on a byte),
        // identical for the ASCII the samples emit. No managed allocation.
        var dst = new Span<byte>(slot->text, TEXT_BUFFER_SIZE - 1);
        Utf8.FromUtf16(text, dst, out _, out int written, replaceInvalidSequences: true, isFinalBlock: true);
        slot->text[written] = 0;
        return slot;
    }

    private static void PublishSlot(TextSlot* slot)
    {
        s_entries[s_count].space = slot->space;
        s_entries[s_count].worldPos = slot->worldPos;
        s_entries[s_count].screenX = slot->screenX;
        s_entries[s_count].screenY = slot->screenY;
        s_entries[s_count].color = slot->color;
        s_entries[s_count].text = slot->text;
        s_count += 1;
    }

    // Submit a string at a world-space position. Copied into the per-frame arena (63 chars + NUL cap).
    // Color is linear RGBA. Drops on overflow.
    public static void DrawString(b3Vec3 worldPos, Vec4 color, string text)
    {
        TextSlot* slot = AppendSlot(color, text);
        if (slot == null)
            return;
        slot->space = TEXT_SPACE_WORLD;
        slot->worldPos = worldPos;
        slot->screenX = 0;
        slot->screenY = 0;
        PublishSlot(slot);
    }

    // Submit a string at a screen-pixel position (origin top-left, Y down, framebuffer pixels).
    // Same copy/truncation/overflow rules as DrawString.
    public static void DrawScreenString(int x, int y, Vec4 color, string text)
    {
        TextSlot* slot = AppendSlot(color, text);
        if (slot == null)
            return;
        slot->space = TEXT_SPACE_SCREEN;
        slot->worldPos = b3Vec3_zero;
        slot->screenX = x;
        slot->screenY = y;
        PublishSlot(slot);
    }

    // C: printf-style (x, y, color, fmt, ...) formatted into a TEXT_BUFFER_SIZE buffer.
    // Callers format with C# interpolation / CFormat, the truncation happens in AppendSlot.
    public static void DrawScreenStringFormat(int x, int y, Vec4 color, string text)
    {
        if (text == null)
            return;
        DrawScreenString(x, y, color, text);
    }

    // Iteration surface. Pointers/strings are valid until the next ResetTextArena
    // (called by ResetFrameArena each frame). Caller is expected to honor 0 <= i < count.
    public static int GetTextCount()
    {
        return s_count;
    }

    public static TextEntry* GetTextAt(int i)
    {
        Debug.Assert(i >= 0 && i < s_count);
        return &s_entries[i];
    }

    // Header-inline in C, ported as-is. C leaves the outputs untouched on false; C# `out` assigns them.
    public static bool ResolveTextScreenPos(in TextEntry e, Mat4 view, Mat4 proj, int viewportW, int viewportH,
        out float outScreenX, out float outScreenY)
    {
        if (e.space == TEXT_SPACE_SCREEN)
        {
            outScreenX = (float)e.screenX;
            outScreenY = (float)e.screenY;
            return true;
        }
        return ProjectWorldToScreen(view, proj, viewportW, viewportH, e.worldPos, out outScreenX, out outScreenY);
    }
}
