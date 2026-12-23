using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

/// <summary>
/// Batchmode iOS export of Research Project AvaSci (com.avasci.researchproject).
/// Unity -batchmode -quit -projectPath ... -executeMethod ResearchBuild.Export -out ~/Desktop/research-xcode -buildNumber 111
/// Writes a one-line result to "&lt;out&gt;.txt" next to the output folder. Exits 0 only on success.
/// BuildPlayer is called directly: EditorApplication.delayCall never fires while Unity is in the background.
/// </summary>
public static class ResearchBuild
{
    static readonly string[] Scenes = { "Assets/Scenes/Splash.unity", "Assets/Scenes/Main.unity" };

    static string Arg(string name)
    {
        string[] a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }

    public static void Export()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
        string output = Arg("-out") ?? Path.Combine(home, "Desktop", "research-xcode");
        string log = output.TrimEnd('/') + ".txt";
        string n = Arg("-buildNumber");
        int code = 1;
        var setAside = new List<(string from, string to)>();
        try
        {
            if (string.IsNullOrEmpty(n)) throw new ArgumentException("missing -buildNumber");
            string id = PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS);
            if (id != "com.avasci.researchproject") throw new InvalidOperationException("not the research identity: " + id);
            PlayerSettings.iOS.buildNumber = n;
            SetDesktopModelsAside(setAside);
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = output,
                target = BuildTarget.iOS,
                targetGroup = BuildTargetGroup.iOS,
                options = BuildOptions.None,
            });
            var s = report.summary;
            File.WriteAllText(log, $"{s.result}: {PlayerSettings.productName} {PlayerSettings.bundleVersion} ({PlayerSettings.iOS.buildNumber}), " +
                                   $"{id}, {s.totalErrors} errors, {s.totalTime.TotalSeconds:0}s, {s.totalSize / 1048576} MB\n");
            code = s.result == BuildResult.Succeeded ? 0 : 1;
        }
        catch (Exception e)
        {
            File.WriteAllText(log, "failed: " + e + "\n");
        }
        finally
        {
            PutBack(setAside);
        }
        EditorApplication.Exit(code);
    }

    /// <summary>
    /// The LightBuzz package keeps its Windows and Linux tracking models in a Resources folder, so Unity puts
    /// them into the iPhone app too: 158 MB of a 339 MB download (0.32 (116)). iOS has its own models inside
    /// lightbuzz_bodytracking.framework. They are moved aside for the export only and put back afterwards
    /// (Ehtisham, 23 Dec 2026). A "~" at the end hides a file or folder from Unity.
    /// Throws when Unity still sees the models, so a full-size build cannot pass for a small one.
    /// </summary>
    static void SetDesktopModelsAside(List<(string from, string to)> moved)
    {
        const string package = "Packages/com.lightbuzz.bodytracking";
        var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(package)
                   ?? throw new InvalidOperationException("LightBuzz package not found");
        string folder = Path.Combine(info.resolvedPath, "Runtime", "Resources", "LightBuzz");
        foreach (string os in new[] { "Windows", "Linux" })
        {
            string dir = Path.Combine(folder, os);
            if (Directory.Exists(dir)) { Directory.Move(dir, dir + "~"); moved.Add((dir + "~", dir)); }
            string meta = dir + ".meta";
            if (File.Exists(meta)) { File.Move(meta, meta + "~"); moved.Add((meta + "~", meta)); }
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach (string os in new[] { "Windows", "Linux" })
        {
            string asset = $"{package}/Runtime/Resources/LightBuzz/{os}/LightBuzz_Model_256x456_24.bytes";
            if (AssetDatabase.LoadMainAssetAtPath(asset) != null)
                throw new InvalidOperationException("Unity still sees " + asset);
        }
    }

    static void PutBack(List<(string from, string to)> moved)
    {
        foreach (var (from, to) in moved)
        {
            if (Directory.Exists(from)) Directory.Move(from, to);
            else if (File.Exists(from)) File.Move(from, to);
        }
        if (moved.Count > 0) AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
    }
}
