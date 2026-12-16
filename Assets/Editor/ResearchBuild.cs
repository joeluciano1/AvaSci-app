using System;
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
        try
        {
            if (string.IsNullOrEmpty(n)) throw new ArgumentException("missing -buildNumber");
            string id = PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS);
            if (id != "com.avasci.researchproject") throw new InvalidOperationException("not the research identity: " + id);
            PlayerSettings.iOS.buildNumber = n;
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
        EditorApplication.Exit(code);
    }
}
