# Scene Auditor

Editor window that audits, per scene, which `MonoBehaviour` scripts declared by each assembly
definition (`.asmdef`) are actually present in the scene they belong to — and which ones are missing.

Useful for modular Unity projects where each layer/module has its own `.asmdef` and its own additively
loaded scene (e.g. a `Bootstrap` scene that loads `Core`, `Game`, `UI`, ... additively), to catch modules
that exist in code but were never placed (or were removed) from their scene.

## What it does

- Scans every runtime assembly definition under a configurable root folder (default `Assets`).
- For each `.asmdef`, resolves the scene it "belongs" to:
  - its own `.unity` file, if one sits next to the `.asmdef`, or
  - otherwise the nearest ancestor folder's scene (walks up the folder tree until `Assets`).
  - This means a sub-module asmdef nested under a parent module (e.g. `Game/Modules/Game.Battle/`)
    naturally reports against the parent's scene (`Game.unity`) if it has no scene of its own, while a
    sub-module that *does* have its own scene (e.g. a platform-specific module) is checked against that
    instead.
- Lists every concrete `MonoBehaviour`-derived type declared in that assembly (not just ones that
  implement a particular service interface — any component the assembly declares).
- Checks whether each script is present in the resolved scene, in one of two modes.

## Fast Scan vs Deep Scan

These two modes intentionally answer different questions and **can disagree** — that disagreement is
itself useful information, not a bug:

- **Fast Scan** (default): uses `AssetDatabase.GetDependencies(scenePath, recursive: true)`. Answers
  *"is this script reachable from the scene's asset graph?"* — true both for scripts placed directly in
  the scene and for scripts that only exist as a prefab referenced by a serialized field (e.g. a
  network/spawn-template prefab that a module instantiates at runtime via `Instantiate(...)`). Instant,
  does not touch editor/scene state.
- **Deep Scan**: opens the scene additively (only if it is not already open; closes it again without
  saving afterwards) and walks the real `GetRootGameObjects()` / `GetComponentsInChildren<MonoBehaviour>`
  hierarchy. Answers *"is this script literally baked into the scene file right now?"* — a spawn-template
  prefab that is only ever instantiated at runtime will correctly show as missing here, even though Fast
  Scan reports it as present. Requires the editor to be idle (not compiling/importing).

Use Fast Scan for quick iteration, and Deep Scan to confirm whether something flagged as "present" is a
live object in the scene or just a runtime-spawned prefab reference.

## Requirements

- Unity `2022.3` or newer.

## Installation

### Option 1: folder under `Assets/Plugins`

Copy this package into:

`Assets/Plugins/xavierarpa/SceneAuditor`

### Option 2: UPM (local or git)

Use the included `package.json` to install it as a Unity package.

## Usage

1. Open `Tools/Scene Auditor/Open Window`.
2. Set the `Root` folder to scope which assemblies are analyzed (default `Assets`) — either drag a folder
   into the object field or type/paste a path in the text field next to it.
3. Click `Fast Scan` or `Deep Scan` (hover either button for a tooltip explaining what it checks).
4. Expand a scene, then an assembly, to see its scripts:
   - `OK` (green) — present in the scene right now.
   - `PREFAB` (yellow) — missing from the scene, but the script was found inside some prefab (e.g. a
     network/runtime-spawned template) — worth a second look, not necessarily a real gap.
   - `MISSING` (red) — not found in the scene nor in any prefab under its folder.
5. Use `Ping script` / `Ping prefab` to jump to the asset (prefab lookup: same-folder same-name match
   first, then any prefab under that folder that actually contains the component).
6. Toggle `Missing only` to hide `OK` rows, and/or `Ignore if in prefab` to hide `PREFAB` rows, and/or type
   in `Search` to narrow down the list further (matches script name or assembly name).

Headless/CI alternative: `Tools/Scene Auditor/Log Report To Console (Fast|Deep Scan)` runs a scan and logs
the full report (including the resolved prefab path, if any) to the Console without opening the window.

## Structure

- `Editor/SceneAuditorWindow.cs` — editor window (UI).
- `Editor/SceneAuditorEngine.cs` — scan logic (assembly discovery, scene resolution, presence checks).
- `Editor/AssemblyModuleReport.cs`, `Editor/SceneGroupReport.cs`, `Editor/ScriptEntry.cs` — result models.
- `Editor/SceneAuditor.Editor.asmdef` — Editor-only, no references (pure reflection over `System.Type`).

## Known limitations

- Cannot detect scripts loaded purely through Addressables/`Resources.Load` — there is no static asset
  reference to follow for those.
- If a folder contains more than one `.unity` file, the one whose name matches the folder is preferred;
  otherwise the first one alphabetically is used.
- No built-in filter for "example/demo" scripts; use the `Search` field to exclude noise manually.

# License
[MIT](https://choosealicense.com/licenses/mit/)

<pre>
MIT License

Copyright (c) 2026 Xavier Arpa López Thomas Peter ('xavierarpa')
</pre>
