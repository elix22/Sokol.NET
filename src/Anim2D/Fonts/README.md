# Anim2D's built-in fonts

Embedded in the runtime (resources `Anim2D.Fonts.<file>`) so text shows without a font file of its own:

| Name | File | Covers | Licence |
| --- | --- | --- | --- |
| `default` | Roboto-Regular.ttf | Latin, Greek, Cyrillic | Apache 2.0 (Roboto-LICENSE.txt) |
| `hebrew` | NotoSansHebrew-Regular.ttf | Hebrew | SIL Open Font License 1.1 (Noto-OFL.txt) |
| `arabic` | NotoSansArabic-Regular.ttf | Arabic (with its presentation forms) | SIL Open Font License 1.1 (Noto-OFL.txt) |

A text style that names no font, or a font the game has not loaded, uses `default`, then `hebrew`, then `arabic` for
letters the one before lacks. A game that ships these credits them on its licences screen.
