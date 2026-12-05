---
name: sokol-game-gui
description: MANDATORY for every GUI in every game or app built on Sokol.NET (menus, cards, dialogs, settings, result and pause screens, level cards, lists, buttons, tabs, dropdowns, check boxes, sliders, scroll bars) - build it with Sokol.GUI widgets and draw its look IN CODE with a game theme (a Theme subclass plus custom-drawn widget subclasses). Never widget images, never ImGui, never sprite quads under see-through widgets. Use whenever a game's UI is created, restyled or "themed".
---

# Game GUIs are Sokol.GUI, drawn in code (⛔ mandatory, owner 2026-12-05)

The owner: *"This GUI can be created entirely via Sokol.GUI - why did you request Gemini images for it?"* followed by
*"write a skill that mandates using Sokol.GUI for every future GUI for every future game"*.

## The rule

- **Every GUI in every game is Sokol.GUI** (`src/GUI`): its widgets, layout, input (touch, mouse, keys, focus), scroll
  views and right-to-left flow.
- **Its look is drawn in code by Sokol.GUI**, through a theme and widget subclasses: gradients, rounded corners,
  outlines, shines, pressed and hovered states. Crisp at every size and screen density, no textures, changed in one line.
- ⛔ **Never images for widget chrome**: buttons, tabs, fields, dropdowns, check boxes, sliders, scroll bars, card and
  panel backgrounds. Do not ask the owner for Gemini or other images of them, and do not paint pictures under
  see-through widgets (sprite / Anim2D quads walked over the widget tree): that was built once and thrown away.
- ⛔ **Never ImGui** (`ig*`) in a game, and no GUI framework of a game's own.
- Images are fine for **illustrations**, not widgets: the logo, characters, a title ribbon ornament, a picture or icon
  shown on or beside a button (from an icon sheet), backgrounds of a screen.

## How

1. **A theme**: `sealed class <Game>Theme : DarkTheme` (or `LightTheme`) overriding the colours the plain widgets use
   (`ButtonGradientTop/Bottom`, `ButtonHoverTop/Bottom`, `BorderLight`, `BorderDark`, `InputCornerRadius`,
   `ScrollBarTrack`, `ScrollBarThumb`, `TextColor`, ...). Apply it once, before building any widget:
   `ThemeManager.Apply(new <Game>Theme());`.
2. **A look of its own**: subclass the widget and override `Draw(Renderer renderer)`, keeping its behaviour (states
   `IsPressed`, `IsHovered`, `Enabled`, `IsChecked`; `ResolvedFlowDirection` for right to left; `Bounds` for the size).
   The renderer draws in the widget's own space (0, 0 at its top-left):
   `FillRoundedRect(Rect, CornerRadius, UIColor)` (a `CornerRadius(tl, tr, br, bl)` per corner: a tab rounds only its
   top), `LinearGradient(x0, y0, x1, y1, from, to)` + `FillRoundedRectWithPaint`, `BoxGradient` (soft insets),
   `StrokeRoundedRect`, `FillCircle`, `DrawLine`, `SetFont` / `SetFontSize` / `SetTextAlign` / `DrawText`.
   A glossy "candy" button, for example:
   ```csharp
   public sealed class CandyButton : Button
   {
       public UIColor Light, Body, Lip, Outline;   // its colours
       public override void Draw(Renderer r)
       {
           if (!Visible) return;
           float w = Bounds.Width, h = Bounds.Height, rad = h * 0.5f, lip = MathF.Max(3f, h * 0.09f);
           float sink = IsPressed ? lip * 0.7f : 0f;
           r.FillRoundedRect(new Rect(0, 0, w, h), new CornerRadius(rad), Outline);           // outline
           r.FillRoundedRect(new Rect(2, 2, w - 4, h - 4), new CornerRadius(rad - 2), Lip);   // the lip under the body
           var body = new Rect(2, 2 + sink, w - 4, h - 4 - lip);                               // pressed: it sinks
           r.FillRoundedRectWithPaint(body, new CornerRadius(rad - 2),
               r.LinearGradient(0, body.Y, 0, body.Bottom, IsPressed ? Body : Light, IsPressed ? Lip : Body));
           var shine = new Rect(body.X + rad * 0.55f, body.Y + body.Height * 0.08f, body.Width - rad * 1.1f, body.Height * 0.36f);
           r.FillRoundedRectWithPaint(shine, new CornerRadius(shine.Height * 0.5f),
               r.LinearGradient(0, shine.Y, 0, shine.Bottom, UIColor.White.WithAlpha(0.55f), UIColor.White.WithAlpha(0.06f)));
           r.SetFontSize(FontSize > 0 ? FontSize : ThemeManager.Current.FontSize);
           r.SetTextAlign(TextHAlign.Center);
           r.DrawText(w * 0.5f, body.Y + body.Height * 0.5f, Text, ForeColor ?? UIColor.White);
       }
   }
   ```
   The same way: a tab (top corners only, a lit colour for the open one), a check box (a recessed box, or a candy
   with a drawn tick), a slider. Plain widgets that are hard to subclass (the dropdown's list) take the theme's colours.
3. **Words**: from the game's language table (every language, right to left included); dark words on light colours,
   white words with a soft dark edge on dark ones.
4. **Fits a phone** (root `CLAUDE.md` §5): cards at most ~340 px wide, anything that can grow inside a `ScrollView`
   (give it `BackgroundColor = clear` when its frame should not show), the main action pinned outside the scroll.
5. **Look at it**: the game's own pictures of every card and state on the Mac first (the owner sees them there), then
   on a phone, before "done".

## Checklist before saying "done"

- [ ] No image asked for or loaded for any button, tab, field, check box, slider, scroll bar or panel.
- [ ] No `ig*` call, no quads painted under the GUI.
- [ ] One theme class + widget subclasses hold the whole look; changing a colour is one line.
- [ ] Every card fits a ~360 px wide phone, scrolls where it can grow, works right to left.
- [ ] Pictures of every card looked at on the Mac, then on a phone.
