#!/usr/bin/env node
// Turns a checkout of the official Jellyfin Roku app into the BoxHarbor
// build: the Jellyfin interface as it is, plus BoxHarbor's panels as home
// rows and (unless --no-recolor) BoxHarbor's harbor-at-night colours.
//
//   node roku/apply.mjs <jellyfin-roku checkout> [--no-recolor]
//
// Every edit is an exact text match that must occur once. If upstream moves
// something, the script stops and names the file and anchor rather than
// producing a half-patched app. roku/build.sh pins the upstream tag these
// anchors were written against.

import { cpSync, readFileSync, writeFileSync, existsSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const target = args.find((a) => !a.startsWith("--"));
const recolor = !args.includes("--no-recolor");

if (!target || !existsSync(join(target, "manifest"))) {
  console.error("usage: node roku/apply.mjs <jellyfin-roku checkout> [--no-recolor]");
  process.exit(2);
}

function edit(file, edits) {
  const path = join(target, file);
  let text = readFileSync(path, "utf8");
  for (const [anchor, replacement] of edits) {
    const count = text.split(anchor).length - 1;
    if (count !== 1) {
      console.error(`${file}: expected the anchor once, found it ${count} times:\n${anchor}`);
      process.exit(1);
    }
    text = text.replace(anchor, () => replacement);
  }
  writeFileSync(path, text);
  console.log(`patched ${file}`);
}

// --- New files ---------------------------------------------------------------

cpSync(join(here, "overlay"), target, { recursive: true });
console.log("copied overlay/");

// --- Home screen: one row per BoxHarbor panel --------------------------------

edit("components/home/HomeRows.bs", [
  [
    `    m.LoadMyListTask.itemsToLoad = "mylist"
end sub`,
    `    m.LoadMyListTask.itemsToLoad = "mylist"

    ' BoxHarbor: panel rows from the BoxHarbor server plugin
    m.LoadBoxHarborTask = createObject("roSGNode", "BoxHarborPanelsTask")
    m.boxHarborTitles = []
end sub`,
  ],
  [
    `    ' Start the timer for creating the content rows before we set the cursor size
    m.loadingTimer.control = "start"
end sub`,
    `    loadBoxHarborPanels()

    ' Start the timer for creating the content rows before we set the cursor size
    m.loadingTimer.control = "start"
end sub`,
  ],
  [
    `    m.top.selectedItem = m.top.content.getChild(m.top.rowItemSelected[0]).getChild(m.top.rowItemSelected[1])
    ' Invalidate to prevent the item selected event from double firing`,
    `    selectedNode = m.top.content.getChild(m.top.rowItemSelected[0]).getChild(m.top.rowItemSelected[1])
    ' BoxHarbor: a title that isn't on the server opens a summary, not a details screen
    if isBoxHarborTitle(selectedNode)
        showBoxHarborTitle(selectedNode)
        return
    end if
    m.top.selectedItem = selectedNode
    ' Invalidate to prevent the item selected event from double firing`,
  ],
  [
    `            if isValid(itemToPlay) and not chainLookupReturn(itemToPlay, "json.FavoriteViewAll", false)`,
    `            if isValid(itemToPlay) and not chainLookupReturn(itemToPlay, "json.FavoriteViewAll", false) and not isBoxHarborTitle(itemToPlay)`,
  ],
]);

// Appended, so upstream changes inside the file can't collide with it.
const homeRowsPath = join(target, "components/home/HomeRows.bs");
writeFileSync(
  homeRowsPath,
  readFileSync(homeRowsPath, "utf8").replace(/\s*$/, "\n") +
    `
' --- BoxHarbor panels ----------------------------------------------------------

' loadBoxHarborPanels: Ask the BoxHarbor plugin for its panels. Runs with every
' home refresh; a server without the plugin gives no rows.
sub loadBoxHarborPanels()
    if m.LoadBoxHarborTask.state = "run" then return
    m.LoadBoxHarborTask.observeField("panels", "onBoxHarborPanelsLoaded")
    m.LoadBoxHarborTask.control = "RUN"
end sub

' onBoxHarborPanelsLoaded: One poster row per panel, under the first home row.
sub onBoxHarborPanelsLoaded()
    panels = m.LoadBoxHarborTask.panels
    m.LoadBoxHarborTask.unobserveField("panels")
    m.LoadBoxHarborTask.control = "STOP"
    if not isValid(panels) then panels = []

    shown = []
    for each panel in panels
        if isValidAndNotEmpty(panel.title) and isValidAndNotEmpty(panel.items)
            row = CreateObject("roSGNode", "HomeRow")
            row.title = panel.title
            row.imageWidth = homeRowItemSizes.MOVIE_POSTER[0]
            row.cursorSize = homeRowItemSizes.MOVIE_POSTER
            row.usePoster = true
            for each item in panel.items
                item.usePoster = true
                item.imageWidth = row.imageWidth
                row.appendChild(item)
            end for

            if sectionExists(panel.title)
                m.top.content.replaceChild(row, getSectionIndex(panel.title))
            else
                insertAt = 1 + shown.count()
                if insertAt > m.top.content.getChildCount() then insertAt = m.top.content.getChildCount()
                m.top.content.insertChild(row, insertAt)
            end if
            shown.push(panel.title)
        end if
    end for

    ' Rows for panels the server no longer offers
    for each title in m.boxHarborTitles
        if not inArray(shown, title) and sectionExists(title)
            m.top.content.removeChildIndex(getSectionIndex(title))
        end if
    end for
    m.boxHarborTitles = shown

    setRowItemSize()
end sub

function isBoxHarborTitle(node as dynamic) as boolean
    if not isValid(node) then return false
    if not isValid(node.type) then return false
    return LCase(node.type) = "boxharbortitle"
end function

' showBoxHarborTitle: What a title is and where to get it.
sub showBoxHarborTitle(node as object)
    details = []
    year = chainLookupReturn(node, "json.BoxHarborYear", invalid)
    if isValidAndNotEmpty(year) then details.push(year)
    if isStringEqual(chainLookupReturn(node, "json.BoxHarborKind", ""), "tv")
        details.push("Series")
    else
        details.push("Film")
    end if

    message = details.join(" · ")
    overview = chainLookupReturn(node, "json.Overview", invalid)
    if isValidAndNotEmpty(overview) then message = message + chr(10) + chr(10) + overview
    message = message + chr(10) + chr(10) + "Not on this server yet. Find it in BoxHarbor under On the Horizon."

    m.global.sceneManager.callFunc("userMessage", node.name, message)
end sub
`,
);

// --- Home tile for a BoxHarbor title -----------------------------------------

edit("components/home/HomeItem.bs", [
  [
    `    if inArray([ItemType.COLLECTIONFOLDER, ItemType.USERVIEW, ItemType.CHANNEL, ItemType.FOLDER], itemDataType)
        displayCollectionInfo(itemData)
        return
    end if`,
    `    ' BoxHarbor: a title from a BoxHarbor panel that isn't on the server
    if itemDataType = "boxharbortitle"
        displayBoxHarborTitle(itemData)
        return
    end if

    if inArray([ItemType.COLLECTIONFOLDER, ItemType.USERVIEW, ItemType.CHANNEL, ItemType.FOLDER], itemDataType)
        displayCollectionInfo(itemData)
        return
    end if`,
  ],
]);

const homeItemPath = join(target, "components/home/HomeItem.bs");
writeFileSync(
  homeItemPath,
  readFileSync(homeItemPath, "utf8").replace(/\s*$/, "\n") +
    `
' displayBoxHarborTitle: Poster, title, and year with Film or Series under it.
sub displayBoxHarborTitle(itemData as object)
    m.itemText.text = itemData.name
    m.itemPoster.uri = itemData.posterURL

    textExtra = chainLookupReturn(itemData, "json.BoxHarborYear", "")
    if not isValid(textExtra) then textExtra = ""
    kind = "Film"
    if isStringEqual(chainLookupReturn(itemData, "json.BoxHarborKind", ""), "tv") then kind = "Series"
    if textExtra = "" then textExtra = kind else textExtra = textExtra + " · " + kind
    m.itemTextExtra.text = textExtra
end sub
`,
);

// --- Name on the Roku home screen --------------------------------------------

edit("manifest", [["title=jellyfin\n", "title=Jellyfin (BoxHarbor)\n"]]);

// --- Colours -----------------------------------------------------------------

if (recolor) {
  // BoxHarbor's tokens (src/app/globals.css).
  const abyss = "#0b1220";
  const hull = "#121d30";
  const line = "#223146";
  const foam = "#e9eff6";
  const fog = "#93a5ba";
  const brass = "#e8a33d";

  // Defaults only: anyone can still change them in Settings → User Interface → Colors.
  const defaults = {
    colorBackground: abyss,
    colorCursor: brass,
    colorText: foam,
    colorSubText: `${fog}FF`,
    colorPlayedCheckmarkBackground: brass,
    colorUnplayedCountTextColor: abyss,
    colorPlayedCheckmarkIcon: abyss,
    colorDialogBackground: hull,
    colorDialogBoldText: brass,
    colorDialogBorderLine: line,
    colorDialogSelectedText: abyss,
    colorDialogText: foam,
    colorWhatsNewAuthor: brass,
    colorHomeMyListIcon: brass,
    colorHomeRowHeaders: foam,
    colorHomeRowItemBackground: hull,
    colorHomeRowItemProgress: brass,
    colorHomeRowItemProgressBackground: abyss,
    colorHomeRowItemSubtitle: fog,
    colorHomeRowItemTitle: foam,
    colorHomeUsername: foam,
  };

  const settingsPath = join(target, "settings/settings.json");
  const settings = JSON.parse(readFileSync(settingsPath, "utf8"));
  const seen = new Set();
  (function walk(node) {
    if (Array.isArray(node)) return node.forEach(walk);
    if (node && typeof node === "object") {
      if (node.settingName in defaults) {
        node.default = defaults[node.settingName];
        seen.add(node.settingName);
      } else if (typeof node.settingName === "string" && node.settingName.startsWith("color")) {
        console.warn(`settings.json: ${node.settingName} has no BoxHarbor colour; left as is`);
      }
      Object.values(node).forEach(walk);
    }
  })(settings);
  const missing = Object.keys(defaults).filter((k) => !seen.has(k));
  if (missing.length) {
    console.error(`settings.json: no setting named ${missing.join(", ")}`);
    process.exit(1);
  }
  writeFileSync(settingsPath, JSON.stringify(settings, null, 2) + "\n");
  console.log("patched settings/settings.json");

  // The palette screens use when no colour setting applies.
  edit("source/enums/ColorPalette.bs", [
    [`    ELEMENTBACKGROUND = "#101420"`, `    ELEMENTBACKGROUND = "${hull}"`],
    [`    HIGHLIGHT = "0xff6867FF"`, `    HIGHLIGHT = "0xe8a33dFF"`],
    [`    LIGHTBLUE = "#c8fafa"`, `    LIGHTBLUE = "${fog}"`],
    [`    LIGHTHIGHLIGHT = "#ff9a99"`, `    LIGHTHIGHLIGHT = "#f3c47a"`],
    [`    TRIADBLUE = "#6867ff"`, `    TRIADBLUE = "${brass}"`],
    [`    VIEWBACKGROUND = "#000018"`, `    VIEWBACKGROUND = "${abyss}"`],
  ]);

  // Jellyfin blue: progress bars, unplayed counts, the library star.
  for (const file of [
    "components/tvshows/TVEpisodeListItem.xml",
    "components/ItemGrid/GridItem.xml",
    "components/Libraries/VisualLibraryScene.xml",
  ]) {
    const path = join(target, file);
    const text = readFileSync(path, "utf8");
    if (!text.includes("#00a4dcFF")) {
      console.error(`${file}: no Jellyfin blue (#00a4dcFF) to replace`);
      process.exit(1);
    }
    writeFileSync(path, text.replaceAll("#00a4dcFF", "#e8a33dFF"));
    console.log(`patched ${file}`);
  }
} else {
  console.log("colours left as upstream (--no-recolor)");
}
