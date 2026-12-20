# Loadout

A lightweight game launcher for Windows. One exe of about 100 KB, nothing to install.

- Brings together the Steam, Xbox, Epic, GOG, Ubisoft, EA and Riot games installed on your PC.
- Also lists Steam games you haven't installed (family sharing included), with a button to install them.
- A page for each game: description, reviews, screenshots, playtime.
- Categories, favorites, search, and a "Resume" row (*Reprendre*) with the last games you played.

The interface is currently in French only.

## Install

Download `Loadout.exe` from the **Releases** page and put it in its own folder, somewhere you can write to (not `Program Files`).

The exe isn't signed, so Windows may show a warning the first time you run it.

## Use

| Action | How |
| --- | --- |
| Find a game | Type its name |
| Open a game's page, then launch it | Enter, then Enter |
| Go back, clear the search, close | Esc |
| Look for new games | F5 |
| Change a category or picture, remove a game | Right-click |
| Add a game that wasn't detected | Drop its `.exe` or shortcut on the window |
| Hide games that aren't installed | The eye icon, top left |

## Data and privacy

Everything is kept in the `data` folder next to the exe. Nothing is sent anywhere, except:

- **to Steam**: the name or ID of your games, to fetch descriptions, reviews and pictures;
- **to GitHub**: a check for the latest version, each time the app starts.

To read your library and playtime, Loadout reads Steam's local files and never changes them. The format of one of them (`licensecache`) is undocumented, so a Steam update may break the list of games that aren't installed.

Playtime for non-Steam games is counted by a small process that stops with the game, and only for sessions started from Loadout.

If something goes wrong, look at `data\erreurs.txt`.

## Limitations

- Games that aren't installed are only listed for Steam.
- Epic and GOG detection hasn't been tested with real games yet.

## Build

Run `compiler.cmd`. It uses the C# compiler that ships with Windows (.NET Framework 4.8).

## Publish a version

Push a `v1.2.3` tag. GitHub Actions builds the exe and creates the release; users get an update button the next time they start the app.

## License

MIT. Covers, screenshots and descriptions belong to their publishers and are not included in this repository. Not affiliated with Valve or any other platform.
