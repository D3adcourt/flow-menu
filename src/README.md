# Flow

A Gorilla Tag mod menu (BepInEx 5). It has three menus:

- **Hand menu**: held in your menu hand in VR.
- **Deck OS**: a floating glass panel you use with a laser pointer.
- **PC menu**: a glass window on your desktop.

**Flow only works offline or in private lobbies.** When you join a public lobby, every mod turns off, the menus close and the soundboard stops.

## Controls

| | VR | PC |
|---|---|---|
| Hand menu | Shows in your menu hand. Press with the other hand's finger. | **W** shows it on screen. Click with the mouse. |
| Settings for a mod | Hold grip and press it | Right click |
| Favourite a mod | Hold trigger and press it | Middle click, or Shift + click |
| Deck OS | Point the laser and pull the trigger | **Q** opens it. Click with the mouse. |
| PC menu | - | **Tab**. Drag the bottom-right corner to resize it. |

## Networked menus

In a private room, everyone who also has Flow sees your hand menu and Deck OS where you're holding them.
This runs over Gorilla Tag's own Photon room, so your Cloudflare API isn't used:

- About 10 times a second, Flow sends where your menus are. The hand menu is sent relative to your hand, so it stays glued to it.
- When the page changes, Flow sends what the page shows.
- Each player's game rebuilds the menu from that. The code is in `Networking/MenuNet.cs`.
- Nothing is sent outside private rooms.

## Soundboard

The sound library comes from Flow's sound API, a Cloudflare Worker. Its source is in `Server/worker.js`.

- Library: https://flow-menu.com/catalog.json
- Each sound is downloaded once, then kept in `plugins/GTagMenu/cache`.
- To switch to another API, change `DefaultCatalogUrl` in `Settings/MenuSettings.cs`, or set `CatalogUrlV3` in the BepInEx config.
- In a private lobby, sounds play through your voice chat. Offline, only you hear them.
- **Your own sounds**: put mp3, ogg or wav files in `plugins/GTagMenu/Sounds` and they appear under **My sounds**.
- **Local entries**: `plugins/GTagMenu/catalog.json` adds extra entries and is the fallback when the API can't be reached. Each entry looks like this:
  ```json
  { "sounds": [ { "name": "Boing", "type": "Sound effects", "category": "Cartoon", "url": "https://..." } ] }
  ```
  `type` is one of: Songs, Memes, Sound effects, Sounds.

Only add audio you have the rights to use.

### Credits

- Music by Kevin MacLeod (incompetech.com), licensed under Creative Commons: By Attribution 4.0 (https://creativecommons.org/licenses/by/4.0/).
- Sound effects from the Google sound library (CC BY 4.0).

## Hand menu themes

The hand menu has 48 looks: Flow's own glass look, plus 47 recreations of community menu themes.
Pick one in **Settings > Themes** (or Hand Menu > Theme). Other Flow players see your hand menu in your theme.

Each theme is a small file in `Themes/Files/` describing every shape, text and button of that look.
See `Themes/README.md` to change one or make your own.

## Where things are

Start with `Plugin.cs` and `MenuController.cs`; every folder has a short README.

| Folder | What's in it |
|---|---|
| `Plugin.cs` | Where the mod starts (BepInEx loads this) |
| `MenuController.cs` | Opens, closes and updates the three menus every frame |
| `Mods/` | **The list of every category and button.** Add your own mods here |
| `Soundboard/` | The soundboard, plus `catalog.json`, the starter sound list |
| `Settings/` | Every option you can change (saved in the BepInEx config) |
| `Menus/HandMenu/` | The menu held in your hand, its keyboard, and theme picking |
| `Menus/DeckOS/` | The floating Deck OS panel and its laser pointer |
| `Menus/PcMenu/` | The PC window (Tab) |
| `Themes/` | Hand menu themes: the theme files and the code that draws them |
| `Networking/` | Shows your menus to other Flow players in private rooms |
| `Drawing/` | Building blocks for drawing menus in 3D: rounded panels, text, icons, player pictures |
| `GameHelpers/` | Small helpers for talking to Gorilla Tag (your rig, hands, lobby, disconnect) |
| `Server/` | The Cloudflare Worker behind the sound library |
| `DevTools/` | Tools for making themes. Not part of the menu, and they do nothing unless you ask them to |

## Adding a mod

Add a `Toggle` or `Button` to a sub-category in `Mods/MenuRegistry.cs`. Use `OnEnable`, `OnDisable` and `OnUpdate` for its behaviour, and `.Number`, `.Switch` or `.Choice` to give it settings. All three menus pick it up automatically.

## Build

1. Run `dotnet build -c Release`.
2. The build copies the DLL into `Gorilla Tag/BepInEx/plugins/GTagMenu`.
3. If your game is installed somewhere else, change `GamePath` in `GTagMenu.csproj`.

## License

Flow is open source under **The Flow License** (see `LICENSE.md`). You may read, use, modify
and share the code, as long as you **credit** Flow and The Flow Team, keep your version
**open source**, and release it under the **same licence**. The Flow name and branding are not
part of the licence. Full terms: https://flow-menu.com/terms
