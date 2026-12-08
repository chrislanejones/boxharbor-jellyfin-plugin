# BoxHarbor for Jellyfin

A Jellyfin plugin that puts the BoxHarbor interface inside Jellyfin. Search,
dock what you find, and watch it arrive, without leaving the server you
already stream from.

BoxHarbor is a self-hosted media harbor: it searches indexers, downloads
through its own qBittorrent or Transmission, and imports finished files into
your library. Jellyfin already scans that same library. This plugin closes the
loop so the two feel like one app.

## Status

Early. The repo is set up and the plugin is not built yet. Nothing here is
ready to install.

## What it will do

- Add a BoxHarbor page to the Jellyfin dashboard and side menu.
- Search and add titles from inside Jellyfin.
- Show download progress, so you can see what's on the way.
- Point Jellyfin at a BoxHarbor server you already run. The plugin is the
  window; BoxHarbor does the work.

## Requirements

- Jellyfin 10.10 or newer.
- A running BoxHarbor server that Jellyfin can reach on your network.

## Install

Coming once there's a first release. The plan is a Jellyfin plugin
repository URL you paste into **Dashboard → Plugins → Repositories**, then
install BoxHarbor from the catalog like any other plugin.

## License

Not chosen yet.
