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
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SceneAuditor
{
    /// <summary>
    /// Engine-agnostic scan: for every assembly definition under a root folder, resolves the
    /// scene it "belongs" to (its own scene, or the nearest ancestor folder's scene) and checks
    /// whether the MonoBehaviour-derived scripts it declares are actually present in that scene.
    /// Works with plain Unity concepts only (.asmdef, .unity, MonoBehaviour, .prefab) so it has
    /// no dependency on any project-specific framework (UniFlux, PurrNet, etc.).
    /// </summary>
    internal static class SceneAuditorEngine
    {
        private const string AssetsRoot = "Assets";

        internal static List<SceneGroupReport> Scan(string rootFolder, bool deepScan, Action<string, float> onProgress = null)
        {
            if (deepScan && (EditorApplication.isCompiling || EditorApplication.isUpdating))
            {
                throw new InvalidOperationException("Deep Scan requires the editor to be idle. Wait for compilation/asset import to finish and try again.");
            }

            rootFolder = NormalizeFolder(rootFolder);

            var assemblyReports = new List<AssemblyModuleReport>();

            foreach (var assembly in CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies))
            {
                string asmdefPath = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.name);
                if (string.IsNullOrEmpty(asmdefPath))
                {
                    continue;
                }

                asmdefPath = asmdefPath.Replace('\\', '/');
                if (!asmdefPath.StartsWith(rootFolder, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var candidateScripts = FindMonoBehaviourCandidates(assembly.sourceFiles);
                if (candidateScripts.Count == 0)
                {
                    continue;
                }

                string asmdefFolder = Path.GetDirectoryName(asmdefPath)?.Replace('\\', '/');
                string scenePath = ResolveScene(asmdefFolder, out int levelsUp);

                assemblyReports.Add(new AssemblyModuleReport(assembly.name, asmdefPath, scenePath, levelsUp, candidateScripts));
            }

            var grouped = assemblyReports
                .GroupBy(report => report.ScenePath ?? string.Empty)
                .Select(group => new SceneGroupReport(group.Key, group.OrderBy(a => a.AssemblyName).ToList()))
                .OrderBy(group => group.ScenePath ?? string.Empty)
                .ToList();

            for (int i = 0; i < grouped.Count; i++)
            {
                var sceneGroup = grouped[i];
                if (sceneGroup.ScenePath == null)
                {
                    continue;
                }

                onProgress?.Invoke(sceneGroup.ScenePath, (float)i / Mathf.Max(1, grouped.Count));

                if (deepScan)
                {
                    ScanSceneDeep(sceneGroup);
                }
                else
                {
                    ScanSceneFast(sceneGroup);
                }

                foreach (var asmReport in sceneGroup.Assemblies)
                {
                    foreach (var script in asmReport.Scripts)
                    {
                        script.PrefabPath = FindAssociatedPrefab(script.ScriptPath, script.Type);
                    }
                }
            }

            return grouped;
        }

        private static List<ScriptEntry> FindMonoBehaviourCandidates(string[] sourceFiles)
        {
            var result = new List<ScriptEntry>();

            foreach (var file in sourceFiles)
            {
                string path = file.Replace('\\', '/');
                var monoScript = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                if (monoScript == null)
                {
                    continue;
                }

                var type = monoScript.GetClass();
                if (type == null || type.IsAbstract || type.IsGenericTypeDefinition)
                {
                    continue;
                }

                if (!typeof(MonoBehaviour).IsAssignableFrom(type))
                {
                    continue;
                }

                result.Add(new ScriptEntry(type, path));
            }

            return result;
        }

        private static string ResolveScene(string startFolder, out int levelsUp)
        {
            string folder = startFolder;
            levelsUp = 0;

            while (!string.IsNullOrEmpty(folder))
            {
                string[] sceneFiles;
                try
                {
                    sceneFiles = Directory.GetFiles(folder, "*.unity", SearchOption.TopDirectoryOnly);
                }
                catch (IOException)
                {
                    sceneFiles = Array.Empty<string>();
                }

                if (sceneFiles.Length > 0)
                {
                    string folderName = Path.GetFileName(folder);
                    string best = sceneFiles
                        .Select(f => f.Replace('\\', '/'))
                        .OrderByDescending(f => string.Equals(Path.GetFileNameWithoutExtension(f), folderName, StringComparison.OrdinalIgnoreCase))
                        .First();
                    return best;
                }

                if (string.Equals(folder, AssetsRoot, StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                folder = Path.GetDirectoryName(folder)?.Replace('\\', '/');
                levelsUp++;
            }

            levelsUp = -1;
            return null;
        }

        private static void ScanSceneFast(SceneGroupReport sceneGroup)
        {
            var dependencies = new HashSet<string>(AssetDatabase.GetDependencies(sceneGroup.ScenePath, true));

            foreach (var asmReport in sceneGroup.Assemblies)
            {
                foreach (var script in asmReport.Scripts)
                {
                    script.IsPresentInScene = dependencies.Contains(script.ScriptPath);
                }
            }
        }

        private static void ScanSceneDeep(SceneGroupReport sceneGroup)
        {
            var alreadyOpenScene = EditorSceneManager.GetSceneByPath(sceneGroup.ScenePath);
            bool wasAlreadyLoaded = alreadyOpenScene.IsValid() && alreadyOpenScene.isLoaded;
            Scene scene = wasAlreadyLoaded ? alreadyOpenScene : default;

            try
            {
                if (!wasAlreadyLoaded)
                {
                    scene = EditorSceneManager.OpenScene(sceneGroup.ScenePath, OpenSceneMode.Additive);
                }

                if (!scene.IsValid() || !scene.isLoaded)
                {
                    return;
                }

                var presentTypes = new HashSet<Type>();
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (component != null)
                        {
                            presentTypes.Add(component.GetType());
                        }
                    }
                }

                foreach (var asmReport in sceneGroup.Assemblies)
                {
                    foreach (var script in asmReport.Scripts)
                    {
                        script.IsPresentInScene = presentTypes.Contains(script.Type);
                    }
                }
            }
            finally
            {
                if (!wasAlreadyLoaded && scene.IsValid())
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static string FindAssociatedPrefab(string scriptPath, Type type)
        {
            string folder = Path.GetDirectoryName(scriptPath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(folder))
            {
                return null;
            }

            string sameName = $"{folder}/{type.Name}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(sameName) != null)
            {
                return sameName;
            }

            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.GetComponentInChildren(type, true) != null)
                {
                    return path;
                }
            }

            return null;
        }

        private static string NormalizeFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                return AssetsRoot;
            }

            return folder.Replace('\\', '/').TrimEnd('/');
        }
    }
}
