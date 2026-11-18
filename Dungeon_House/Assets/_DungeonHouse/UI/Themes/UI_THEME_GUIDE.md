# UI theme naming guide

A theme is a folder in `Assets/_DungeonHouse/UI/Themes/<ThemeName>/` (no spaces in the name).
Put images in it named exactly like the parts below, then open **Tools > Demon Incursion > UI Themes > Theme Builder** and press **Build**.
Any part you leave out keeps the normal look, so a theme can be just `window.png` and `button.png`.

## Files
- **Images:** `.png` (best: has transparency), also `.psd`, `.tga`, `.jpg` (no transparency).
- **Font:** `font.ttf`, `font.otf`, or a TextCore Font Asset named `font.asset`.
- **Names:** lower case, words joined with `_` (`button_hover.png`). Dashes and spaces are accepted and read as `_`.
- **Size:** the sizes below are what the UI draws at 1920x1080. Bigger art is fine (e.g. 2x); set *Slice Scale* to 0.5 on the theme for 2x art.
- **9-slice:** frames stretch without blurring their corners. The builder sets the slice border to the *Slice* value below the first time; change it in the Sprite Editor (keep the corners outside the magenta guides of the templates) and rebuild.
- Builder sets the import settings itself (Sprite, no mipmaps, clamp).

## Windows

| File name | Recommended size | Slice | What it is |
|---|---|---|---|
| `window.png` | 256 x 256 | 24 px | Background of the inventory, stash and loot windows |
| `toolbar.png` | 512 x 44 | 12 px | Title bar strip at the top of each window (title, weight, buttons) |
| `section.png` | 256 x 128 | 12 px | Inner panels: the health/stamina box and the container's side panel |
| `popup.png` | 420 x 200 | 24 px | The "how many?" quantity box |
| `tooltip.png` | 320 x 160 | 12 px | Item tooltip |
| `menu.png` | 200 x 240 | 12 px | Right-click menu background |
| `container_icon.png` | 230 x 170 | 12 px | Frame behind the container's picture in loot windows |

## Buttons

| File name | Recommended size | Slice | What it is |
|---|---|---|---|
| `button.png` | 128 x 32 | 8 px | Window buttons (Sort, Take All, Close, +, -...) |
| `button_hover.png` | 128 x 32 | 8 px | Button under the mouse (optional) |
| `button_pressed.png` | 128 x 32 | 8 px | Button while clicked (optional) |
| `close_button.png` | 32 x 32 | none | The X button. An icon: the X text is hidden when this is set |
| `menu_item.png` | 200 x 34 | 6 px | One row of the right-click menu |
| `menu_item_hover.png` | 200 x 34 | 6 px | Menu row under the mouse (optional) |

## Grid

| File name | Recommended size | Slice | What it is |
|---|---|---|---|
| `cell.png` | 64 x 64 | 4 px | One empty grid square |
| `item.png` | 64 x 64 | 6 px | Background behind an item (stretched to the item's size) and the drag ghost |
| `item_hover.png` | 64 x 64 | 6 px | Item under the mouse (optional) |
| `item_selected.png` | 64 x 64 | 6 px | Selected item (optional) |
| `item_hidden.png` | 64 x 64 | 6 px | Cover of an item that hasn't been searched yet (loot reveal) |
| `equip_slot.png` | 96 x 96 | 8 px | Equipment slot (weapons, armor, quick slots) |
| `equip_slot_hover.png` | 96 x 96 | 8 px | Equipment slot under the mouse (optional) |
| `pouch.png` | 128 x 128 | 12 px | Frame around the secure pouch |
| `equip_key.png` | 24 x 24 | 4 px | Small badge with the quick-slot key (3, 4, 5) |

## Bars

| File name | Recommended size | Slice | What it is |
|---|---|---|---|
| `bar_track.png` | 256 x 18 | 6 px | Empty part of the health and stamina bars |
| `bar_health.png` | 256 x 18 | 6 px | Health bar fill |
| `bar_stamina.png` | 256 x 18 | 6 px | Stamina bar fill |
| `scroll_track.png` | 12 x 128 | 6 px | Scroll bar track (vertical) |
| `scroll_handle.png` | 12 x 64 | 6 px | Scroll bar handle (vertical) |

## HUD

| File name | Recommended size | Slice | What it is |
|---|---|---|---|
| `hud_panel.png` | 320 x 160 | 12 px | Raid HUD exits list panel |
| `hud_bar_track.png` | 420 x 12 | 6 px | Extraction progress bar (empty) |
| `hud_bar_fill.png` | 420 x 12 | 6 px | Extraction progress bar (fill) |
| `hud_result.png` | 1920 x 1080 | none | Full-screen backdrop behind EXTRACTED / KIA |
| `ammo_panel.png` | 256 x 64 | 12 px | Dark panels of the ammo HUD (bullet strip, reload banner) |
| `ammo_bullet.png` | 40 x 10 | none | One loaded round in the bullet strip |
| `ammo_bullet_spent.png` | 40 x 10 | none | One spent round in the bullet strip |

## Text

| File name | Recommended size | Slice | What it is |
|---|---|---|---|
| `font.ttf / .otf / .asset` | - | - | Font for all UI text (.ttf, .otf or a TextCore Font Asset) |

## Colors

Colors aren't files: select the theme asset (`<ThemeName>.asset` in the folder), tick *Override* on a color, pick it, press **Rebuild**.

| Color | Used for |
|---|---|
| text | Main text |
| text_dim | Labels and secondary text |
| accent | Highlights: hover/selection outline, pressed button, key badges, ammo |
| health | Health bar and over-weight text |
| stamina | Stamina bar |
| ok | Valid drop highlight |
| bad | Invalid drop highlight, warnings |
| panel | Window color (when there's no window image) |
| section | Inner panels color |
| cell | Grid square color |
| item | Item background color |
| lines | Window and popup outlines |
| button | Button color |
| button_hover | Button color under the mouse |
| scroll_track | Scroll bar track |
| scroll_handle | Scroll bar handle |

## Switching themes
- **Tools > Demon Incursion > UI Themes > Add Theme Manager to Scene**, pick the start theme on it, save the scene (put it in the Hub scene; it carries over to raids).
- In game: GC2 instruction **Demon Incursion > UI > Set UI Theme** (a theme, Next, or Default). The choice is remembered.
- Old uGUI windows: add **UI Theme Image (uGUI)** to an Image and type the part name (e.g. `button`); hover/pressed use `<part>_hover` / `<part>_pressed`.
