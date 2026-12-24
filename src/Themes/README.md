# Themes

Looks for the hand menu. Flow's own glass look is built in; every other look is a theme file.

## Files

- `Files/<id>.json`: one theme each. `Files/order.txt` sets the order they appear in the menu.
- `ThemeFile.cs`: what's in a theme file (explained below).
- `ThemeJson.cs`: reads and writes theme files.
- `ThemeLibrary.cs`: finds theme files.
- `ThemeRenderer.cs`: draws the hand menu from a theme file and wires up its buttons.

Theme files are built into the mod. To try a change without rebuilding, put an edited copy in
`BepInEx/plugins/GTagMenu/Themes/` and it's used instead.

## What's in a theme file

```json
{
  "id": "destiny",
  "name": "Destiny",
  "keyColor": "2DE7E2FF",
  "keyBackColor": "282827FF",
  "parts": [
    { "role": "decor", "kind": "box", "x": -0.015, "y": -0.013, "w": 0.18, "h": 0.27, "radius": 0.006, "color": "FFFFFFFF" },
    { "role": "slot", "index": 0, "kind": "box", "x": -0.015, "y": 0.061, "w": 0.156, "h": 0.023, "color": "282827FF" },
    { "role": "slot", "index": 0, "kind": "text", "x": -0.015, "y": 0.061, "w": 0.15, "h": 0.019, "color": "FFFFFFFF", "text": "Button", "align": "center" }
  ]
}
```

- Sizes and positions are in metres from the middle of the menu (x right, y up).
- Parts are drawn in order, so later parts sit on top.
- Colours are hex: red, green, blue, see-through (`FF` = solid).
- `keyColor` / `keyBackColor`: the search keyboard's keys and board.

Each part has:

| Field | Meaning |
|---|---|
| `role` | What it's for. `decor` is just looks. `title`, `version` show text. `disconnect`, `prev`, `next`, `return`, `search`, `home` are buttons. `slot` is a button in the list (`index` 0 is the top one); `number`, `minus`, `plus` show instead of the slot for number settings |
| `kind` | `box` (rounded rectangle), `frame` (hollow rounded rectangle), `shape` (any outline), `text` or `icon` |
| `radius` | How rounded the corners are |
| `thickness` | How thick a frame is |
| `color2` | Optional: fades from `color` at the top to this at the bottom |
| `text`, `align`, `bold`, `italic`, `caps` | For text. Titles, versions, buttons and slots show Flow's own words instead |
| `icon` | For icons: `home`, `search`, `back`, `left`, `right`, `logout`, `close`, `plus`, `minus` |
| `shape` | For shapes: the outline, row by row (made by the theme tools) |

The list has as many buttons per page as the theme has slots. Anything Flow has that a theme has no
spot for (like Players) gets a small button just outside the menu, in the theme's colours.

## Making a theme

Copy a file in `Files/`, change `id` and `name`, add the id to `order.txt`, change colours or sizes, then build.
