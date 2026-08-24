/*
Copyright (c) 2026 Xavier Arpa López Thomas Peter ('xavierarpa')

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SceneAuditor
{
    /// <summary>
    /// Editor window that reports, per scene, which MonoBehaviour scripts declared by the
    /// assemblies mapped to that scene are actually present in it (directly or via a
    /// referenced prefab), and which ones are missing.
    /// </summary>
    internal sealed class SceneAuditorWindow : EditorWindow
    {
        private const string RootFolderPrefKey = "SceneAuditor.RootFolder";
        private const string ShowOnlyMissingPrefKey = "SceneAuditor.ShowOnlyMissing";

        [MenuItem("Tools/Scene Auditor/Open Window")]
        private static void ShowWindow()
        {
            var window = GetWindow<SceneAuditorWindow>("Scene Auditor");
            window.minSize = new Vector2(520, 480);
        }

        [MenuItem("Tools/Scene Auditor/Log Report To Console (Fast Scan)")]
        private static void LogReportFast()
        {
            LogReport(SceneAuditorEngine.Scan(EditorPrefs.GetString(RootFolderPrefKey, AssetsRootDefault), false));
        }

        [MenuItem("Tools/Scene Auditor/Log Report To Console (Deep Scan)")]
        private static void LogReportDeep()
        {
            LogReport(SceneAuditorEngine.Scan(EditorPrefs.GetString(RootFolderPrefKey, AssetsRootDefault), true));
        }

        private static void LogReport(List<SceneGroupReport> report)
        {
            foreach (var sceneGroup in report)
            {
                Debug.Log($"[SceneAuditor] Scene '{sceneGroup.ScenePath ?? "(no scene)"}' — {sceneGroup.PresentCount}/{sceneGroup.TotalCount} present");

                foreach (var asmReport in sceneGroup.Assemblies)
                {
                    foreach (var script in asmReport.Scripts)
                    {
                        Debug.Log($"    [{(script.IsPresentInScene ? "OK" : "MISSING")}] {asmReport.AssemblyName} :: {script.Type.Name} ({script.ScriptPath}) prefab='{script.PrefabPath}'");
                    }
                }
            }
        }

        private string rootFolder = AssetsRootDefault;
        private DefaultAsset rootFolderAsset;
        private bool showOnlyMissing;
        private bool ignorePrefabOnly;
        private string searchFilter = string.Empty;
        private List<SceneGroupReport> report;
        private Vector2 scroll;
        private readonly Dictionary<string, bool> foldoutStates = new();
        private double lastScanSeconds;
        private bool lastScanWasDeep;

        private const string AssetsRootDefault = "Assets";
        private const string IgnorePrefabOnlyPrefKey = "SceneAuditor.IgnorePrefabOnly";

        private static readonly GUIContent FastScanContent = new("Fast Scan", "Checks the scene's asset dependency graph (AssetDatabase.GetDependencies). Instant, does not open any scene. A script can show as present here even if it only exists as a runtime-spawned prefab reference (e.g. a network prefab instantiated by code), not as a live object placed in the scene.");
        private static readonly GUIContent DeepScanContent = new("Deep Scan", "Opens each scene (only if not already open; closes it again afterwards without saving) and inspects the real GameObject hierarchy. Slower, requires the editor to be idle (not compiling/importing). Only counts a script as present if it is literally placed in the scene right now.");
        private static readonly GUIContent IgnorePrefabOnlyContent = new("Ignore if in prefab", "Hides scripts that are missing from the live scene but were found inside some prefab (e.g. a runtime-spawned template) — treats them as not worth reviewing.");

        #region Unity Events

        private void OnEnable()
        {
            rootFolder = EditorPrefs.GetString(RootFolderPrefKey, AssetsRootDefault);
            rootFolderAsset = LoadFolderAsset(rootFolder);
            showOnlyMissing = EditorPrefs.GetBool(ShowOnlyMissingPrefKey, false);
            ignorePrefabOnly = EditorPrefs.GetBool(IgnorePrefabOnlyPrefKey, false);
        }

        private void OnGUI()
        {
            DrawToolbar();

            if (report == null)
            {
                EditorGUILayout.HelpBox("Click 'Fast Scan' (quick, based on scene asset dependencies) or 'Deep Scan' (opens each scene and checks real instances) to analyze the project.", MessageType.Info);
                return;
            }

            DrawSummary();

            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var sceneGroup in report)
            {
                DrawSceneGroup(sceneGroup);
            }
            EditorGUILayout.EndScrollView();
        }
        #endregion

        #region Drawing

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                EditorGUILayout.LabelField("Root", GUILayout.Width(32));

                EditorGUI.BeginChangeCheck();
                var newRootFolderAsset = (DefaultAsset)EditorGUILayout.ObjectField(rootFolderAsset, typeof(DefaultAsset), false, GUILayout.Width(110));
                if (EditorGUI.EndChangeCheck())
                {
                    SetRootFolder(newRootFolderAsset);
                }

                var newRoot = EditorGUILayout.DelayedTextField(rootFolder, GUILayout.MinWidth(100));
                if (newRoot != rootFolder)
                {
                    rootFolder = newRoot;
                    rootFolderAsset = LoadFolderAsset(rootFolder);
                    EditorPrefs.SetString(RootFolderPrefKey, rootFolder);
                }

                if (GUILayout.Button(FastScanContent, EditorStyles.toolbarButton, GUILayout.Width(80)))
                {
                    RunScan(false);
                }

                if (GUILayout.Button(DeepScanContent, EditorStyles.toolbarButton, GUILayout.Width(80)))
                {
                    RunScan(true);
                }

                GUILayout.FlexibleSpace();

                var newIgnorePrefabOnly = GUILayout.Toggle(ignorePrefabOnly, IgnorePrefabOnlyContent, EditorStyles.toolbarButton, GUILayout.Width(120));
                if (newIgnorePrefabOnly != ignorePrefabOnly)
                {
                    ignorePrefabOnly = newIgnorePrefabOnly;
                    EditorPrefs.SetBool(IgnorePrefabOnlyPrefKey, ignorePrefabOnly);
                }

                var newShowOnlyMissing = GUILayout.Toggle(showOnlyMissing, "Missing only", EditorStyles.toolbarButton, GUILayout.Width(100));
                if (newShowOnlyMissing != showOnlyMissing)
                {
                    showOnlyMissing = newShowOnlyMissing;
                    EditorPrefs.SetBool(ShowOnlyMissingPrefKey, showOnlyMissing);
                }
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                EditorGUILayout.LabelField("Search", GUILayout.Width(45));
                searchFilter = EditorGUILayout.TextField(searchFilter, EditorStyles.toolbarSearchField);
            }
        }

        private void DrawSummary()
        {
            var allScripts = report.SelectMany(r => r.Assemblies).SelectMany(a => a.Scripts).ToList();
            int total = allScripts.Count;
            int present = allScripts.Count(s => s.IsPresentInScene);
            int prefabOnly = allScripts.Count(IsPrefabOnly);
            int missing = total - present - prefabOnly;
            int sceneCount = report.Count(r => r.ScenePath != null);
            int noSceneCount = report.Count(r => r.ScenePath == null);

            EditorGUILayout.Space(2);
            string modeLabel = lastScanWasDeep ? "Deep Scan" : "Fast Scan";
            EditorGUILayout.LabelField($"{modeLabel} · {lastScanSeconds:0.00}s · Scenes: {sceneCount}   Scripts: {total}   Present: {present}   In prefab: {prefabOnly}   Missing: {missing}" + (noSceneCount > 0 ? $"   No scene: {noSceneCount}" : string.Empty), EditorStyles.boldLabel);
            EditorGUILayout.Space(2);
        }

        private void DrawSceneGroup(SceneGroupReport sceneGroup)
        {
            if (!HasVisibleScript(sceneGroup))
            {
                return;
            }

            string key = "scene:" + (sceneGroup.ScenePath ?? "none");
            bool expanded = GetFoldout(key, true);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    string label = sceneGroup.ScenePath != null
                        ? $"{Path.GetFileNameWithoutExtension(sceneGroup.ScenePath)}  ({sceneGroup.PresentCount}/{sceneGroup.TotalCount})"
                        : $"(No associated scene) — {sceneGroup.Assemblies.Count} assembly(s)";

                    expanded = EditorGUILayout.Foldout(expanded, label, true, EditorStyles.foldoutHeader);
                    SetFoldout(key, expanded);

                    if (sceneGroup.ScenePath != null && GUILayout.Button("Ping scene", GUILayout.Width(85)))
                    {
                        PingAsset(sceneGroup.ScenePath);
                    }
                }

                if (!expanded)
                {
                    return;
                }

                foreach (var asmReport in sceneGroup.Assemblies)
                {
                    DrawAssemblyGroup(asmReport);
                }
            }
        }

        private void DrawAssemblyGroup(AssemblyModuleReport asmReport)
        {
            if (!HasVisibleScript(asmReport))
            {
                return;
            }

            string key = "asm:" + asmReport.AsmdefPath;
            bool expanded = GetFoldout(key, asmReport.MissingCount > 0);

            EditorGUI.indentLevel++;

            string sceneTag = !asmReport.HasScene
                ? "no scene"
                : asmReport.HasOwnScene
                    ? "own scene"
                    : $"inherited ({asmReport.LevelsUpToScene} level{(asmReport.LevelsUpToScene > 1 ? "s" : string.Empty)} up)";

            using (new EditorGUILayout.HorizontalScope())
            {
                string label = $"{asmReport.AssemblyName}  [{sceneTag}]  ({asmReport.PresentCount}/{asmReport.Scripts.Count})";
                expanded = EditorGUILayout.Foldout(expanded, label, true);
                SetFoldout(key, expanded);

                if (GUILayout.Button("Ping asmdef", GUILayout.Width(90)))
                {
                    PingAsset(asmReport.AsmdefPath);
                }
            }

            if (expanded)
            {
                foreach (var script in asmReport.Scripts.OrderBy(s => s.Type.Name))
                {
                    DrawScriptRow(asmReport, script);
                }
            }

            EditorGUI.indentLevel--;
        }

        private void DrawScriptRow(AssemblyModuleReport asmReport, ScriptEntry script)
        {
            if (!ShouldDrawRow(asmReport, script))
            {
                return;
            }

            bool prefabOnly = IsPrefabOnly(script);
            string stateLabel = script.IsPresentInScene ? "OK" : prefabOnly ? "PREFAB" : "MISSING";
            Color stateColor = script.IsPresentInScene ? new Color(0.6f, 1f, 0.6f) : prefabOnly ? new Color(1f, 0.8f, 0.4f) : new Color(1f, 0.55f, 0.55f);

            using (new EditorGUILayout.HorizontalScope())
            {
                var previousColor = GUI.color;
                GUI.color = stateColor;
                GUILayout.Label(stateLabel, GUILayout.Width(55));
                GUI.color = previousColor;

                GUILayout.Label(script.Type.Name, GUILayout.MinWidth(160));

                if (GUILayout.Button("Ping script", GUILayout.Width(85)))
                {
                    PingAsset(script.ScriptPath);
                }

                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(script.PrefabPath)))
                {
                    if (GUILayout.Button("Ping prefab", GUILayout.Width(85)))
                    {
                        PingAsset(script.PrefabPath);
                    }
                }
            }
        }
        #endregion

        #region Helpers

        private static bool IsPrefabOnly(ScriptEntry script)
        {
            return !script.IsPresentInScene && !string.IsNullOrEmpty(script.PrefabPath);
        }

        private bool PassesToggles(ScriptEntry script)
        {
            if (ignorePrefabOnly && IsPrefabOnly(script))
            {
                return false;
            }

            if (showOnlyMissing && script.IsPresentInScene)
            {
                return false;
            }

            return true;
        }

        private bool PassesSearch(ScriptEntry script)
        {
            return string.IsNullOrEmpty(searchFilter) || script.Type.Name.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool ShouldDrawRow(AssemblyModuleReport asmReport, ScriptEntry script)
        {
            if (!PassesToggles(script))
            {
                return false;
            }

            bool assemblyNameMatches = string.IsNullOrEmpty(searchFilter) || asmReport.AssemblyName.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;
            return assemblyNameMatches || PassesSearch(script);
        }

        private bool HasVisibleScript(AssemblyModuleReport asmReport)
        {
            return asmReport.Scripts.Any(script => ShouldDrawRow(asmReport, script));
        }

        private bool HasVisibleScript(SceneGroupReport sceneGroup)
        {
            return sceneGroup.Assemblies.Any(HasVisibleScript);
        }

        private static DefaultAsset LoadFolderAsset(string path)
        {
            return !string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path) ? AssetDatabase.LoadAssetAtPath<DefaultAsset>(path) : null;
        }

        private void SetRootFolder(DefaultAsset folderAsset)
        {
            if (folderAsset == null)
            {
                return;
            }

            string path = AssetDatabase.GetAssetPath(folderAsset);
            if (!AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            rootFolderAsset = folderAsset;
            rootFolder = path;
            EditorPrefs.SetString(RootFolderPrefKey, rootFolder);
        }

        private static void PingAsset(string path)
        {
            var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
            if (asset == null)
            {
                return;
            }

            EditorGUIUtility.PingObject(asset);
            Selection.activeObject = asset;
        }

        private bool GetFoldout(string key, bool defaultValue)
        {
            return foldoutStates.TryGetValue(key, out var value) ? value : defaultValue;
        }

        private void SetFoldout(string key, bool value)
        {
            foldoutStates[key] = value;
        }

        private void RunScan(bool deepScan)
        {
            if (deepScan && EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("Scene Auditor", "Deep Scan is not available in Play Mode.", "OK");
                return;
            }

            double start = EditorApplication.timeSinceStartup;

            try
            {
                report = SceneAuditorEngine.Scan(rootFolder, deepScan, (scenePath, progress) =>
                {
                    EditorUtility.DisplayProgressBar("Scene Auditor", $"Scanning {scenePath}", progress);
                });
            }
            catch (InvalidOperationException exception)
            {
                EditorUtility.DisplayDialog("Scene Auditor", exception.Message, "OK");
                return;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            lastScanWasDeep = deepScan;
            lastScanSeconds = EditorApplication.timeSinceStartup - start;
            Repaint();
        }
        #endregion
    }
}
