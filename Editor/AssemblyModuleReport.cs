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
using System.Collections.Generic;
using System.Linq;

namespace SceneAuditor
{
    /// <summary>
    /// Audit result for a single assembly definition (.asmdef): the scene it resolves to
    /// (its own, or inherited from the nearest ancestor folder that has one) and the
    /// MonoBehaviour-derived scripts it declares.
    /// </summary>
    internal sealed class AssemblyModuleReport
    {
        internal AssemblyModuleReport(string assemblyName, string asmdefPath, string scenePath, int levelsUpToScene, List<ScriptEntry> scripts)
        {
            AssemblyName = assemblyName;
            AsmdefPath = asmdefPath;
            ScenePath = scenePath;
            LevelsUpToScene = levelsUpToScene;
            Scripts = scripts;
        }

        internal string AssemblyName { get; }

        internal string AsmdefPath { get; }

        internal string ScenePath { get; }

        internal int LevelsUpToScene { get; }

        internal bool HasScene => ScenePath != null;

        internal bool HasOwnScene => LevelsUpToScene == 0;

        internal List<ScriptEntry> Scripts { get; }

        internal int PresentCount => Scripts.Count(script => script.IsPresentInScene);

        internal int MissingCount => Scripts.Count - PresentCount;
    }
}
