# Getting the plugin's content from BoxHarbor

Status: plan, 12-07-2026. Nothing here is built yet.

Right now the plugin calls TMDb itself for On the Horizon, with its own copy
of the TMDb key and its own copy of the filter rules. This plan has it ask
BoxHarbor for the list instead, so the TV row is the same list the website
shows. This is only about content: what titles come back and what each one
carries. Look and layout on the Roku stay as they are.

## Why

| | Today: plugin asks TMDb | Planned: plugin asks BoxHarbor |
| --- | --- | --- |
| Which titles | Its own TMDb call | Exactly BoxHarbor's On the Horizon list |
| Hidden genres, Anime, overseas tags | A copy in the plugin's settings | BoxHarbor's settings; change them once |
| Films still in cinemas (CAM copies) | Its own rule | BoxHarbor's rule |
| TMDb key | Copied into Jellyfin | Stays in BoxHarbor |
| "Already in your library" | The plugin's library match | Unchanged: still the plugin's (only Jellyfin knows its item ids) |

## What BoxHarbor provides (the other half, built in the BoxHarbor repo)

One read-only endpoint.

| | |
| --- | --- |
| Request | `GET /api/panels/horizon?limit=40` |
| Auth | `Authorization: Bearer <app key>`; the key is made and shown in BoxHarbor's Settings |
| Wrong or missing key | `401` |
| Filters | Already applied: hidden genres, anime, overseas tags, in-cinema films |
| Order | TMDb trending rank, films and series mixed, as on the website |
| Caching | BoxHarbor's own (TMDb is asked at most once an hour) |

Response: a JSON array, one object per title, in this shape (the same fields
as the plugin's `PanelItem`, minus `LibraryItemId`):

```json
[
  {
    "id": "movie-1003596",
    "tmdbId": 1003596,
    "kind": "movie",
    "title": "Avengers: Doomsday",
    "year": "2026",
    "overview": "Beloved heroes from three distinct universes…",
    "posterUrl": "https://image.tmdb.org/t/p/w342/jzPwsojjFStf5lR5Nm07w2hH56G.jpg"
  }
]
```

| Field | Type | Notes |
| --- | --- | --- |
| `id` | string | `movie-<tmdbId>` or `tv-<tmdbId>` |
| `tmdbId` | number | TMDb id |
| `kind` | `"movie"` or `"tv"` | |
| `title` | string | |
| `year` | string or null | First release or air year |
| `overview` | string or null | |
| `posterUrl` | string or null | Full TMDb image address, w342 |

## What the plugin needs

### 1. Settings (`PluginConfiguration`)

| Setting | Default | Notes |
| --- | --- | --- |
| `BoxHarborUrl` | `http://127.0.0.1:3000` | On the Dell, Jellyfin and BoxHarbor share the VPN's network, so this reaches BoxHarbor directly |
| `BoxHarborKey` | empty | The app key from BoxHarbor's Settings |
| `TmdbToken` | (kept) | Only the fallback below uses it |
| `HiddenTags`, `HideInTheatres`, `Region` | (kept) | Only the fallback uses them; with BoxHarbor, its settings rule |
| `RowLength` | 40 | Sent as `limit` |

### 2. Where On the Horizon's titles come from

| Order | Source | When |
| --- | --- | --- |
| 1 | BoxHarbor (`GET /api/panels/horizon`) | `BoxHarborKey` is set |
| 2 | TMDb directly (today's code) | No key, or BoxHarbor didn't answer (timeout, 401, 5xx) |
| 3 | An empty row | Neither worked |

- Timeout for the BoxHarbor call: 5 seconds.
- Keep the last good list for 10 minutes, so a TV opening the home screen
  doesn't ask every time.
- Log which source answered, once per refresh, so a fallback is visible in
  Jellyfin's log.

### 3. Unchanged

- `FindInLibrary` still matches each title to a Jellyfin item and fills
  `LibraryItemId`, so selecting an owned title opens Jellyfin's details screen.
- The panel list (`/BoxHarbor/Panels`), the Roku-only rule and the routes stay
  as they are. The Roku app needs no change.

### 4. Dashboard page (`configPage.html`)

| Change | |
| --- | --- |
| Add | BoxHarbor address and app key boxes, at the top |
| Add | A line under them saying which source the last refresh used |
| Move | TMDb key and the filters under a "Fallback" heading |

### 5. `scripts/deploy-dell.sh`

When it writes the plugin's settings the first time, copy BoxHarbor's app key
the same way it copies the TMDb key: read on the Dell, never through this
computer.

### 6. Tests

| Test | Expects |
| --- | --- |
| Key set, BoxHarbor answers | Titles from BoxHarbor, in its order |
| Key set, BoxHarbor 401 or down | Falls back to TMDb |
| No key | TMDb, as today |
| BoxHarbor list | `LibraryItemId` still filled for owned titles |

## Order of work

1. BoxHarbor: the app key in Settings, then `GET /api/panels/horizon`.
2. Plugin: settings, the BoxHarbor source with the fallback, tests.
3. Deploy both to the Dell, then check the Roku row against the website's On
   the Horizon.

## Open questions

| Question | Default if nobody says |
| --- | --- |
| One app key for every app, or one per app? | One per app, so one can be revoked alone |
| Should a later panel (e.g. Auto Pilot list, In Transit) use the same pattern? | Yes: `GET /api/panels/<id>` |
