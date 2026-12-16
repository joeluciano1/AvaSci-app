using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Starts PatientModeEditorTest: Play mode in Main, patient mode as a test patient, "send a saved walk".
/// Unity -projectPath ... -executeMethod ResearchPatientModeTestRunner.Run -out &lt;result file&gt;
/// (not batchmode: the PDF's graph images are read off the screen). Editor only.
/// </summary>
public static class ResearchPatientModeTestRunner
{
    static string Arg(string name)
    {
        string[] a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }

    public static void Run()
    {
        var cfg = new PatientModeEditorTest.Config
        {
            loginName = "st.unner.ey",
            subjectId = "PreOp Test 2",
            userId = "e1b1c0bf-dbf4-432f-925f-a41ab58f7b85",
            group = "Pre-op",
            subGroup = "Varus",
            side = "R",
            resultPath = Arg("-out") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Desktop", "patientmode-test.txt"),
        };
        // No saved sign-in in the editor's prefs, so the app does not sign anyone in by itself.
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt(StringConstants.FIRSTTIMEAPPRUN, 1);
        PlayerPrefs.Save();
        File.WriteAllText(PatientModeEditorTest.FlagPath, JsonUtility.ToJson(cfg));
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        EditorApplication.EnterPlaymode();
    }
}
