# The Roku app

The official Jellyfin Roku app with three changes on top:

- **BoxHarbor panels on the home screen.** Each panel the server plugin offers
  becomes a poster row under the first home row. For now that's On the
  Horizon.
- **BoxHarbor colours.** The harbor-at-night palette: navy backgrounds, brass
  cursor and progress bars, fog-coloured secondary text. These are only the
  defaults, so anyone can still change them in Settings → User Interface →
  Colors. Build with `--no-recolor` to keep Jellyfin's colours.
- **The name** on the Roku home screen: Jellyfin (BoxHarbor).

Everything else is Jellyfin's interface as it is.

## How it's built

This folder doesn't hold a copy of the Jellyfin Roku app. `build.sh` clones
the official app at a pinned release (`UPSTREAM_TAG`, now 3.2.5), then
`apply.mjs` adds `overlay/` and makes a short list of exact edits. If a new
upstream release moves something, the script stops and says which file and
which text it couldn't find.

```bash
roku/build.sh
```

The output is `roku/dist/jellyfin-boxharbor.zip`. It needs git, Node 20+ and
npm.

## Install on a Roku TV (sideload)

1. On the TV's remote, press **Home ×3, Up ×2, Right, Left, Right, Left,
   Right**. That opens Developer Settings. Turn on the installer and set a
   password.
2. In a browser on the same network, go to `http://<roku-ip>` and sign in as
   `rokudev` with that password.
3. Upload `jellyfin-boxharbor.zip` and press **Install**.

A sideloaded app sits beside the Jellyfin app from the Roku store and doesn't
replace it. A Roku holds one sideloaded app at a time, and it stays installed
until another one is uploaded.

## What a panel row does

- A title that's already in one of your libraries opens its normal Jellyfin
  details screen, and Play works as it does anywhere else.
- A title that isn't on the server yet opens a short summary (year, film or
  series, synopsis) that says to get it from BoxHarbor's On the Horizon.

## Files

| File | What it is |
| --- | --- |
| `build.sh` | Clone, patch, build, zip |
| `apply.mjs` | The edits to the upstream app |
| `overlay/components/boxharbor/BoxHarborPanelsTask.*` | Loads `/BoxHarbor/Panels` and each panel's titles |

The Jellyfin Roku app is GPL-2.0, so a build made from it is GPL-2.0 as well.
