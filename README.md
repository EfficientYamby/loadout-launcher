# Loadout

A lightweight game launcher for Windows. One exe of about 100 KB, nothing to install.

- Brings together the Steam, Xbox, Epic, GOG, Ubisoft, EA and Riot games installed on your PC.
- Also lists games you can play but haven't installed, with a button to install them: your Steam library (family sharing included), your Epic Games library, and the PC Game Pass catalog if you're subscribed.
- Each cover shows the platform's logo, and an "Update" tag for 5 days when a Steam game has an update you haven't installed yet.
- A page for each game: description, reviews, screenshots, playtime.
- Categories, favorites, search, and a "Resume" row with the last games you played.

Available in English, French, Spanish, German and Simplified Chinese. You pick the language the first time you start it, and can change it later at the bottom left.

![The library: recently played games, platform logos and a pending update](docs/library.png)

![A game page with its playtime, install folder and store details](docs/game-page.png)

<img src="docs/language.png" alt="Picking a language on first launch" width="420">

## Install

Download `LoadoutLauncher.exe` from the **Releases** page (`Loadout.exe` is the same file, kept for older versions) and put it in its own folder, somewhere you can write to (not `Program Files`).

The exe isn't signed, so Windows may show a warning the first time you run it.

The exe isn't called Loadout.exe because Discord mistakes that name for an old game called Loadout and opens its overlay on top. Older versions rename themselves, and their shortcuts, the first time they update.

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
- **to Microsoft**: the PC Game Pass catalog and the details of its games, if you're subscribed;
- **to Epic Games**: the covers of the games in your Epic library;
- **to GitHub**: a check for the latest version, each time the app starts.

To read your library and playtime, Loadout reads Steam's local files and never changes them. The format of one of them (`licensecache`) is undocumented, so a Steam update may break the list of games that aren't installed. The same goes for the local files of the Epic Games launcher (your library) and the Xbox app (whether you have PC Game Pass). Loadout never reads your passwords or sign-in tokens.

Playtime for non-Steam games is counted by a small process that stops with the game, and only for sessions started from Loadout.

If something goes wrong, look at `data\erreurs.txt`.

## Limitations

- Games that aren't installed are only listed for Steam, Epic Games and PC Game Pass. Games bought on the Xbox store only show up once installed.
- Your Epic library shows up once you've signed in to the Epic Games launcher, and Game Pass once you've signed in to the Xbox app.
- Only the PC Game Pass and Ultimate plans are recognized.
- Pending updates are only shown for Steam games. The 5 days start when Loadout first sees the update.
- Detection of installed GOG and Epic games hasn't been tested with real games yet.

## Build

Run `compiler.cmd`. It uses the C# compiler that ships with Windows (.NET Framework 4.8).

## Publish a version

Add a `## 1.2.3` section to `CHANGELOG.md`, then push a `v1.2.3` tag. GitHub Actions builds the exe and creates the release; users get an update button the next time they start the app.

## License

MIT. Covers, screenshots and descriptions belong to their publishers and are not included in this repository. Platform logos come from [Simple Icons](https://simpleicons.org) and are trademarks of their owners. Not affiliated with Valve or any other platform.
