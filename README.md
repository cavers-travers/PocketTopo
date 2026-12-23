# PocketTopo 2.001

PocketTopo is a cave surveying program by Beat Heeb (version 1.372 for Pocket PC and Windows).
This project revives it as version 2.001:

- a Windows build on .NET Framework 4.8 (Windows 7 SP1 and newer),
- an Android port that shares the same core code,
- full compatibility with `.top` files (files saved by 2.000 still open in 1.372),
- direct Bluetooth LE support for the Cavway X1, experimental DistoX-BLE, BRIC4/5 and SAP5/6,
- loop closure, sketches pinned to the survey, markers with photos, text labels and line editing,
- new exports (Survex, Walls, KML, SVG) and 11 languages.

The source was recovered from PocketTopo 1.372 with the ILSpy 11.3 decompiler and is published
with the agreement of the original author, Beat Heeb. Licence: GNU GPL version 3 (see `LICENSE`).

Ready-to-use programs (Windows zip, Android APK) and the manuals are on the
[Releases](../../releases) page. The list of changes is in `Changes_EN.txt`.
Bug reports and suggestions are welcome in Issues.

## Building

### Windows

The .NET SDK 8 (or newer) is needed. In this folder:

    dotnet build -c Release

The program is in `bin\Release\net48\`. Copy the **whole** folder to another computer
(PocketTopo.exe, the *.dll files and the language subfolders).

Requirements on the target computer:

- Windows 7 SP1 or newer (32 or 64 bit)
- .NET Framework 4.8 (built into Windows 10/11; must be installed on Windows 7)

### Android

    bash Android/build.sh -c Release

The script expects a .NET 10 SDK with the Android workload in `../../tools/dotnet` (or `$DOTNET_ROOT`),
the Android SDK in `$ANDROID_SDK` and a JDK in `$ANDROID_JDK`. The signing key is not part of the
repository (`../../android-key/signing.props`); without it the APK is signed with a debug key.
Android 7.0 or newer is supported.

### Tests

`Android/Test` builds the same test program on the PC code (net48) and on the Android core (net10.0):

- `Compatibility copies_folder results_folder` – reads, saves and exports every `.top` file in a folder;
  the results of both builds and of the original program should be identical,
- `Compatibility core file.top work_folder` – Android app logic without a phone,
- `Compatibility loops copies_folder work_folder` – loop closure and pinned sketches on real files.

Run the tests only on copies of survey files.

## Source layout

- `PocketTopo/` – the program (shared by Windows and Android).
- `PocketTopo.*.resx` – PC forms and their translations.
- `Android/Core` – replacements for the parts of Windows Forms and System.Drawing used by the core;
  the files from `PocketTopo/` are compiled without copying, so a fix there applies to both versions.
- `Android/App` – Android screens, touch, Bluetooth and files.
- `Android/Test` – tests (see above).
- `translations/` – translation sources and scripts (see `translations/README.txt`).
- Code that runs only on the Pocket PC (.NET Compact Framework) is in `#if POCKETPC` blocks.
  It is skipped in the PC build but kept in the sources.

## Changes compared to PocketTopo 1.372

### Table

- A "Decl." column with the magnetic declination. The first row of each trip is highlighted.
  The value can be changed in the table; the change applies to the whole trip and can be undone.
- Right-click on a row → "Declination from this row..." changes the declination (and date and comment)
  only from that row down to the end of the trip. Repeated shots of the same leg stay together.
- A "Date" column (YYYY.MM.DD) with the trip date, edited like the declination. The `.top` format is unchanged.
- Option "New trip on new day" (on by default): a shot received from the instrument on a different day than
  the current trip date goes to a new trip with today's date. Rows typed by hand are not affected.
- The declination of a trip marked "auto" can be changed (the field was locked in the original).
- Declination accepts a comma and a point. In the original a wrong separator silently set it to zero.
- After correcting the current trip, new shots get the corrected declination.
- On the PC the cell edit box appears in the cell, not outside the window.
- Collapsible table (2.001, `TableRows.cs`, `MainFormTable.cs`): right-click (long press) in the table →
  "Table: show all" / "collapse repeated shots" / "collapse shots and splays", for the whole table and
  remembered. Only neighbouring rows are grouped and no row is moved: repeated shots of one leg (also
  backsights) become one averaged row (averaged as for the leg and the Therion export), splays of one station
  one row with their number ("8 splays"). A collapsed row has a light blue background and ► (Android ▸)
  before the station; a click (tap) expands it, the menu "Collapse this group" collapses it again. Groups
  with a warning and the last group (the shots being measured) always stay expanded. Display only: the `.top`
  file does not change.
- PC: the column widths fit the longest entry after a file is opened; the right-click menu in a cell is the
  table menu (not the Windows text box menu).
- A comma typed in the table and in number fields becomes a point; both are accepted regardless of the
  Windows regional settings.

### Warnings and splays (`Checks.cs`, `ShotColumn.cs`)

- Shots of the same leg (repeated or backsights, consecutive rows) are compared. A value that disagrees with
  the others gets a light red cell (length, azimuth or inclination). With two different shots both are red,
  with three or more the one that does not fit.
- Limits: Options → "Shot agreement..." (Android: Options window → "Shot agreement…"). Length: centimetres
  or a percentage of the shot length – the larger limit applies (e.g. 5 cm or 0.5%: 5 cm at 2 m, 25 cm at 50 m).
  Direction in degrees. Defaults 5 cm, 0% and 1.7°, as in the original. The same limits decide which three
  shots are combined into a leg.
- Table menu → "Next warning". Splays have dark grey text.
- Sketches: plan / side view menu → "Splays": all, current station, last 10, hidden.
  The selected table row is always visible.

### Cavway X1

- Options → Port → "Cavway X1 (BLE)". Bluetooth Low Energy works on Windows 10 and 11 and on Android;
  the connection state is shown in the window title.
- No pairing in Windows is needed (in the instrument: BLE options → Force pair = OFF).
- The instrument sends calibrated values. Calibration is done in the instrument itself.
- Receipt is acknowledged only after the shot is in the table. The instrument resends unacknowledged shots.
- The trip date comes from the instrument clock (with "New trip on new day" on).
- Marks (Generic, Backsight, Ridge, Feature) and the ACC ERR warning go to the shot comment.
- Protocol: the manufacturer's document "Cavway X1 Communication Protocol" 1.0 (github.com/tswcmpass/Cavwaydocs).
- Tested with a real instrument on Windows 11.

### DistoX-BLE, BRIC4/5, SAP5/6 (experimental, `Cavway.cs`, `CavwayRadio.cs`)

- PC: Options → Port; Android: Instrument → Choose instrument. The instrument is found by name
  (DistoX…/XBLE…, BRIC…, SAP…/Shetland…), without pairing.
- DistoX-BLE: Nordic UART service, a 17-byte packet = two DistoX packets; acknowledgement `data:` + `0x55|bit` as for the Cavway.
- SAP5: 8 bytes as DistoX, no acknowledgement. SAP6: 17 bytes (number, azimuth, inclination, roll [°],
  distance [m] as floats), acknowledged with the byte `number + 0x55`.
- BRIC4/5: characteristic 58d1 (time, distance [m], azimuth, inclination [°] as floats); laser and shot
  with the text commands `laser`, `shot`.
- Protocols taken from the TopoDroid code (GPL). Not tested with real instruments – the tests only check packet decoding.

### 3D view (`View3D.cs`)

- Two views for viewing only: the survey alone (colours and files as on the map) and the survey with splays.
- Axes: X – east, Y – north, Z – up. A horizontal grid covers the whole loaded cave (all files) and by default
  lies below the lowest point. Dragging a handle at a grid corner moves it up or down; a box next to it shows
  the height (above sea level when there is a reference point with coordinates, otherwise from the start
  station), which can also be typed in. The bottom line shows the mesh size, viewing azimuth and tilt.
- Clicking (tapping) a station marks it and shows the same description as on the map. Stations that hide each
  other are selected by successive clicks. Splay ends are not selectable.
- Long press (Android) or right click (PC) on a station opens the station menu: marker, show in table, map,
  plan, side view.
- PC: the left button rotates, the right button pans, the wheel and +/- zoom, a double click shows everything.
- Android: one finger rotates, two fingers zoom and pan, a double tap shows everything.

### Views, undo, mouse

- Double click (PC) / double tap (Android) fits the whole survey in the map, plan and side view
  (not while drawing, erasing or placing text).
- PC: the right mouse button drags the view in every tool; a click without moving opens the menu.
  The mouse wheel zooms around the cursor, as in CAD programs. Side mouse buttons undo / redo.
- Android: the system Back button undoes the last change; when there is nothing to undo, a second press
  hides the program.
- Tool icons: hand – view, four-way arrow – edit, "t" – text, trash can – delete.

### Sketches pinned to the survey (`SketchFrame.cs`, `Repin.cs`)

- Each line remembers its leg and the survey frame at the time it was drawn. After data changes it is
  recalculated from its original shape, so undoing a change restores the sketch exactly.
- The leg is chosen automatically: the one nearest to the start of the line, weighted by survey order.
  The oldest leg gets a penalty equal to the hit range, the newest none, so among several similarly close legs
  (overlapping surveys) the most recently measured one wins, while a clearly closer older leg still wins.
  The chosen leg flashes.
- Manual choice only from the right-click menu (long press on a phone): "Pin new lines to leg …" /
  "Unlock leg …". The locked leg has a padlock and the bottom line shows "New lines pinned to …".
- "Pin" tool (key P on the PC): tap a line, then a leg. Can be undone.
- The eraser and the "Pin" tool hit any place on a line (formerly only its stored points), within 12 screen
  points on the PC and 4 mm on Android; the nearest line is chosen (`Mapping.PickReach`).
- Plan and side view menu → "Re-pin the whole sketch": the sketch returns to its original shape and is pinned
  to the current survey. For old sketches drawn after loops were adjusted.
- A cross section moves with its survey station.
- `.top` file: the pins follow the end of the original data (tag `PIN1`). An untouched old sketch is saved
  without them, exactly as before. PocketTopo 1.372 reads such a file; when it saves it, the pins are lost
  and 2.000 pins the lines to the nearest legs again.
- On sketches and in 3D with splays the survey line is twice as thick as splays.

### Loop closure (`LoopSolver.cs`, `LoopForm.cs`)

- Menu → Loop → "Errors and method..." (Android: map menu → "Loop closure…"). Three methods;
  "Close all / current" uses the last chosen one.
- **Twisting** (default): least squares on the readings only, all loops together. Typical errors:
  azimuth 1°, inclination 0.3°, length 2 cm. Measured lengths are kept.
- **Disturbed leg:** the marked legs may twist almost freely. The program shows how much each leg must twist
  and what part of the error this explains (from 70% "suspicious").
- **Classic:** the original algorithm (`Loop.cs`). It also distributes the rest when twisting alone does not
  close the loop.
- Corrections never change the table and, as in the original, are not saved in the file: loops must be closed
  again after opening.

### Declination and coordinate systems (`Geomag.cs`, `Crs.cs`)

- Trip window → "Compute declination...": IGRF-14 model (1980-2029, degrees 1-10); the result is entered as
  an ordinary trip declination. Nothing is computed without the command.
- The position is taken from the reference point (when the coordinate system is known) or the last one entered.
  Option "Azimuths relative to the map grid" subtracts the meridian convergence.
- Options → "Coordinate system...": PL-1992, PL-2000 (zones 5-8), UTM. Needed for KML, GPS and convergence.
  Projection: Krüger formulas, accuracy better than 1 mm.
- DXF: declination is included by default. When the option is off, the plan and 3D model are computed for
  magnetic north (`NoDeclination.cs`) without changing the data.

### Export (`SurveyExport.cs`, `SvgWriter.cs`)

- **Survex** (`.svx`) and **Walls** (`.srv`): trips with date and declination, reference points as
  `*fix`/`#fix`, splays (`..` / `-`), legs averaged as in the Therion export.
- **Google Earth** (`.kml`): reference points, survey, splays (hidden), plan lines in colour, markers.
  Requires a reference point with coordinates and a coordinate system.
- **SVG**: plan and side view at scale 1:N (paper millimetres), Inkscape layers, scale bar, north arrow,
  station names, text labels and markers.

### Text labels and line editing (`TextLabel.cs`, `Change.cs`, `Strokes.cs`, `Step.cs`)

- "Text" tool (key T on the PC): a tap on an empty place adds a label in the colour of the last pencil,
  a tap on a label changes its text (empty text deletes it).
- "Edit" tool (key E on the PC): a tap selects a line, dragging the selected line bends a part of it,
  dragging elsewhere pans the view. Menu (PC: right button, Android: long press): colour, move the whole line,
  join with another line (nearest ends), simplify (removes small loops and wiggles), delete, change text.
  Everything can be undone.
- `.top` file: text labels and markers are in the `EXT1` extension at the very end of the file (after `PIN1`),
  with its length on both sides. Without labels and markers the file is the same as before.
  PocketTopo 1.372 ignores the extension.

### Markers and photos (`Notes.cs`)

- Station menu (map, plan, side view, table) → "Station marker and photos...": unexplored (?), to check (!),
  information (i, default), description, photos. A marker is a violet pin stuck into the station, with the kind
  in its head and a camera icon when there are photos (also in the SVG export).
- A marker anywhere: plan or side view menu → "Marker and photos here...". It is pinned to the nearest leg
  (leg, place on it and sideways offset, separately for the plan and side view), so it follows the leg after
  data changes.
- Moving: "Edit" tool, a click selects the pin, dragging moves it. Right button (long press) on the selected
  pin: edit and delete.
- Another leg (2.001): "Pin a line" tool → tap the marker, then the leg. The pin stays in place on this view;
  on the other view the marker goes to the new leg.
- Delete (2.001): the eraser tool on the pin, after a question (the sketch undo does not cover markers).
- File: marker places are in the `NPL1` block after the marker list in `EXT1`.
- Photos are copied to the `Pictures` folder next to the `.top` file (`file_station_number.jpg`); the file
  must be saved first. Android: camera or gallery.
- List: Menu → "Markers and photos..."; from there you can go to the station.

### Android

- Options: "Only the stylus draws" (a finger pans, a palm on the screen does not draw), "Two-finger zoom"
  (off: + and − buttons in the corner).
- The compass icon in the top right corner of the sketch switches on two-finger rotation. Switching it off
  returns to north up. Text stays horizontal.
- Reference point table → "Coordinates from GPS...": averaging, altitude from NMEA, saved in the chosen
  coordinate system; can be undone.
- Camera: on Android 11+ the "take a photo" request reaches only the system camera, so the program asks
  camera apps directly and, if none accepts, opens an ordinary camera app and adds the photos taken meanwhile.
- File window: buttons for the last folder, phone storage, SD card and USB storage, Downloads, Documents and
  PocketTopo. It opens in the last used folder.

### Version and languages

- Version number 2.001 (2.000 was the first release of this project).
- Options → "Język / Language": Polish, English, German, French, Spanish, Portuguese, Italian, Czech, Slovak,
  Hungarian, and Slovenian on the PC (PC: after a restart, Android: immediately).
- Texts of the new functions are in the code in Polish and English (`Lang.T`, `L("Polish", "English")`);
  the other languages are in the dictionaries `PocketTopo/Languages/lang-xx.txt` (English text TAB translation)
  embedded in the program. The PC forms also have `PocketTopo.*.xx.resx` files. A missing translation shows
  the English text.
- The translations use caving terminology (e.g. de Messstrecke/Grundriss/Seitenriss, fr visée/plan/coupe,
  es visual/planta/alzado, it battuta/pianta/sezione, cs/sk záměra/zámera, hu szakasz/alaprajz/hosszmetszet)
  but have not been checked by native speakers yet. Corrections are welcome (`translations/README.txt`).
