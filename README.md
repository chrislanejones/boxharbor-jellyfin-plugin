# BoxHarbor for Jellyfin

Puts BoxHarbor's panels inside Jellyfin, so the two feel like one app. For now
it works on **Roku TVs only**, and the one panel is **On the Horizon**: what's
trending this week, as BoxHarbor shows it, as a row on the Jellyfin home
screen.

BoxHarbor is a self-hosted media harbor: it searches indexers, downloads
through its own qBittorrent or Transmission, and imports finished files into
your library. Jellyfin already scans that same library.

## Status

Early. Both parts build, and the plugin's rules have tests. The plugin has
been loaded into a real Jellyfin 10.10.7 server: it serves the panel list to
the Roku app and turns the web app away. Not tried yet: On the Horizon with a
live TMDb key, and the Roku app on a real TV.

## The two parts

A Jellyfin server plugin can't change how the Roku app looks or add rows to
it. So there are two parts:

| Part | Folder | What it does |
| --- | --- | --- |
| Server plugin | `server/` | Serves BoxHarbor panels at `/BoxHarbor/Panels`, to the Roku app only. Adds a BoxHarbor page to the Jellyfin dashboard. |
| Roku app | `roku/` | The official Jellyfin Roku app with BoxHarbor's colours and a home row for each panel. Installed by sideloading. See [roku/README.md](roku/README.md). |

## On the Horizon

The same list BoxHarbor's On the Horizon board shows: TMDb's trending titles
of the week, films and series mixed by rank. It uses the same rules as the
BoxHarbor install on the Dell, with Asian titles switched off:

| Setting | Default |
| --- | --- |
| Films still in cinemas (CAM copies only) | Hidden, US cinemas |
| Anime | Hidden (BoxHarbor's default) |
| Korean, Japanese, Chinese, Indian, Thai | Hidden ("Hide Asian titles") |
| Titles in the row | 40 |

You can change all of these in **Dashboard → Plugins → BoxHarbor**. The tags
are BoxHarbor's own: a Japanese animated title counts as Anime, not Japanese,
and the overseas tags go by the title's original language.

If a title is already in one of your libraries, selecting it opens Jellyfin's
normal details screen. Otherwise you get a short summary that says to get it
from BoxHarbor.

The plugin talks to TMDb directly with your TMDb key, the same key BoxHarbor
uses. It doesn't need to reach the BoxHarbor server, because BoxHarbor has no
API key for other apps yet.

## Adding the next panel

1. Write a class in `server/` that implements `IPanel` (an id, a title, and
   its titles for a user).
2. Register it in `ServiceRegistrator.cs`.

The Roku app reads the panel list from the server, so the new row shows up
without rebuilding the app.

## Requirements

- Jellyfin 10.10 or newer.
- A TMDb key (free at themoviedb.org).
- A Roku TV or player with developer mode turned on, for sideloading.

## Build

Server plugin (needs the .NET 8 SDK):

```bash
cd server && dotnet test && dotnet publish Jellyfin.Plugin.BoxHarbor -c Release -o ../dist/plugin
```

Copy `dist/plugin/Jellyfin.Plugin.BoxHarbor.dll` into a `BoxHarbor` folder in
Jellyfin's `plugins` directory and restart Jellyfin. A plugin repository URL
for **Dashboard → Plugins → Repositories** is planned for the first release.

Roku app (needs git and Node 20+):

```bash
roku/build.sh
```

Then sideload `roku/dist/jellyfin-boxharbor.zip`, as
[roku/README.md](roku/README.md) describes.

## License

Not chosen yet. The Roku build comes from the GPL-2.0 Jellyfin Roku app, so
the build is GPL-2.0 too. Jellyfin server plugins are usually GPL as well,
because they link against Jellyfin's GPL libraries.
