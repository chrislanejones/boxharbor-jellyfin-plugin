# BoxHarbor for Jellyfin

Puts BoxHarbor's panels inside Jellyfin, so the two feel like one app. The one
panel so far is **On the Horizon**: what's trending this week, as BoxHarbor
shows it.

It shows up two ways:

| Where | How | Needs |
| --- | --- | --- |
| **Every Jellyfin app** (Roku from the store, web, phones, TVs) | A channel, **On the Horizon**, in My Media beside Movies and TV Shows | Only the server plugin |
| The Roku home screen, as its own row | The BoxHarbor build of the Roku app | Sideloading (developer mode) |

The channel is the easy one: install the server plugin and every Jellyfin app
lists it. It opens on two folders, Movies and TV Shows. A film already in a library plays from its file; anything else is a
poster and a summary saying to get it from BoxHarbor. Titles are listed A to Z,
which is how Jellyfin orders a channel.

BoxHarbor is a self-hosted media harbor: it searches indexers, downloads
through its own qBittorrent or Transmission, and imports finished files into
your library. Jellyfin already scans that same library.

## Status

Early. Both parts build, and the plugin's rules have tests. The plugin has
been loaded into real Jellyfin 10.10.7 and 12.4 servers: it serves the panel
list to the Roku app and turns the web app away. Not tried yet: On the
Horizon with a live TMDb key, and the Roku app on a real TV.

## The two parts

A Jellyfin server plugin can't change how the Roku app looks or add rows to
it. So there are two parts:

| Part | Folder | What it does |
| --- | --- | --- |
| Server plugin | `server/` | Adds the On the Horizon channel for every Jellyfin app. Serves BoxHarbor panels at `/BoxHarbor/Panels`, to the Roku app only. Adds a BoxHarbor page to the Jellyfin dashboard. |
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
| Titles in the Roku row | 40 |
| Titles in each channel folder | 100 films, 100 series |
| BoxHarbor address | `http://127.0.0.1:3000` |

You can change all of these in **Dashboard → Plugins → BoxHarbor**. The tags
are BoxHarbor's own: a Japanese animated title counts as Anime, not Japanese,
and the overseas tags go by the title's original language.

If a title is already in one of your libraries, selecting it opens Jellyfin's
normal details screen. Otherwise you get a short summary that says to get it
from BoxHarbor.

The plugin gets the trending list from TMDb itself, with your TMDb key (the
same key BoxHarbor uses). It also talks to BoxHarbor at the **BoxHarbor
address**:

- **Hidden genres** come from BoxHarbor while it answers, so the TV hides what
  the website hides. The dashboard's own list is used when it doesn't.
- **Get it with BoxHarbor** and **Choose a release** (admins, films not in a
  library yet) send the film or release to BoxHarbor when you press Play. If
  BoxHarbor refuses or can't be reached, pressing Play again tries again.

BoxHarbor only answers apps on its own machine, so the address is as seen from
the Jellyfin server. On the Dell that's `http://127.0.0.1:3000`. Leave it empty
to use only the dashboard's filters; Get it then does nothing.

## Adding the next panel

1. Write a class in `server/` that implements `IPanel` (an id, a title, and
   its titles for a user).
2. Register it in `ServiceRegistrator.cs`.

The Roku app reads the panel list from the server, so the new row shows up
without rebuilding the app.

## Requirements

- Jellyfin 10.10, 10.11 or 12.x. Each needs its own build of the plugin.
- A TMDb key (free at themoviedb.org).
- A Roku TV or player with developer mode turned on, for sideloading.

## Put it on the Dell and the TV

From a computer on the home network that can `ssh` to the Dell:

```bash
ROKU_IP=192.168.50.x ROKU_DEV_PASSWORD=... scripts/deploy-dell.sh
```

The script:

1. Reads which Jellyfin version the Dell runs and builds the plugin for it.
   It uses the local .NET SDK, or Docker if there isn't one.
2. Puts the plugin in the Jellyfin container. It copies BoxHarbor's TMDb key
   and region into the plugin's settings on the Dell, so the key never leaves
   the Dell. If plugin settings are already there, it leaves them alone.
3. Restarts Jellyfin and checks that the plugin answers.
4. Builds the Roku app, installs it on the TV and opens it.

Turn on developer mode on the TV before step 4 (see
[roku/README.md](roku/README.md)). The first time the app opens, sign in to
the Dell's Jellyfin with the remote. `scripts/deploy-dell.sh plugin` does
only the Dell, and `scripts/deploy-dell.sh roku` does only the TV.

## Build by hand

Server plugin, for the Jellyfin version it will run on (12.4 if you leave the
version out):

```bash
cd server && dotnet test -p:JellyfinVersion=12.4.0 && dotnet publish Jellyfin.Plugin.BoxHarbor -c Release -p:JellyfinVersion=12.4.0 -o ../dist/plugin
```

Jellyfin 12.x needs the .NET 10 SDK, 10.11 needs .NET 9, and 10.10 needs .NET 8.
Copy `Jellyfin.Plugin.BoxHarbor.dll` into a `BoxHarbor` folder in Jellyfin's
`plugins` directory and restart Jellyfin.

Roku app (needs git and Node 20+):

```bash
roku/build.sh
```

## License

Not chosen yet. The Roku build comes from the GPL-2.0 Jellyfin Roku app, so
the build is GPL-2.0 too. Jellyfin server plugins are usually GPL as well,
because they link against Jellyfin's GPL libraries.
