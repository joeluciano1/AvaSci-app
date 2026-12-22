using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using LightBuzz.AvaSci.Measurements;
using LightBuzz.AvaSci.UI;
using LightBuzz.BodyTracking;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Networking;
using UnityEngine.UI;
using Color = UnityEngine.Color;

/// <summary>
/// Patient mode (Dr. Dundon's telehealth pre-op study, Dec 2026; ported from the Avasci Ai Pro app).
///
/// The clinic adds a patient who records at home (the server keeps a group and sub-group on the patient,
/// e.g. Pre-op / Varus). When that patient signs in, the server says PatientMode and the app shows one
/// guided task instead of the research app: record a short walk, which is measured and sent with no
/// questions. The server files it under the clinic's group, sub-group and doctor.
///
/// It drives the app's own capture path (the "New capture" button, the recorder's record button, the
/// playback that fills the measurements, ReferenceManager.UploadVideo), so the capture is the same as one
/// a clinician records. Its screens are a separate overlay canvas built here at runtime; nothing in the
/// scene is changed. While it runs, popups and the spoken tutorial are off (PopupManager, TTSTutorialHandler).
/// </summary>
public class PatientCaptureMode : MonoBehaviour
{
    public static PatientCaptureMode Instance { get; private set; }
    public static bool Active => Instance != null && Instance._active;

    private const string CreateNewButtonPath =
        "AppContainer/Body/Screen1 (Off)/ReportsSection/HeadingSection/HeadingImage/CreateNewSection/Button";
    private const string ConsentPath = "AppConsent";
    private const string GraphRecordingPath = "AppContainer/Body/Screen1 (Off)/GraphRecording (Off)";
    private const string CaptureBackPath = GraphRecordingPath + "/GaitMeasures/MainPanel/LightBuzzPanel/Header/Back";
    private const string GaitSectionName = "Gait Analysis Joints";
    private const string LastSentPref = "PatientMode.LastSent";
    // The normal (non-LiDAR) camera the patient or helper last picked on the aiming screen. LightBuzz only
    // numbers the cameras, so the back camera is found by looking, then remembered for next time.
    private const string CameraIndexPref = "PatientMode.CameraIndex";
    private const float SensorCountTimeout = 10f;

    // Test patients only (subject ID starting with "PreOp Test"): send a saved walk instead of recording one,
    // to check the measure-and-send path without walking. Research capture #726, Joe's own "Jl gait good".
    private const string TestSubjectPrefix = "PreOp Test";
    private const string SavedWalkUrl =
        "https://avascivideostorage.blob.core.windows.net/avascistoragecontainer/joeavascicom_-1778168408108639137652081087050.txt";
    private const string SavedWalkName = "research capture #726 (Jl gait good)";

    private const int CountdownSeconds = 10;
    private const float RecordSeconds = 20f;
    private const float FrameCheckTimeout = 20f;
    private const float InFrameHoldSeconds = 1f;
    private const float CameraTimeout = 30f;
    private const float LidarDecisionTimeout = 8f;
    private const float RecordStartTimeout = 10f;
    private const float RecordingSavedTimeout = 60f;
    private const float ReadingsTimeout = 150f;
    private const float OtherUploadTimeout = 120f;
    private const float UploadWaitSeconds = 300f;

    // Joints that must be seen for a walk to be measurable (feet are left out: their confidence drops at
    // the far end of a hallway even when the ankles are clear).
    private static readonly JointType[] FullBody =
    {
        JointType.Neck, JointType.ShoulderLeft, JointType.ShoulderRight,
        JointType.HipLeft, JointType.HipRight, JointType.KneeLeft, JointType.KneeRight,
        JointType.AnkleLeft, JointType.AnkleRight
    };

    private bool _active;
    private string _firstName = "";
    private string _loginName = "";
    private string _subjectId = "";
    private string _groupName = "";
    private string _subGroupName = "";
    private string _side; // "L", "R" or null
    private string _comment = "";

    private Coroutine _run;
    private string _recordedPath;
    private bool? _uploadOk;
    private string _uploadMessage;
    private AudioSource _audio;
    private AudioClip _beep, _beepLong;

    // ------------------------------------------------------------------ entry points

    public static void Begin(SignInResult r)
    {
        if (r == null) return;
        if (Instance == null)
        {
            var go = new GameObject("PatientCaptureMode");
            Instance = go.AddComponent<PatientCaptureMode>();
        }
        var p = Instance;
        p._active = true;
        p._loginName = !string.IsNullOrEmpty(r.LoginName) ? r.LoginName : r.UserName;
        p._subjectId = !string.IsNullOrEmpty(r.SubjectID) ? r.SubjectID : p._loginName;
        p._groupName = r.PatientGroupName ?? "";
        p._subGroupName = r.PatientSubGroupName ?? "";
        p._side = r.PatientAffectedSide == "L" || r.PatientAffectedSide == "R" ? r.PatientAffectedSide : null;
        p._firstName = FirstName(r.UserName);
        Debug.Log($"[PatientMode] begin: {p._loginName}, subject {p._subjectId}, {p._groupName}/{p._subGroupName}, side {p._side ?? "-"}");
        p.Restart(p.Home());
    }

    public static void End()
    {
        if (Instance != null)
        {
            Instance._active = false;
            Destroy(Instance.gameObject);
            Instance = null;
        }
    }

    /// <summary>The leg the upload's time-based readings are tagged with ("" when the clinic did not say).</summary>
    public string SelectedLeg => _side == "L" ? "Left Leg" : _side == "R" ? "Right Leg" : "";

#if UNITY_EDITOR
    /// <summary>Editor harness (PatientModeEditorTest): skip the camera in the saved-walk test.</summary>
    public static bool NoCameraForTest;
    public void RunSavedWalkTest() => Restart(SendSavedWalk());
#endif

    /// <summary>ReferenceManager hands a finished recording here instead of opening the save sheet.</summary>
    public void OnRecorded(string path)
    {
        _recordedPath = path;
    }

    /// <summary>The patient's own walk, under their own sign-in (AzureStorageManager.BuildBasicReportBody).</summary>
    public void FillReportBody(ReportRecordBody body)
    {
        body.CreatedBy = _loginName;
        body.UserName = _loginName;
        body.SubjectId = _subjectId;
        body.GroupName = _groupName;
        body.SubGroupName = _subGroupName;
        body.ReportDescription = "<b>Comment:</b>\n" + _comment;
        body.ReportId = 0;
    }

    private void OnEnable() { AzureStorageManager.UploadFinished += OnUploadFinished; }
    private void OnDisable() { AzureStorageManager.UploadFinished -= OnUploadFinished; }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (_ui != null) Destroy(_ui.gameObject);
    }

    private void OnUploadFinished(bool ok, string message)
    {
        _uploadOk = ok;
        _uploadMessage = message;
    }

    private void Restart(IEnumerator routine)
    {
        if (_run != null) StopCoroutine(_run);
        _run = StartCoroutine(routine);
    }

    // ------------------------------------------------------------------ flow

    private IEnumerator Home()
    {
        // Let the sign-in finish drawing the main screen, and any first-run consent clear.
        yield return null;
        yield return WaitForMainScreen();
        LeaveCaptureScreen();
        ShowHomePage();
    }

    /// <summary>The start page (separate from Home() so the screen check can draw it).</summary>
    private void ShowHomePage()
    {
        string last = PlayerPrefs.GetString(LastSentPref, "");
        var p = Ui.NewPage();
        Ui.Title(p, "Record your walk");
        Ui.Body(p, string.IsNullOrEmpty(_firstName)
            ? "Your care team asked for a short video of you walking. It takes about a minute."
            : $"Hi {_firstName}. Your care team asked for a short video of you walking. It takes about a minute.");
        Ui.Steps(p, new[]
        {
            "Find a clear, well-lit space where you can walk about 4 metres (13 feet) in a straight line.",
            "Ask someone to help: they hold the phone upright at about waist height, with the back camera pointing along your walking path. A phone stand or tripod also works.",
            "Wear the shoes you usually walk in.",
            "Tap Start. The camera opens: stand at the far end of your path, about 4 metres from the phone, facing it. Your helper moves the phone until the screen says your whole body is in view, then taps Ready.",
            "After a short countdown and a beep, walk towards the phone at your normal pace, turn around, and walk back. Keep walking until you hear two beeps.",
            "The video is sent to your care team automatically."
        });
        if (!string.IsNullOrEmpty(last)) Ui.Body(p, "Last walk sent: " + last, small: true);
        Ui.Button(p, "Start", true, () => Restart(Capture()));
        if (_subjectId.StartsWith(TestSubjectPrefix, StringComparison.OrdinalIgnoreCase))
            Ui.Button(p, "Test: send a saved walk", false, () => Restart(SendSavedWalk()));
        Ui.Button(p, "Sign out", false, SignOut);
        Ui.Show(p);
    }

    private IEnumerator Capture()
    {
        var rm = ReferenceManager.instance;
        _recordedPath = null;
        _uploadOk = null;

        Ui.Show(Ui.Message("Getting the camera ready", "One moment.", spinner: true));

        // Recording again from the thank-you or error screen: leave the last capture first, the way the
        // capture screen's own Back does, so the camera opens on a clean screen.
        if (LeaveCaptureScreen()) yield return new WaitForSecondsRealtime(0.6f);

        // 1. Which camera. LiDAR is always on the back, so use it when the phone has one. Count it here:
        //    the app counts sensors in the background when the capture screen first opens, and its own LiDAR
        //    switch looked after a fixed 2 s, so on a first capture it could miss the LiDAR (Joe, 18 Dec).
        int lidarCount = rm.LidarCount;
        if (lidarCount == 0)
        {
            var count = Task.Run(() => Sensor.Count(SensorType.LiDAR));
            float tc = Time.unscaledTime;
            while (!count.IsCompleted && Time.unscaledTime - tc < SensorCountTimeout) yield return null;
            if (count.IsCompleted && !count.IsFaulted) lidarCount = count.Result;
            if (lidarCount > 0) rm.LidarCount = lidarCount;
        }
        _usingLidar = lidarCount > 0;
        Debug.Log($"[PatientMode] LiDAR sensors: {lidarCount}");
        // Without LiDAR: the camera picked last time on the aiming screen (the back camera, we hope).
        var config = rm.videoRecordingView != null ? rm.videoRecordingView._configuration : null;
        if (!_usingLidar && config != null && config.SensorType == SensorType.Webcam)
            config.DeviceIndex = Mathf.Max(0, PlayerPrefs.GetInt(CameraIndexPref, 0));

        // 2. Open the capture screen through the app's own "New capture" button, then switch to LiDAR.
        if (!InvokeButton(CreateNewButtonPath))
        {
            Fail("The camera could not be opened.", "Please close the app, open it again and try once more.");
            yield break;
        }
        rm.isDone = true; // the app's own delayed LiDAR switch: patient mode decides the camera itself
        yield return null;
        if (_usingLidar && rm.sensorTypeDropDown != null && rm.sensorTypeDropDown.value != 1)
            rm.sensorTypeDropDown.value = 1; // opens the LiDAR sensor (SettingsView -> Main -> SwitchSensor)
        float t0 = Time.unscaledTime;
        yield return new WaitForSecondsRealtime(0.5f);

        // 2. The gait measurements, so the walk is measured the same way a clinic gait capture is.
        if (!SelectGaitMeasurements())
        {
            Fail("The walk measurements could not be set up.", "Please close the app, open it again and try once more.");
            yield break;
        }

        // 3. Wait for the camera.
        var view = rm.videoRecordingView;
        t0 = Time.unscaledTime;
        while (view == null || view.Sensor == null || !view.Sensor.IsOpen)
        {
            if (Time.unscaledTime - t0 > CameraTimeout)
            {
                Fail("The camera did not start.", "Check that the app is allowed to use the camera (Settings > Research Project AvaSci > Camera), then try again.");
                yield break;
            }
            yield return null;
            view = rm.videoRecordingView;
        }

        // 4. Aim the phone: the camera is live under this screen. Joe (18 Dec): a phone left on a shelf
        //    cannot be checked, so a helper (or the patient, with a stand) aims it and taps Ready.
        bool ready = false, cancelled = false;
        float nextStatus = 0f;
        TextMeshProUGUI status = null;
        GameObject aim = null;
        void ShowAim()
        {
            var buttons = new List<(string, bool, Action)> { ("Ready", true, () => ready = true) };
            if (!_usingLidar) buttons.Add(("Switch camera", false, SwitchCamera));
            buttons.Add(("Cancel", false, () => cancelled = true));
            aim = Ui.CameraCard("Aim the camera",
                "Stand at the far end of the walking path, about 4 metres away, facing the phone. Point the back camera at you so your whole body, head to feet, is on the screen.",
                buttons.ToArray(), out status);
            Ui.Show(aim);
        }
        ShowAim();
        while (!ready && !cancelled)
        {
            if (Time.unscaledTime >= nextStatus && status != null)
            {
                bool seen = FullBodyVisible();
                status.text = seen ? "Whole body in view. Tap Ready." : "Not in view yet: move the phone or step back.";
                status.color = seen ? new Color32(0x86, 0xEF, 0xAC, 0xFF) : new Color32(0xFD, 0xE6, 0x8A, 0xFF);
                nextStatus = Time.unscaledTime + 0.25f;
            }
            yield return null;
        }
        if (cancelled) { CancelCapture(); yield break; }
        if (!_usingLidar && config != null)
        {
            PlayerPrefs.SetInt(CameraIndexPref, config.DeviceIndex);
            PlayerPrefs.Save();
        }

        // 5. Countdown while the patient gets ready at the start point.
        for (int s = CountdownSeconds; s > 0; s--)
        {
            Ui.Show(Ui.Overlay(s.ToString(), "Get ready at your start point, about 4 metres from the phone, facing it.", "Cancel", CancelCapture));
            if (s <= 3) Beep(false);
            yield return new WaitForSecondsRealtime(1f);
        }

        // 6. Wait until the whole body is in view (up to FrameCheckTimeout, then record anyway so the care
        //    team still gets something; the result goes in the capture's notes).
        Ui.Show(Ui.Overlay("", "Step back until your whole body, head to feet, is in view.", "Cancel", CancelCapture));
        bool inFrame = false;
        float seenSince = -1f;
        t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < FrameCheckTimeout)
        {
            if (FullBodyVisible())
            {
                if (seenSince < 0) seenSince = Time.unscaledTime;
                if (Time.unscaledTime - seenSince >= InFrameHoldSeconds) { inFrame = true; break; }
            }
            else seenSince = -1f;
            yield return null;
        }

        // 7. Record for a fixed time: the patient is across the room and cannot reach the button.
        view.OnRecord_Click();
        t0 = Time.unscaledTime;
        while (!view.IsBusy)
        {
            if (Time.unscaledTime - t0 > RecordStartTimeout)
            {
                Fail("The recording did not start.", "Please try again.");
                yield break;
            }
            yield return null;
        }
        Beep(true);
        float started = Time.unscaledTime;
        while (Time.unscaledTime - started < RecordSeconds)
        {
            int left = Mathf.CeilToInt(RecordSeconds - (Time.unscaledTime - started));
            Ui.Show(Ui.Overlay(left.ToString(), "Recording. Walk towards the phone, turn around, and walk back.", null, null));
            yield return new WaitForSecondsRealtime(0.25f);
        }
        view.OnRecord_Click(); // stop
        Beep(false);
        yield return new WaitForSecondsRealtime(0.25f);
        Beep(false);

        // 7. The recorder saves, then the app plays the capture back to fill the measurements.
        Ui.Show(Ui.Message("Well done", "Preparing your walk. Please keep the app open.", spinner: true));
        t0 = Time.unscaledTime;
        while (_recordedPath == null)
        {
            if (Time.unscaledTime - t0 > RecordingSavedTimeout)
            {
                Fail("The recording could not be saved.", "Please try again.");
                yield break;
            }
            yield return null;
        }
        yield return MeasureAndSend(inFrame,
            "Patient self-capture (walk), recorded on the patient's own phone. Whole body in view at the start: "
            + (inFrame ? "yes" : "no") + ".");
    }

    /// <summary>Waits until the playback has filled every gait graph, then sends the walk.</summary>
    private IEnumerator MeasureAndSend(bool inFrame, string comment)
    {
        var rm = ReferenceManager.instance;
        // The AI Pro device test (26 Nov 2026) once recorded a tracked walk but timed out here with the
        // player at 0:00, so: keep the playback running, play it once more if a graph is still empty after
        // the first pass, and log what was missing either way.
        float t0 = Time.unscaledTime;
        float nextLog = 0f, nextNudge = Time.unscaledTime + 2f;
        bool replayed = false;
        // A full pass: the app's own counter (videoPlayingCount) only moves when a frame lands in the last 2%
        // of the video, which a short walk can skip (seen in the editor on a 6.4 s walk). So also count a pass
        // when the playback got near the end and then started again from the beginning.
        float furthest = 0f, last = 0f;
        bool wrapped = false;
        while (!((rm.videoPlayingCount >= 1 || wrapped) && rm.ButtonHandler != null && rm.ButtonHandler.HasReadingsForAllGraphs()))
        {
            var vp = rm.videoPlayerView != null ? rm.videoPlayerView.VideoPlayer : null;
            if (vp != null && vp.Duration.TotalSeconds > 0.5)
            {
                float f = (float)(vp.TimeElapsed.TotalSeconds / vp.Duration.TotalSeconds);
                if (furthest >= 0.85f && f < last - 0.5f) wrapped = true;
                furthest = Mathf.Max(furthest, f);
                last = f;
            }
            if (Time.unscaledTime - t0 > ReadingsTimeout)
            {
                LogPlayback("gave up");
                Fail("Your walk could not be measured.", "Please try again, with your whole body in view while you walk.");
                yield break;
            }
            if (Time.unscaledTime >= nextLog) { LogPlayback("waiting"); nextLog = Time.unscaledTime + 3f; }
            if (Time.unscaledTime >= nextNudge) { nextNudge = Time.unscaledTime + 2f; KeepPlaybackRunning(ref replayed, wrapped); }
            yield return null;
        }
        LogPlayback("ready");

        _comment = comment;
        yield return Send(inFrame);
    }

    /// <summary>
    /// Test patients only: downloads a saved walk and sends it through the same capture screen, measurements
    /// and upload as a recorded one (the way the app opens a saved capture for "Watch").
    /// </summary>
    private IEnumerator SendSavedWalk()
    {
        var rm = ReferenceManager.instance;
        _recordedPath = null;
        _uploadOk = null;
        Ui.Show(Ui.Message("Getting a saved walk", "Downloading a recorded walk to test with (about 40 MB).", spinner: true));
        if (LeaveCaptureScreen()) yield return new WaitForSecondsRealtime(0.6f);

        string json;
        using (var req = UnityWebRequest.Get(SavedWalkUrl))
        {
            req.timeout = 300;
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success)
            {
                Fail("The saved walk could not be downloaded.", req.error);
                yield break;
            }
            json = req.downloadHandler.text;
        }
        List<VideoSaveBody> files = null;
        try { files = JsonConvert.DeserializeObject<List<VideoSaveBody>>(json); }
        catch (Exception ex) { Debug.LogWarning("[PatientMode] saved walk: " + ex.Message); }
        if (files == null || files.Count == 0)
        {
            Fail("The saved walk could not be read.", "Please try again.");
            yield break;
        }
        Debug.Log($"[PatientMode] saved walk: {files.Count} files");

        // The same capture screen and gait measurements as a recording.
#if UNITY_EDITOR
        if (NoCameraForTest)
        {
            // Editor harness: what the New capture button does, minus opening the Mac's camera (show the
            // capture screen first, so its components exist, then reset it).
            var screen = FindOnCanvas(GraphRecordingPath);
            if (screen != null) screen.gameObject.SetActive(true);
            var reports = FindOnCanvas("AppContainer/Body/Screen1 (Off)/ReportsSection");
            if (reports != null) reports.gameObject.SetActive(false);
            yield return null;
            rm.userReportController.ReallyCreateNew();
        }
        else
#endif
        if (!InvokeButton(CreateNewButtonPath))
        {
            Fail("The capture screen could not be opened.", "Please close the app, open it again and try once more.");
            yield break;
        }
        float t0 = Time.unscaledTime;
        while (!rm.isDone && rm.sensorTypeDropDown != null && rm.sensorTypeDropDown.value != 1
               && Time.unscaledTime - t0 < LidarDecisionTimeout)
            yield return null;
        yield return new WaitForSecondsRealtime(0.5f);
        if (!SelectGaitMeasurements())
        {
            Fail("The walk measurements could not be set up.", "Please close the app, open it again and try once more.");
            yield break;
        }

        // Write the files into the recording folder and play them, as "Watch" does.
        Ui.Show(Ui.Message("Measuring the saved walk", "Please keep the app open.", spinner: true));
        rm.userReportController.CreateFileAndView(0, files, "", _loginName);
        _recordedPath = System.IO.Path.Combine(Application.persistentDataPath, "Video");
        yield return new WaitForSecondsRealtime(3f);
        yield return MeasureAndSend(true, "TEST: saved walk sent through patient mode (" + SavedWalkName + "), not a new recording.");
    }

    /// <summary>Uploads the recorded walk and shows the result. Also used by "Send again".</summary>
    private IEnumerator Send(bool inFrame)
    {
        var rm = ReferenceManager.instance;
        Ui.Show(Ui.Message("Sending your walk", "Please keep the app open until this finishes.", spinner: true));

        // A walk left unsent last time may still be going (it restarts by itself at sign-in).
        float t0 = Time.unscaledTime;
        while (rm.isUploadingVideo && Time.unscaledTime - t0 < OtherUploadTimeout) yield return null;

        _uploadOk = null;
        _uploadMessage = null;
        rm.UploadVideo(_recordedPath);
        t0 = Time.unscaledTime;
        while (_uploadOk == null)
        {
            if (Time.unscaledTime - t0 > UploadWaitSeconds)
            {
                // Slow or no internet. The upload carries on while the app is open, and a walk that did not
                // finish is sent again by itself the next time the app opens.
                var w = Ui.NewPage();
                Ui.Title(w, "Your walk is saved");
                Ui.Body(w, "It is still being sent. Please keep the app open, or open it again later while you are connected to Wi-Fi, and it will finish on its own.");
                Ui.Button(w, "Done", true, () => Restart(Home()));
                Ui.Show(w);
                yield break;
            }
            yield return null;
        }

        if (_uploadOk == true)
        {
            string when = DateTime.Now.ToString("d MMM yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            PlayerPrefs.SetString(LastSentPref, when);
            PlayerPrefs.Save();
            var p = Ui.NewPage();
            Ui.Title(p, "Thank you");
            Ui.Body(p, "Your walk was sent to your care team. You can close the app now.");
            if (!inFrame)
                Ui.Body(p, "The camera could not see your whole body the whole time. If your care team asks, record it again with the phone a little further away.", small: true);
            Ui.Button(p, "Done", true, () => Restart(Home()));
            Ui.Button(p, "Record again", false, () => Restart(Capture()));
            Ui.Show(p);
        }
        else
        {
            var p = Ui.NewPage();
            Ui.Title(p, "Your walk could not be sent");
            Ui.Body(p, string.IsNullOrEmpty(_uploadMessage) ? "Please check the internet connection and try again." : _uploadMessage);
            Ui.Button(p, "Send again", true, () => Restart(Send(inFrame)));
            Ui.Button(p, "Record again", false, () => Restart(Capture()));
            Ui.Button(p, "Back", false, () => Restart(Home()));
            Ui.Show(p);
        }
    }

    // Resumes a paused playback; starts it if it is not running yet, or once more after a full pass that
    // left a graph empty.
    private static void KeepPlaybackRunning(ref bool replayed, bool passDone)
    {
        var rm = ReferenceManager.instance;
        var pv = rm != null ? rm.videoPlayerView : null;
        var player = pv != null ? pv.VideoPlayer : null;
        if (pv == null || !pv.isActiveAndEnabled || player == null) return;
        if (player.IsPlaying && player.IsPaused)
        {
            pv.OnPausePlayback();
            Debug.Log("[PatientMode] playback was paused; resumed it");
        }
        else if (!player.IsPlaying && ((rm.videoPlayingCount == 0 && !passDone) || !replayed))
        {
            if (rm.videoPlayingCount >= 1 || passDone) replayed = true;
            pv.Play();
            Debug.Log($"[PatientMode] playback was not running (count {rm.videoPlayingCount}); started it");
        }
    }

    private static void LogPlayback(string what)
    {
        var rm = ReferenceManager.instance;
        if (rm == null) return;
        var pv = rm.videoPlayerView;
        var player = pv != null ? pv.VideoPlayer : null;
        string missing = rm.ButtonHandler != null ? string.Join(",", rm.ButtonHandler.MissingReadings()) : "?";
        string state = player == null
            ? "no player"
            : $"view={pv.isActiveAndEnabled} playing={player.IsPlaying} paused={player.IsPaused} " +
              $"t={player.TimeElapsed.TotalSeconds:0.0}/{player.Duration.TotalSeconds:0.0}";
        Debug.Log($"[PatientMode] {what}: count={rm.videoPlayingCount} graphs={rm.graphManagers.Count} {state} missing=[{missing}]");
    }

    private void Fail(string title, string body)
    {
        StopRecordingIfRunning();
        var p = Ui.NewPage();
        Ui.Title(p, title);
        Ui.Body(p, body);
        Ui.Button(p, "Try again", true, () => Restart(Capture()));
        Ui.Button(p, "Back", false, () => Restart(Home()));
        Ui.Show(p);
    }

    private bool _usingLidar;

    /// <summary>Aiming screen: next normal camera (front, back, ...). The choice is saved when Ready is tapped.</summary>
    private void SwitchCamera()
    {
        var view = ReferenceManager.instance != null ? ReferenceManager.instance.videoRecordingView : null;
        if (view == null || view.IsBusy) return;
        try
        {
            view.OnSwitch_Click();
            Debug.Log($"[PatientMode] switched camera to {view._configuration.DeviceIndex}");
        }
        catch (Exception ex) { Debug.LogWarning("[PatientMode] switch camera: " + ex.Message); }
    }

    private void CancelCapture()
    {
        StopRecordingIfRunning();
        Restart(Home());
    }

    private static void StopRecordingIfRunning()
    {
        var view = ReferenceManager.instance != null ? ReferenceManager.instance.videoRecordingView : null;
        if (view != null && view.IsBusy)
        {
            try { view.OnCancel_Click(); } catch (Exception ex) { Debug.LogWarning("[PatientMode] cancel: " + ex.Message); }
        }
    }

    private void SignOut()
    {
        var rm = ReferenceManager.instance;
        if (rm != null && rm.LoginManager != null)
        {
            _active = false;
            rm.LoginManager.Logout();
        }
    }

    // ------------------------------------------------------------------ app hooks

    private IEnumerator WaitForMainScreen()
    {
        var rm = ReferenceManager.instance;
        while (true)
        {
            var consent = FindOnCanvas(ConsentPath);
            bool consentOpen = consent != null && consent.gameObject.activeInHierarchy;
            bool signInOpen = rm != null && rm.SigninPanel != null && rm.SigninPanel.activeInHierarchy;
            if (rm != null && !consentOpen && !signInOpen) break;
            yield return new WaitForSecondsRealtime(0.2f);
        }
        yield return new WaitForSecondsRealtime(0.3f);
    }

    private static Transform FindOnCanvas(string path)
    {
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root.name != "Canvas") continue;
            var t = root.transform.Find(path);
            if (t != null) return t;
        }
        return null;
    }

    /// <summary>Closes the capture screen with its own Back button. True if it was open.</summary>
    private static bool LeaveCaptureScreen()
    {
        var gr = FindOnCanvas(GraphRecordingPath);
        if (gr == null || !gr.gameObject.activeInHierarchy) return false;
        var view = ReferenceManager.instance != null ? ReferenceManager.instance.videoRecordingView : null;
        if (view != null && view.IsBusy) return false;
        return InvokeButton(CaptureBackPath);
    }

    private static bool InvokeButton(string path)
    {
        var t = FindOnCanvas(path);
        var btn = t != null ? t.GetComponent<Button>() : null;
        if (btn == null)
        {
            Debug.LogError("[PatientMode] button not found: " + path);
            return false;
        }
        btn.onClick.Invoke();
        return true;
    }

    private static bool SelectGaitMeasurements()
    {
        var selector = ReferenceManager.instance.measurementSelector;
        if (selector == null) return false;
        Transform section = null;
        foreach (var t in selector.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == GaitSectionName && t.GetComponentInChildren<MeasurementToggle>(true) != null)
            {
                section = t;
                break;
            }
        }
        if (section == null)
        {
            Debug.LogError("[PatientMode] the gait measurement section was not found");
            return false;
        }
        foreach (var mt in section.GetComponentsInChildren<MeasurementToggle>(true))
        {
            var toggle = mt.GetComponent<Toggle>();
            if (toggle != null && !toggle.isOn) toggle.isOn = true;
        }
        Debug.Log($"[PatientMode] {selector.SelectedMeasurementCount} gait measurements selected");
        return selector.SelectedMeasurementCount > 0;
    }

    private static bool FullBodyVisible()
    {
        var rmm = ResearchMeasurementManager.instance;
        var body = rmm != null ? rmm.LightbuzzBody : null;
        if (body == null || body.Joints == null) return false;
        foreach (var type in FullBody)
        {
            if (!body.Joints.TryGetValue(type, out var joint) || joint == null) return false;
            if (joint.TrackingState == TrackingState.Inferred || joint.Confidence < 0.5f) return false;
        }
        return true;
    }

    private static string FirstName(string name)
    {
        // Patients added by a clinic get their email's first part as their name ("jsmith1975"), so only
        // greet by name when it looks like a real full name ("Maria Rossi").
        if (string.IsNullOrWhiteSpace(name) || !name.Trim().Contains(" ")) return "";
        string first = name.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)[0];
        if (first.Length == 0 || char.IsDigit(first[0])) return "";
        return char.ToUpperInvariant(first[0]) + first.Substring(1);
    }

    // ------------------------------------------------------------------ sound

    private void Beep(bool longTone)
    {
        if (_audio == null)
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _beep = Tone(880f, 0.18f);
            _beepLong = Tone(988f, 0.6f);
        }
        _audio.PlayOneShot(longTone ? _beepLong : _beep, 1f);
    }

    private static AudioClip Tone(float hz, float seconds)
    {
        const int rate = 44100;
        int n = Mathf.CeilToInt(rate * seconds);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float env = Mathf.Min(1f, i / (rate * 0.01f)) * Mathf.Min(1f, (n - i) / (rate * 0.03f));
            data[i] = Mathf.Sin(2f * Mathf.PI * hz * i / rate) * 0.6f * env;
        }
        var clip = AudioClip.Create("beep", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // ------------------------------------------------------------------ screens

    private RuntimeUi _ui;
    private RuntimeUi Ui => _ui != null ? _ui : (_ui = RuntimeUi.Create("PatientModeCanvas", 30000));
}
