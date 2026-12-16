using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DG.Tweening;
using LightBuzz.AvaSci;
using LightBuzz.AvaSci.Csv;
using LightBuzz.AvaSci.Measurements;
using LightBuzz.AvaSci.UI;
using LightBuzz.BodyTracking;
using LMNT;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Whisper.Samples;
using Plane = LightBuzz.BodyTracking.Plane;

public class ReferenceManager : MonoBehaviour
{
    public AppThemeChanger AppThemeChanger;
    public NotificationManager NotificationManager;
    public long? SelectedVideoID;
    public bool isProduction;
    public GameObject DebugButton;
    public TMP_Text AppVersion;
    public static ReferenceManager instance;
    public LoginManager LoginManager;
    public LoadingManager LoadingManager;
    public ProgressManager ProgressManager;
    public PopupManager PopupManager;
    public ForgetPasswordManager forgetPasswordManager;
    public GameObject SigninPanel;
    public GameObject SignupPanel;
    public ParentChangerDropDown CountryParentDropDown;
    public TMP_Text UsernameText;

    public List<GraphManager> graphManagers = new List<GraphManager>();
    public GraphManager GraphmanagerPrefab;
    public TMP_Dropdown ListOfJointsDropDown;
    public GraphMinimizer GraphMinimizer;
    public Dropdown sensorTypeDropDown;
    public int LidarCount;

    public List<Angle2D> AnglesAdded = new List<Angle2D>();
    public ButtonHandler ButtonHandler;
    public CommentQuestionnaire commentQuestionnaire;
    
    /// <summary>
    /// Screens
    /// </summary>
    ///
    public GameObject Screen1;

    public Main LightBuzzMain;

    [HideInInspector]
    public bool videoRecorded;

    [HideInInspector]
    public string recorderPath;

    /// <summary>
    /// settings
    /// </summary>
    public Toggle SettingToggle;
    public RectTransform SettingsPanel;
    public UiManager uiManager;
    public AzureStorageManager azureStorageManager;
    public GameObject VideoPlayerView;
    public Text TotalVideoTime;
    public GameObject IAPPAnel;
    public IAPManager iAPManager;
    public VideoPlayerView videoPlayerView;
    public VideoRecordingView videoRecordingView;

    public Image UploadingImage;
    public Transform UploaderAnimation;

    public VideoViewSlider videoSlider;
    public Transform RightSideContents;
    public Transform LeftSideContents;
    public Canvas canvas;
    public Transform LightBuzzPanel;
    public Dropdown OptimizationModeDropDown;

    public bool isDone;
    public bool isShowingRecording;

    public MeasurementSelector measurementSelector;
    public GameObject VideoPlayButton;
    public PlayButton LightBuzzVideoPlayerButton;
    public float Timer;
    bool timerStarted;
    Coroutine coroutine;

    public Dictionary<string, float> maxAngleAtFootStrikingTime = new Dictionary<string, float>();
    public Dictionary<string, float> maxDistanceAtFootStrikingTime =
        new Dictionary<string, float>();
    public List<HeelPressDetectionBody> heelPressDetectionBodies =
        new List<HeelPressDetectionBody>();
    public List<StandingDetectionBody> standingDetectionBodies = new List<StandingDetectionBody>();
    public Dictionary<string, float> AngleAtFootStrikingTime = new Dictionary<string, float>();
    public Dictionary<string, float> DistanceAtFootStrikingTime = new Dictionary<string, float>();
    public Dictionary<string, float> KneeAbductionAtFootStrikingTime =
        new Dictionary<string, float>();
    public Dictionary<string, float> PelvisAngleAtFootStrikingTime =
        new Dictionary<string, float>();
    public Dictionary<string, float> AnkleAbductionAtFootStrikingTime =
        new Dictionary<string, float>();
    public Dictionary<string, float> VarusValgusAtFootStrikingTime =
        new Dictionary<string, float>();
    public Dictionary<string, float> StrideLengthAtFootStrikingTime = 
        new Dictionary<string, float>();
    public AngleManager angleManager;
    public Text TimeElapsedLightBuzz;

    public bool ResearchMode;
    // [HideInInspector]
    public Angle2D LeftDistance;
    public TTSTutorialHandler TTSTutorialHandler;
    // [HideInInspector]
    public Angle2D LeftAngleDifference;

    // [HideInInspector]
    public Angle2D RightDistance;

    // [HideInInspector]
    public Angle2D RightAngleDifference;
    VarusValgusNotifier varusValgusNotifierLeft;
    VarusValgusNotifier varusValgusNotifierRight;
    public VarusValgusNotifier varusValgusNotifierPrefab;
    public int videoPlayingCount;
    public bool placeHeelDetectionValues;

    public UserReportController userReportController;
    public TMP_InputField EmailChangePass;
    public TMP_InputField NewPassChangePass;
    public GameObject ChangePassSection;
    public GameObject ChangePassButton;
    public GameObject AddNewPatientButton;
    public CreatePatientQuestionnaire createPatientQuestionnaire;
    public GameObject clinicsButton;
    public ReportSectionManager reportSectionManager;
    public List<UIDragger> UIDraggers=new List<UIDragger>();
    public StreamingSampleMic StreamingSampleMic;
    public bool ignoreLowConfidenceJoints;
    public LightBuzz_BodyTracking_RealSense lightBuzz_BodyTracking_RealSenseForConfigRef;
    public Toggle DepthModeToggle;
    public LightBuzzViewer lightBuzzViewer;
    public List<GameObject> SkeletonHidingPanels = new List<GameObject>();
    public ChatGPTHandler chatGPTHandler;
    public Plane ChestRotationPlane = Plane.Coronal;
    public Plane XiphoidRotationPlane = Plane.Coronal;
    public Plane WaistRotationPlane = Plane.Coronal;
    public Plane PelvisRotationPlane = Plane.Coronal;
    public string linkToPortal;
    public CopyToSubGroupPanel CopyToSubGroupPanel;
    public UserConsentPanel UserUploadLegConsentPanel;
    public void SetDepthMode(bool value)
    {
        if (value)
        {
            lightBuzzViewer.Visualization = FrameVisualization.Depth;
            videoRecordingView._recordDepthData = true;
            videoRecordingView._recordColorData = false;
        }
        else
        {
            lightBuzzViewer.Visualization = FrameVisualization.Color;
            videoRecordingView._recordDepthData = false;
            videoRecordingView._recordColorData = true;
        }
    }
    private void Awake()
    {
        instance = this;
        if (userReportController.webGLBuild)
        {
            return;
        }
        AppVersion.text = isProduction ? "" : $"version:{Application.version}";
        if (isProduction)
        {
            AppVersion.transform.parent.gameObject.SetActive(false);
        }
        if (isProduction)
        {
            DebugButton.SetActive(false);
        }
        // Remember the camera picked in the menu, so LiDAR stays off for someone who chose the normal camera.
        if (sensorTypeDropDown != null)
            sensorTypeDropDown.onValueChanged.AddListener(v => { PlayerPrefs.SetInt(PreferLidarPref, v == 1 ? 1 : 0); PlayerPrefs.Save(); });
    }

    /// <summary>PlayerPrefs key: 1 (default) = use LiDAR when the device has it, 0 = the user picked the normal camera.</summary>
    public const string PreferLidarPref = "PreferLidar";

    public void CleareVarusValgus(bool value = false)
    {
        if (!value)
        {
            varusValgusNotifierLeft?.gameObject.SetActive(false);
            varusValgusNotifierRight?.gameObject.SetActive(false);
        }
    }

    public async void SwitchToLidar()
    {
        if (sensorTypeDropDown.value != 1 && !isDone && !isShowingRecording)
        {
            LoadingManager.Show("Setting Up Lidar Camera Please Wait...");
            await System.Threading.Tasks.Task.Delay(2000);
            // LiDAR turns on by itself on devices that have it (Dr. Dundon's team asked, Dec 2026),
            // instead of asking every time. Choosing the normal camera in the menu is remembered.
            if (LidarCount != 0 && PlayerPrefs.GetInt(PreferLidarPref, 1) == 1)
            {
                sensorTypeDropDown.value = 1;
            }
            isDone = true;
            LoadingManager.Hide();
        }
    }

    public void SkipToVideo(float sliderValue)
    {
        videoPlayerView.OnSliderHandle();

        videoSlider.value = sliderValue;
        videoSlider.onValueChanged.Invoke(sliderValue);
        videoPlayerView.OnSliderHandle();
    }

    public void GenerateGraph(MeasurementType measurementType)
    {
        List<string> jointTypes = new List<string>();
        List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>();
        jointTypes = Enum.GetNames(typeof(MeasurementType)).ToList();
        foreach (var item in jointTypes)
        {
            if (
                Enum.GetName(typeof(MeasurementType), measurementType) == item
                && !ListOfJointsDropDown.options.Any(x => x.text == item)
            )
            {
                TMP_Dropdown.OptionData optionData = new TMP_Dropdown.OptionData() { text = item };
                options.Add(optionData);
            }
        }
        ListOfJointsDropDown.AddOptions(options);
    }

    public void ClearGraphs()
    {
        ListOfJointsDropDown.ClearOptions();
        graphManagers.ForEach(x => Destroy(x.gameObject));
        graphManagers.Clear();

        ListOfJointsDropDown.options.Add(
            new TMP_Dropdown.OptionData() { text = "Select graph type..." }
        );
    }

    public void DisableAllGraphs()
    {
        measurementSelector._mainToggles.ToList().ForEach(x => x.isOn = false);
    }

    public void OpenSettings(bool value)
    {
        if (value)
        {
            // SettingToggle.interactable = false;
            SettingToggle.GetComponent<Image>().color = UnityEngine.Color.gray;
            SettingsPanel.DOAnchorPosX(10000, 0f);
            SettingsPanel.DOAnchorPosX(0, 0.5f).OnComplete(() => SettingToggle.interactable = true);
            SettingsPanel.gameObject.SetActive(true);
        }
        else
        {
            SettingsPanel
                .DOAnchorPosX(1000, 0.5f)
                .OnComplete(() =>
                {
                    SettingToggle.interactable = true;
                    SettingsPanel.gameObject.SetActive(false);
                    SettingToggle.GetComponent<Image>().color = UnityEngine.Color.white;
                });
        }
    }

    public void StopAllGraphs()
    {
        graphManagers.ForEach(x => x.MySineWave.isReading = false);
    }

    public void UnpauseAllGraphs()
    {
        graphManagers.ForEach(x => x.MySineWave.Start());
    }

    bool ready;

    public async void PlayAllGraphs()
    {
        graphManagers.ForEach(x => x.MySineWave.isReading = false);
        if (!VideoPlayerView.activeSelf)
        {
            return;
        }
        while (
            !VideoPlayButton.activeSelf
            || graphManagers.Count == 0
            || graphManagers.Any(x =>
                x.MySineWave.graphChart.DataSource.GetMaxXValue()
                < TimeSpan
                    .ParseExact(TotalVideoTime.text, "mm':'ss", CultureInfo.InvariantCulture)
                    .Duration()
                    .TotalSeconds
            )
        )
        {
            if (graphManagers.Count != 0)
            {
                // Debug.Log(graphManagers[0].MySineWave.graphChart.DataSource.GetMaxXValue());
                // Debug.Log(TimeSpan.ParseExact(TotalVideoTime.text, "mm':'ss", CultureInfo.InvariantCulture).Duration().TotalSeconds);
            }
            // else
            // {
            //     Debug.Log("Count is zero");
            // }
            await Task.Delay(100);
        }

        graphManagers.ForEach(x =>
        {
            x.MySineWave.isReading = false;
            x.MySineWave.graphChart.AutoScrollHorizontally = false;
        });
    }

    bool reachedEnd;

    public void OnVideoScrolled(float value)
    {
        // if(videoPlayerView.VideoPlayer.IsPaused){

        // }
        // if(placeHeelDetectionValues)
        // {
        // 	HeelPressDetectionBody videoAtSavedValue = heelPressDetectionBodies.FirstOrDefault(x => x.TimeOfHeelPressed == videoPlayerView.VideoPlayer.TimeElapsed.TotalSeconds.ToString());
        // 	ResearchMeasurementManager.instance.PutGaitValuesInDetectedTime(videoAtSavedValue);
        // }
        if (
            (bool)(ResearchMeasurementManager.instance?.isStarted)
            && angleManager._angles.ContainsKey(MeasurementType.HipKneeLeftDistance)
        )
        {
            if (ShouldHideSkeleton)
            {
                skeletonManager.Toggle(false);
                angleManager
                    ._angles[MeasurementType.HipKneeLeftDistance]
                    .gameObject.GetComponentInChildren<LineRenderer>()
                    .enabled = false;
                angleManager
                    ._angles[MeasurementType.HipKneeRightDistance]
                    .gameObject.GetComponentInChildren<LineRenderer>()
                    .enabled = false;
                angleManager
                    ._angles[MeasurementType.VarusValgusLeftAngleDistance]
                    .gameObject.GetComponentInChildren<LineRenderer>()
                    .enabled = false;
                angleManager
                    ._angles[MeasurementType.VarusValgusRightAngleDistance]
                    .gameObject.GetComponentInChildren<LineRenderer>()
                    .enabled = false;
            }
            else if (!ShouldHideSkeleton)
            {
                skeletonManager.Toggle(true);
                angleManager
                    ._angles[MeasurementType.HipKneeLeftDistance]
                    .gameObject.GetComponentInChildren<LineRenderer>()
                    .enabled = true;
                angleManager
                    ._angles[MeasurementType.HipKneeRightDistance]
                    .gameObject.GetComponentInChildren<LineRenderer>()
                    .enabled = true;
                angleManager
                    ._angles[MeasurementType.VarusValgusLeftAngleDistance]
                    .gameObject.GetComponentInChildren<LineRenderer>()
                    .enabled = true;
                angleManager
                    ._angles[MeasurementType.VarusValgusRightAngleDistance]
                    .gameObject.GetComponentInChildren<LineRenderer>()
                    .enabled = true;
            }
        }
        if (value.ToString("0.0") == "0.0")
        {
            if (ResearchMeasurementManager.instance.footOnGroundPosition != null)
            {
                ResearchMeasurementManager.instance.ClearFootOnGroundPosition();
            }
        }
        if (ResearchMeasurementManager.instance.processingNotifier.gameObject.activeSelf)
        {
            ResearchMeasurementManager.instance.processingNotifier.LoadingFill.fillAmount = value;
        }
        if (Math.Abs(1 - value) <= 0.02f && !reachedEnd)
        {
            videoPlayingCount += 1;
            ResearchMeasurementManager.instance.firstStepIgnored = false;
            reachedEnd = true;
        }
        else if (Math.Abs(1 - value) > 0.05f && reachedEnd)
        {
            reachedEnd = false;
        }
        // Debug.Log(videoPlayerView.VideoPlayer.TimeElapsed.TotalSeconds + "/" + videoPlayerView.VideoPlayer.Duration.TotalSeconds);
        graphManagers.ForEach(x =>
        {
            if (
                (
                    videoPlayerView.VideoPlayer.Duration.TotalSeconds
                    - videoPlayerView.VideoPlayer.TimeElapsed.TotalSeconds
                ) < 0.2f
            )
            {
                if (!x.MySineWave.isVideoDoneLoading)
                {
                    x.MySineWave.isVideoDoneLoading = true;
                    x.MySineWave.LoadingScreen.SetActive(false);
                }
            }

            x.MySineWave.isReading = false;
            x.MySineWave.graphChart.AutoScrollHorizontally = false;
            x.MySineWave.SetReadingValue(
                (float)videoPlayerView.VideoPlayer.TimeElapsed.TotalSeconds
            );
        });

        graphManagers.ForEach(x =>
        {
            if (!x.MySineWave.isReading)
            {
                x.MySineWave.graphChart.HorizontalScrolling = videoPlayerView
                    .VideoPlayer
                    .TimeElapsed
                    .TotalSeconds;
            }
        });

        // }
    }

    public void ClearAllGraphs() // we clear the graphs when a new recording is started
    {
        graphManagers.ForEach(x =>
        {
            x.MySineWave.Start();
            x.MySineWave.graphChart.AutoScrollHorizontally = true;
        });
        graphManagers.ForEach(x => x.MySineWave.graphChart.DataSource.Clear());
    }

    private void LateUpdate()
    {
        if (userReportController.webGLBuild)
        {
            return;
        }
        if (videoPlayerView.gameObject.activeSelf)
            TimeElapsedLightBuzz.text = videoPlayerView.VideoPlayer.TimeElapsed.ToString(
                @"mm\:ss\:fff"
            );
    }

    private void Update()
    {
        if (videoRecorded && PatientCaptureMode.Active)
        {
            // Patient mode: no save sheet; patient mode measures and uploads the walk itself.
            videoRecorded = false;
            PatientCaptureMode.Instance.OnRecorded(recorderPath);
            return;
        }
        if (videoRecorded)
        {
            if (!string.IsNullOrEmpty(GeneralStaticManager.GlobalVar["SubjectId"]))
            {
                // commentQuestionnaire.PatientIdInputField.text = GeneralStaticManager.GlobalVar["SubjectId"];
                commentQuestionnaire.PatientsDropDown.interactable = false;
            }
            commentQuestionnaire.AskToUpload(recorderPath);
            videoRecorded = false;
        }
    }

    public void AskToUploadVideo(string path)
    {
        PopupManager.Show(
            "Save Video?",
            "Would you like the video to be saved to be viewed Later?",
            noButtonName:"No",
            okPressed: () => UploadVideo(path)
            
        );
    }

    public async void UploadVideo(string path)
    {
        await UploadVideoInternal(path, null);
    }

    /// <summary>
    /// Retry-aware entry point. Pass a previously-saved ReportRecordBody to preserve the original
    /// user intent (patient, comment, group, joint readings) when retrying a failed upload.
    /// </summary>
    public async void UploadVideoWithSavedBody(string path, ReportRecordBody savedBody)
    {
        await UploadVideoInternal(path, savedBody);
    }

    private async Task UploadVideoInternal(string path, ReportRecordBody preBuiltBody)
    {
        // Prevent concurrent uploads — each upload needs exclusive use of the marker file
        // and PostReport flow. Two simultaneous uploads would overwrite each other's markers
        // and cause the "first" upload's data to be lost on any subsequent crash recovery.
        if (isUploadingVideo)
        {
            PopupManager.Show("Upload In Progress",
                "Another recording is already being uploaded. Please wait for it to finish before starting a new upload.");
            AzureStorageManager.RaiseUploadFinished(false, "Another recording is still being sent. Please wait a moment and try again.");
            return;
        }
        try
        {
            var directory = new DirectoryInfo(path);
            var myFiles = directory.GetFiles().ToList();
            if (graphManagers.Count != 0)
            {
                azureStorageManager.reportURL = "Report Is In Video URL";
                ButtonHandler.dontHidePDF = true;
                ButtonHandler.CaptureRectTransform();
                await Task.Delay(1000);
                // The graph screenshots take a frame or two per graph; wait for the PDF instead of
                // assuming one second was enough (up to 30 s).
                for (int waited = 0; ButtonHandler.CapturingGraphs && waited < 30000; waited += 100)
                    await Task.Delay(100);
                var secondDirectory = new DirectoryInfo(Application.persistentDataPath);
                FileInfo reportFile = secondDirectory
                    .GetFiles()
                    .FirstOrDefault(x => x.Name == "Sample.pdf");
                if (reportFile != null)
                    myFiles.Add(reportFile);
            }
            List<VideoSaveBody> videoSaveBodies = new List<VideoSaveBody>();
            foreach (var myFile in myFiles)
            {
                using (FileStream fs = myFile.OpenRead())
                {
                    byte[] bytes;
                    using (var memoryStream = new MemoryStream())
                    {
                        fs.CopyTo(memoryStream);
                        bytes = memoryStream.ToArray();
                    }

                    string base64 = Convert.ToBase64String(bytes);
                    VideoSaveBody videoSaveBody = new VideoSaveBody()
                    {
                        FileName = myFile.Name,
                        FileData = base64
                    };
                    videoSaveBodies.Add(videoSaveBody);
                }
            }
            string json = JsonConvert.SerializeObject(videoSaveBodies);

            // Capture metadata ONCE — this is what will be posted both on first attempt AND any retry.
            // Prefer an existing pre-built body (from marker recovery) so retries use the original intent.
            ReportRecordBody bodyToUse = preBuiltBody ?? azureStorageManager.BuildBasicReportBody();
            string bodyJson = JsonConvert.SerializeObject(bodyToUse);

            // Save upload marker to disk with recording path AND pre-built body
            SaveUploadMarker(path, "uploading", bodyJson);

            isUploadingVideo = true;
            persistantCount = 1;
            uploadVideoEvent.RemoveAllListeners();
            uploadVideoEvent.AddListener(()=> azureStorageManager.UploadVideo(json, $"{GeneralStaticManager.GlobalVar["UserName"]}_"));
            uploadVideoEvent.Invoke();
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Upload] Failed to prepare video for upload: {ex}");
            PopupManager.Show("Upload Failed",
                $"Could not prepare the recording for upload.\n\nError: {ex.Message}");
            isUploadingVideo = false;
            persistantCount = 0;
            AzureStorageManager.RaiseUploadFinished(false, "The recording could not be prepared for sending.");
        }
    }

    /// <summary>
    /// Reads the saved ReportRecordBody from the upload marker. Returns null if no marker exists
    /// or it contains no body. Used by UploadTextCallback so PostReport uses the data the user
    /// intended at upload time, not whatever the UI reflects by the time the callback fires.
    /// </summary>
    public static ReportRecordBody LoadSavedReportBody()
    {
        string markerPath = Path.Combine(Application.persistentDataPath, "pending_upload.json");
        if (!File.Exists(markerPath)) return null;
        try
        {
            string markerJson = File.ReadAllText(markerPath);
            var marker = JsonConvert.DeserializeObject<Dictionary<string, string>>(markerJson);
            if (marker == null || !marker.ContainsKey("postReportJson")) return null;
            string bodyJson = marker["postReportJson"];
            if (string.IsNullOrEmpty(bodyJson)) return null;
            return JsonConvert.DeserializeObject<ReportRecordBody>(bodyJson);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Upload] Failed to load saved ReportRecordBody: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Saves upload progress marker to disk for crash recovery.
    /// state = "uploading": video files being sent to Azure (recordingPath required)
    /// state = "posting": Azure done, PostReport in progress (postReportJson required)
    /// </summary>
    public static void SaveUploadMarker(string recordingPath, string state = "uploading", string postReportJson = null)
    {
        try
        {
            string markerPath = Path.Combine(Application.persistentDataPath, "pending_upload.json");
            var marker = new Dictionary<string, string>
            {
                { "state", state },
                { "recordingPath", recordingPath ?? "" },
                { "postReportJson", postReportJson ?? "" },
                { "timestamp", DateTime.UtcNow.ToString("o") }
            };
            File.WriteAllText(markerPath, JsonConvert.SerializeObject(marker));
            Debug.Log($"[Upload] Saved upload marker — state: {state}");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Upload] Failed to save upload marker: {ex.Message}");
        }
    }

    public void CheckForPendingUpload()
    {
        string markerPath = Path.Combine(Application.persistentDataPath, "pending_upload.json");
        if (!File.Exists(markerPath)) return;

        try
        {
            var markerInfo = new FileInfo(markerPath);
            // Discard stale markers older than 24 hours
            if ((DateTime.UtcNow - markerInfo.LastWriteTimeUtc).TotalHours > 24)
            {
                File.Delete(markerPath);
                Debug.Log("[Upload] Deleted stale upload marker (>24h old)");
                return;
            }

            string markerJson = File.ReadAllText(markerPath);
            var marker = JsonConvert.DeserializeObject<Dictionary<string, string>>(markerJson);
            if (marker == null)
            {
                File.Delete(markerPath);
                return;
            }

            string state = marker.ContainsKey("state") ? marker["state"] : "uploading";
            string postReportJson = marker.ContainsKey("postReportJson") ? marker["postReportJson"] : "";
            string savedRecordingPath = marker.ContainsKey("recordingPath") ? marker["recordingPath"] : "";

            if (state == "posting" && !string.IsNullOrEmpty(postReportJson))
            {
                // Azure upload was done, only PostReport failed — we can fully auto-retry
                AskOrRetryByItself("Previous Upload Incomplete",
                    "Your recording was uploaded to the cloud but the report record was not saved. Would you like to save it now?",
                    noButtonName: "Discard",
                    okPressed: () =>
                    {
                        PopupManager.Show("Saving Report", "Saving your report record to the database...");
                        APIHandler.instance.Post("UserReport/PostReport", postReportJson, onSuccess: (response) =>
                        {
                            ResponseWithNoObject responseWithNoObject = JsonConvert.DeserializeObject<ResponseWithNoObject>(response);
                            if (responseWithNoObject.isSuccess)
                            {
                                File.Delete(markerPath);
                                PopupManager.Show("Upload Complete",
                                    "Your previous recording has been saved successfully! Would you like to fetch the latest data?",
                                    "No",
                                    okPressed: () =>
                                    {
                                        userReportController.DeleteUserReportJsonLocally();
                                    },
                                    yesButtonName: "Fetch Data");
                            }
                            else if (responseWithNoObject.isError)
                            {
                                string reasons = "";
                                foreach (var item in responseWithNoObject.serviceErrors)
                                    reasons += $"\n {item.code} {item.description}";
                                PopupManager.Show("Save Failed", $"Could not save the report record (server rejected).\nReasons: {reasons}");
                                // Server explicitly rejected — retrying with same data will fail. Delete marker.
                                if (File.Exists(markerPath)) File.Delete(markerPath);
                            }
                        }, onError: (err) =>
                        {
                            PopupManager.Show("Save Failed", $"Could not save the report record.\nError: {err}\n\nYour data is preserved and will be retried on next launch.");
                            // Network/transient error — keep marker so user can retry on next launch
                        });
                    },
                    yesButtonName: "Save Now",
                    noPressed: () =>
                    {
                        File.Delete(markerPath);
                        PopupManager.ShowToast("Previous upload discarded");
                    });
            }
            else if (state == "uploading" && !string.IsNullOrEmpty(savedRecordingPath) && Directory.Exists(savedRecordingPath))
            {
                // Check if recording files still exist
                var recordingDir = new DirectoryInfo(savedRecordingPath);
                var files = recordingDir.GetFiles();
                if (files.Length == 0 || !files.Any(f => f.Extension == ".body" || f.Extension == ".color"))
                {
                    // Recording files are gone — nothing to retry
                    File.Delete(markerPath);
                    Debug.Log("[Upload] Upload marker points to empty recording directory, discarding");
                    PopupManager.Show("Upload Cannot Be Recovered",
                        "A previous recording upload didn't complete and the recording files are no longer available. The recording has been lost.",
                        noButtonName: "",
                        yesButtonName: "OK");
                    return;
                }

                // Load the saved ReportRecordBody from the marker so we reuse the user's original
                // upload-time metadata (patient, comment, etc.) on retry instead of re-reading UI.
                ReportRecordBody savedBody = null;
                try
                {
                    string savedBodyJson = marker.ContainsKey("postReportJson") ? marker["postReportJson"] : "";
                    if (!string.IsNullOrEmpty(savedBodyJson))
                        savedBody = JsonConvert.DeserializeObject<ReportRecordBody>(savedBodyJson);
                }
                catch (Exception bodyEx)
                {
                    Debug.LogWarning($"[Upload] Failed to parse saved body from marker: {bodyEx.Message}");
                }

                // Azure upload didn't complete — offer to retry the full upload
                AskOrRetryByItself("Previous Upload Incomplete",
                    "A previous recording upload didn't complete. Your recording files are still saved on this device. Would you like to retry the upload?",
                    noButtonName: "Discard",
                    okPressed: () =>
                    {
                        File.Delete(markerPath);
                        if (savedBody != null)
                            UploadVideoWithSavedBody(savedRecordingPath, savedBody);
                        else
                            UploadVideo(savedRecordingPath);
                    },
                    yesButtonName: "Retry",
                    noPressed: () =>
                    {
                        File.Delete(markerPath);
                        PopupManager.ShowToast("Previous upload discarded");
                    });
            }
            else
            {
                // Unknown or invalid marker state
                File.Delete(markerPath);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Upload] Error checking upload marker: {ex.Message}");
            try { File.Delete(markerPath); } catch { }
        }
    }

    /// <summary>
    /// The "Previous Upload Incomplete" question. Patient mode shows no popups, so there a walk
    /// left unsent last time is sent again by itself.
    /// </summary>
    private void AskOrRetryByItself(string heading, string content, string noButtonName = "", Action okPressed = null,
        string yesButtonName = "Yes", Action noPressed = null)
    {
        if (PatientCaptureMode.Active && okPressed != null)
        {
            Debug.Log("[PatientMode] " + heading + ": sending it again by itself");
            okPressed();
            return;
        }
        PopupManager.Show(heading, content, noButtonName, okPressed, yesButtonName, noPressed);
    }

    public int persistantCount;
    private void OnApplicationFocus(bool hasFocus)
    {
        // Previously, this handler re-invoked uploadVideoEvent when the app regained focus
        // during an active upload. That caused DUPLICATE Azure blobs because it would start
        // a second upload while the first UnityWebRequest was still alive (iOS/Android
        // typically keep web requests alive across backgrounding).
        //
        // Recovery is now handled safely by CheckForPendingUpload() — called once after login
        // — which reads the on-disk marker file. If the process was killed during upload,
        // the marker is there and we prompt the user to retry. If the process was merely
        // suspended, the UnityWebRequest resumes automatically when the app regains focus.
    }

    public bool isUploadingVideo;
    public UnityEvent uploadVideoEvent;
    public void UpdateVideo()
    {
        ButtonHandler.GeneratePDFTest();
        azureStorageManager.UploadTextCallback(
            true,
            "",
            azureStorageManager.selectedVideo.VideoURL
        );
    }

    public void SetSensor(int value)
    {
        if (videoRecordingView.Sensor != null)
        {
            videoRecordingView.Sensor.OptimizationMode = (OptimizationMode)value;
            // PlayerPrefs.SetString("OptimizationMode", value.ToString());
        }
        else
        {
            Debug.Log("Sensor Yet Not Detected");
            PopupManager.Show(
                "Sensor Not Detected",
                "In order to change the type of recording kindly go to the recording view of the app"
            );
        }
    }

    public void StartTimer()
    {
        timerStarted = true;
        Timer = 0;
        coroutine = StartCoroutine(TimerTick());
    }

    IEnumerator TimerTick()
    {
        while (timerStarted)
        {
            yield return new WaitForSeconds(1);
            Timer += 1;
        }
    }

    public void StopTimer()
    {
        timerStarted = false;
        if (coroutine != null)
            StopCoroutine(coroutine);
    }

    [ContextMenu("PauseVid")]
    public async void PauseTheVideo()
    {
        await Task.Delay(500);
        
        if (!videoPlayerView.VideoPlayer.IsPaused)
            LightBuzzVideoPlayerButton.onClick.Invoke();
    }

    public void PlayTheVideo()
    {
        if (videoPlayerView.VideoPlayer.IsPaused)
            LightBuzzVideoPlayerButton.onClick.Invoke();
    }

    public SkeletonManager skeletonManager;
    public bool ShouldHideSkeleton;

    public void HideSkeleton()
    {
        ShouldHideSkeleton = true;
        skeletonManager.Toggle(false);
        // skeletonManager.Toggle(false);
        // angleManager._angles[MeasurementType.HipKneeLeftDistance].gameObject.GetComponentInChildren<LineRenderer>().enabled = false;
        // angleManager._angles[MeasurementType.HipKneeRightDistance].gameObject.GetComponentInChildren<LineRenderer>().enabled = false;
        // angleManager._angles[MeasurementType.VarusValgusLeftAngleDistance].gameObject.GetComponentInChildren<LineRenderer>().enabled = false;
        // angleManager._angles[MeasurementType.VarusValgusRightAngleDistance].gameObject.GetComponentInChildren<LineRenderer>().enabled = false;
    }

    public void ShowSkeleton()
    {
        ShouldHideSkeleton = false;
        skeletonManager.Toggle(true);
        // skeletonManager.Toggle(true);
        // angleManager._angles[MeasurementType.HipKneeLeftDistance].gameObject.GetComponentInChildren<LineRenderer>().enabled = true;
        // angleManager._angles[MeasurementType.HipKneeRightDistance].gameObject.GetComponentInChildren<LineRenderer>().enabled = true;
        // angleManager._angles[MeasurementType.VarusValgusLeftAngleDistance].gameObject.GetComponentInChildren<LineRenderer>().enabled = true;
        // angleManager._angles[MeasurementType.VarusValgusRightAngleDistance].gameObject.GetComponentInChildren<LineRenderer>().enabled = true;
    }

    public TMP_Dropdown speed_DropDown;

    public void ChangeVideoSpeed()
    {
        videoPlayerView.VideoPlayer.Speed = float.Parse(
            speed_DropDown.captionText.text.Replace("x", "")
        );
    }

    public async void ArrangeNotifiers()
    {
        foreach (var item in UIDraggers)
        {
            while (item.isInside && item.UIDraggersNearMe.Count!=0)
            {
                if (item.transform.parent.name.Contains("Right"))
                {
                    item._rect.anchoredPosition -= new Vector2(item.offsetFromJoint.x,-item.offsetFromJoint.y);
                }
                else
                {
                    item._rect.anchoredPosition += item.offsetFromJoint;
                }

                await Task.Delay(10);
            }
        }
    }

    public void ChangeChestPlane(int value)
    {
        ChestRotationPlane = (Plane)value;
    }

    public void ChangeXiphoidPlane(int value)
    {
        XiphoidRotationPlane = (Plane)value;
    }

    public void ChangePelvisPlane(int value)
    {
        PelvisRotationPlane = (Plane)value;
    }

    public void ChangeWaistPlane(int value)
    {
        WaistRotationPlane = (Plane)value;
    }

    public void OpenPortal()
    {
        Application.OpenURL(linkToPortal);
    }
}
