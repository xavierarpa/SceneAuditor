# Changelog

All notable changes to this project will be documented in this file.

## [0.1.0] - 2026-08-24

### Added
- `Tools/Scene Auditor/Open Window` editor window that audits, per scene, which MonoBehaviour scripts
  declared by the assembly definitions mapped to that scene are actually present in it.
- Assembly-to-scene resolution based purely on folder structure: an assembly's scene is its own `.unity`
  file if one exists next to its `.asmdef`, otherwise the nearest ancestor folder's scene (walking up to
  `Assets`). No dependency on any specific framework (works with plain `.asmdef` + `MonoBehaviour`).
- **Fast Scan**: checks the scene's asset dependency graph (`AssetDatabase.GetDependencies`), instantaneous,
  does not touch editor state.
- **Deep Scan**: opens each scene additively (only if not already open; closes it again without saving
  afterwards) and inspects the real GameObject hierarchy via `GetComponentsInChildren`. Guards against
  running while the editor is compiling/importing.
- Per-script "Ping script" / "Ping prefab" actions (prefab lookup: same-folder same-name match first, then
  any prefab under that folder that actually contains the component).
- `Tools/Scene Auditor/Log Report To Console (Fast|Deep Scan)` menu items for headless/CI use.
- Root folder and "missing only" filter persisted via `EditorPrefs`.
- Root folder can be set by dragging a folder into an object field, in addition to typing a path.
- Tooltips on the `Fast Scan` / `Deep Scan` buttons explaining what each checks and how they can disagree.
- Three-state presence per script: `OK` (live in the scene), `PREFAB` (missing from the scene but found
  inside some prefab, e.g. a runtime-spawned template), `MISSING` (not found anywhere).
- "Ignore if in prefab" filter to hide `PREFAB`-state scripts from the list and from the missing counts.
