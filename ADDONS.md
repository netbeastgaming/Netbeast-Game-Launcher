# Make an add-on for Netbeast

An add-on is a folder with a file called `addon.json`. It can add:

- **a store**, with its own games, button and color
- **items in a game's right-click menu** (under Manage)
- **something to run** when a game starts or ends

Two complete examples are in [`examples`](examples). To share an add-on, zip its folder. People add it in **Settings → Plugins → Add-ons → Add from a file**.

While you're making one, put the folder in Netbeast's `addons` folder (**Open the folder** on that same page) and open Settings again to see it.

## addon.json

```json
{
  "name": "My store",
  "version": "1.0",
  "author": "You",
  "description": "What it does, in a sentence.",
  "website": "https://example.com",

  "store": { "name": "My Store", "color": "#3A7BD5", "run": "list.py" },

  "menu": [
    { "text": "Search the wiki", "open": "https://example.com/?q={name}" },
    { "text": "Open my tool", "run": "tool.exe", "args": "\"{folder}\"", "stores": ["Steam", "GOG"] }
  ],

  "events": { "started": "started.ps1", "ended": "ended.ps1" }
}
```

Only `name` is always needed, plus at least one of `store`, `menu` and `events`. Files have to be inside the add-on's own folder. They can be `.exe`, `.ps1`, `.py`, `.bat` or `.sh`.

## A store

Give the games as a fixed list (`"games": [ ... ]`), or a program that prints them (`"run"`). Netbeast calls it with the word `games`, each time it looks for games. It has 30 seconds, and should print JSON like this and nothing else:

```json
{ "games": [
  {
    "id": "space-1",
    "name": "Space Game",
    "folder": "D:\\Games\\Space",
    "exe": "Space.exe",
    "args": "-windowed",
    "size": 12000000000,
    "cover": "https://example.com/space.jpg"
  },
  { "id": "cards", "name": "Card Game", "link": "mystore://play/cards", "installed": false }
] }
```

| Field | What it is |
|---|---|
| `name` | Needed. |
| `id` | Never change it: playtime, notes and favorites belong to it. |
| `exe` | The program that starts the game: a full path, or inside `folder`. Skipped when it isn't there. |
| `link` | Instead of `exe`: a web or launcher link. |
| `folder` | Where the game is. Needed for playtime with a `link`. |
| `args`, `size` | Start options, and the size in bytes. |
| `cover` | An `https` address, or a picture in your add-on's folder. Tall (2:3) looks best. Without it, Netbeast looks for one. |
| `installed` | `false` for a game you own but haven't installed. |

A new store shows up after Netbeast is restarted.

## Menu items and events

`{name}`, `{store}`, `{id}` and `{folder}` are filled in for the game. `stores` shows the item only for games from those stores.

Programs started from the menu or by an event also get `GAME_NAME`, `GAME_STORE`, `GAME_ID`, `GAME_FOLDER` and `NETBEAST_VERSION` as environment variables.

## Good to know

- An add-on is off until the person turns it on, and they're told what it does first.
- When one of its files changes, it's turned off and has to be turned on again. Keep anything your program writes in a folder called `data`, which doesn't count.
- Something wrong? `addons.log` in Netbeast's data folder says what.
