#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Editor-only harness (never in a build): runs patient mode's "send a saved walk" in Play mode as a test
/// patient, without signing in (uploads need no password), with the camera left off. Started by
/// ResearchPatientModeTestRunner.Run, which writes Temp/patientmode-test.json; writes the result next to it
/// and quits the editor.
/// </summary>
public class PatientModeEditorTest : MonoBehaviour
{
    public const string FlagPath = "Temp/patientmode-test.json";

    [Serializable]
    public class Config
    {
        public string loginName, subjectId, userId, group, subGroup, side, resultPath;
    }

    private Config _cfg;
    private bool? _ok;
    private string _message;
    private readonly List<string> _log = new List<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (!File.Exists(FlagPath)) return;
        var go = new GameObject("PatientModeEditorTest");
        var t = go.AddComponent<PatientModeEditorTest>();
        t._cfg = JsonUtility.FromJson<Config>(File.ReadAllText(FlagPath));
        File.Delete(FlagPath);
        DontDestroyOnLoad(go);
    }

    private void OnEnable()
    {
        Application.logMessageReceived += OnLog;
        AzureStorageManager.UploadFinished += OnUploadFinished;
    }

    private void OnDisable()
    {
        Application.logMessageReceived -= OnLog;
        AzureStorageManager.UploadFinished -= OnUploadFinished;
    }

    private void OnLog(string msg, string stack, LogType type)
    {
        if (msg.Contains("[PatientMode]") || msg.Contains("[Upload]") || type == LogType.Exception || type == LogType.Error)
            _log.Add($"{DateTime.Now:HH:mm:ss} {type} {msg}" + (type == LogType.Exception ? "\n" + stack : ""));
    }

    private void OnUploadFinished(bool ok, string message)
    {
        _ok = ok;
        _message = message;
    }

    private IEnumerator Start()
    {
        while (ReferenceManager.instance == null || ReferenceManager.instance.LoginManager == null) yield return null;
        yield return new WaitForSecondsRealtime(4f);
        var rm = ReferenceManager.instance;

        // What sign-in would have set for this patient (the server returns the same for a home patient).
        var r = new SignInResult
        {
            token = "", UserName = _cfg.loginName, LoginName = _cfg.loginName, Roles = new List<string>(),
            SubjectID = _cfg.subjectId, UserId = _cfg.userId, IsSubscribed = false, Receipt = "", SpecialMessage = "",
            patients = new List<Patient>(), clinics = new List<Clinic>(), doctors = new List<Doctor>(),
            PatientMode = true, PatientGroupName = _cfg.group, PatientSubGroupName = _cfg.subGroup, PatientAffectedSide = _cfg.side,
        };
        rm.LoginManager.signinResponse = new SignInResponse { result = r };
        var g = GeneralStaticManager.GlobalVar;
        g["UserName"] = _cfg.loginName; g["SubjectId"] = _cfg.subjectId; g["UserRoles"] = ""; g["UserAge"] = "";
        g["UserCountry"] = ""; g["UserGender"] = ""; g["UserID"] = _cfg.userId;
        rm.SigninPanel.SetActive(false);
        rm.Screen1.SetActive(true);

        PatientCaptureMode.NoCameraForTest = true;
        PatientCaptureMode.Begin(r);
        yield return new WaitForSecondsRealtime(3f);
        _log.Add($"{DateTime.Now:HH:mm:ss} harness: starting the saved-walk test");
        PatientCaptureMode.Instance.RunSavedWalkTest();

        float t0 = Time.realtimeSinceStartup;
        bool failedPage = false;
        while (_ok == null && Time.realtimeSinceStartup - t0 < 900f && !failedPage)
        {
            yield return new WaitForSecondsRealtime(1f);
            // Patient mode gave up (its "Try again" page is up) without any upload.
            failedPage = GameObject.Find("Button Try again") != null;
        }
        if (failedPage) _message = "patient mode showed its failure page";
        string outcome = _ok == null ? "TIMEOUT" : _ok == true ? "UPLOAD OK" : "UPLOAD FAILED: " + _message;
        File.WriteAllText(_cfg.resultPath, outcome + "\n" + string.Join("\n", _log) + "\n");
        yield return new WaitForSecondsRealtime(2f);
        // Exit straight from Play mode: delayCall does not fire while Unity is in the background.
        UnityEditor.EditorApplication.Exit(_ok == true ? 0 : 1);
    }
}
#endif
