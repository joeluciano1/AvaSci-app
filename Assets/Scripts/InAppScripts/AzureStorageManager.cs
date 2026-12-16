using System;
using System.Collections;
using System.Collections.Generic;
using FastForward.CAS;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using DG.Tweening;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using LightBuzz.BodyTracking.Video;
using LightBuzz.AvaSci.Measurements;
using LightBuzz.AvaSci.Csv;
using UnityEngine.UI;

public class AzureStorageManager : MonoBehaviour
{


    public string accountName;
    public string accountKey;
    public string container;
    public float delayBetweenCalls;
    public string reportURL;
    public UserReportFromDB selectedVideo;
    // Start is called before the first frame update
    void Start()
    {
        AzureConnector.Instance.Init(accountName, accountKey);
        // StartCoroutine(InitiateContainers());
    }
    // public IEnumerator InitiateContainers()
    // {
    //     var waitForSeconds = new WaitForSeconds(delayBetweenCalls);
    //     yield return waitForSeconds;
    //     AzureConnector.Instance.ListContainers(ListContainersCallback);
    //     yield return waitForSeconds;
    //     AzureConnector.Instance.ListBlobs(container, ListBlobsCallback);
    // }

    /// <summary>
    /// Captures all current UI state into a ReportRecordBody. Called ONCE at the start of the upload
    /// (before Azure upload begins). This frozen snapshot is saved to the marker file and reused for
    /// both the first PostReport attempt AND any crash-recovery retry — ensuring the same data the
    /// user intended at upload time is posted, not whatever UI state happens to be active later.
    ///
    /// Returns ReportRecordBody WITHOUT VideoURL (Azure assigns that after upload) and WITHOUT
    /// TimeBasedReadings (those come from CSV + consent panel after Azure upload).
    /// </summary>
    /// <summary>
    /// Raised once for every upload, on every way it can end: true when the report record was saved,
    /// false with a short reason the patient can read otherwise. Patient mode waits on this.
    /// </summary>
    public static event Action<bool, string> UploadFinished;

    public static void RaiseUploadFinished(bool ok, string message)
    {
        Debug.Log($"[Upload] finished: ok={ok} {message}");
        try { UploadFinished?.Invoke(ok, message); }
        catch (Exception ex) { Debug.LogWarning("[Upload] UploadFinished listener failed: " + ex.Message); }
    }

    public ReportRecordBody BuildBasicReportBody()
    {
        string comment = ReferenceManager.instance.commentQuestionnaire.CommentInputField.text;
        string reportDesc = string.IsNullOrEmpty(comment)
            ? "No Description"
            : "<b>Comment:</b>\n" + comment;

        string subgroups = string.Join(',', addedSubGroups);

        var patients = ReferenceManager.instance.LoginManager.signinResponse?.result?.patients;
        string selectedPatientCaption = ReferenceManager.instance.commentQuestionnaire.PatientsDropDown.captionText.text;
        var selectedPatient = patients?.FirstOrDefault(x => x.SubjectId == selectedPatientCaption || x.PatientName == selectedPatientCaption);

        string loggedInUserName = GeneralStaticManager.GlobalVar.ContainsKey("UserName") ? GeneralStaticManager.GlobalVar["UserName"] : "";
        string loggedInSubjectId = GeneralStaticManager.GlobalVar.ContainsKey("SubjectId") ? GeneralStaticManager.GlobalVar["SubjectId"] : "";

        string resolvedUserName = selectedPatient != null
            ? selectedPatient.PatientName
            : (selectedVideo != null && !string.IsNullOrEmpty(selectedVideo.UserNameOfSubject)
                ? selectedVideo.UserNameOfSubject
                : loggedInUserName);
        string resolvedSubjectId = selectedPatient != null
            ? selectedPatient.SubjectId
            : (selectedVideo != null && selectedVideo.UserNamefromDB != null && !string.IsNullOrEmpty(selectedVideo.UserNamefromDB.text)
                ? selectedVideo.UserNamefromDB.text
                : loggedInSubjectId);

        var body = new ReportRecordBody()
        {
            CreatedBy = loggedInUserName,
            UserName = resolvedUserName,
            VideoURL = "", // Filled in after Azure upload succeeds
            ReportURL = reportURL,
            ReportDescription = reportDesc,
            SubGroupName = subgroups,
            GroupName = ReferenceManager.instance.commentQuestionnaire.GroupNameDropDown.captionText.text,
            SubjectId = resolvedSubjectId,
            ReportId = selectedVideo != null ? selectedVideo.videoId : 0
        };

        if (PatientCaptureMode.Active)
        {
            // Patient mode: the patient's own walk, under their own sign-in. The server files it under the
            // group, sub-group and doctor the clinic chose when it added the patient.
            PatientCaptureMode.Instance.FillReportBody(body);
        }

        // Snapshot joint readings from ButtonHandler.graphDatas
        foreach (var item in ReferenceManager.instance.ButtonHandler.graphDatas)
        {
            try
            {
                body.jointReadings.Add(new JointReading()
                {
                    NameOfReading = item.Graph1Name,
                    MinimumValue = float.Parse(item.MinGraph1Value),
                    MaximumValue = float.Parse(item.MaxGraph1Value),
                    RangeValue = float.Parse(item.RangeGraph1Value)
                });
                if (!string.IsNullOrEmpty(item.Graph2Name))
                {
                    body.jointReadings.Add(new JointReading()
                    {
                        NameOfReading = item.Graph2Name,
                        MinimumValue = float.Parse(item.MinGraph2Value),
                        MaximumValue = float.Parse(item.MaxGraph2Value),
                        RangeValue = float.Parse(item.RangeGraph2Value)
                    });
                }
            }
            catch (Exception parseEx)
            {
                Debug.LogWarning($"[Upload] Skipping malformed joint reading: {parseEx.Message}");
            }
        }

        return body;
    }

    public void UploadVideo(string json, string fileName)
    {
        ReferenceManager.instance.UploaderAnimation.gameObject.SetActive(true);
        ReferenceManager.instance.UploaderAnimation.DOMove(ReferenceManager.instance.UploadingImage.GetComponent<Transform>().position, 2).OnComplete(() =>
        {
            ReferenceManager.instance.UploaderAnimation.gameObject.SetActive(false);
            ReferenceManager.instance.UploaderAnimation.GetComponent<RectTransform>().anchoredPosition = Vector3.zero;
        });
        ReferenceManager.instance.UploaderAnimation.GetComponent<RectTransform>().DOSizeDelta(ReferenceManager.instance.UploadingImage.GetComponent<RectTransform>().sizeDelta, 2);
        AzureConnector.Instance.UploadText(json, container, fileName, true, UploadTextCallback);

    }
    List<string> addedSubGroups = new List<string>();
    public void AddTMP(TMP_Text text)
    {
        if (text.text == "Nothing")
        {
            addedSubGroups.Clear();
            return;
        }
        var toggle = text.GetComponentInParent<Toggle>();
        if (!addedSubGroups.Contains(text.text) && toggle.isOn)
        {
            if (text.text != "Everything")
            {
                addedSubGroups.Add(text.text);
            }
        }
        else if (addedSubGroups.Contains(text.text)&& !toggle.isOn)
        {
            if (text.text != "Everything")
            {
                addedSubGroups.Remove(text.text);
            }
        }
    }

    public void AddSubGroup()
    {
        List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>();
        options.Add(new TMP_Dropdown.OptionData(ReferenceManager.instance.commentQuestionnaire.SubgroupNameInputField.text));
        ReferenceManager.instance.commentQuestionnaire.SubgroupDropDown.AddOptions(options);
    }
    // Clears in-memory upload flags but keeps the marker file so recovery is still possible on next launch.
    // Use this when the failure might be transient (network error, timeout).
    private void ClearUploadInMemoryState()
    {
        ReferenceManager.instance.isUploadingVideo = false;
        ReferenceManager.instance.persistantCount = 0;
        ReferenceManager.instance.uploadVideoEvent.RemoveAllListeners();
    }

    // Clears in-memory flags AND deletes the marker file.
    // Use this when the upload is complete or permanently failed (no point retrying).
    private void ClearUploadState()
    {
        ClearUploadInMemoryState();
        string markerPath = Path.Combine(Application.persistentDataPath, "pending_upload.json");
        if (File.Exists(markerPath)) File.Delete(markerPath);
    }

    public async void UploadTextCallback(bool success, string error, string uri)
    {
        try
        {
            if (success)
            {
                Debug.Log($"Video uploaded this is the url {uri}");
                PlayerPrefs.SetString("LastVidURL", uri);

                // Load the pre-built ReportRecordBody that was saved BEFORE Azure upload began.
                // This preserves the user's original intent regardless of any UI state changes
                // that may have happened during the upload, and makes retries deterministic.
                ReportRecordBody reportRecordBody = ReferenceManager.LoadSavedReportBody();
                if (reportRecordBody == null)
                {
                    // No saved body — fallback: build from current UI state (shouldn't normally happen)
                    Debug.LogWarning("[Upload] No saved ReportRecordBody in marker — falling back to UI snapshot");
                    reportRecordBody = BuildBasicReportBody();
                }
                // Now that Azure has assigned a URL, stamp it onto the body
                reportRecordBody.VideoURL = uri;

                // Save updated "posting" marker with the URL set. If the app dies during CSV/consent,
                // we can still recover and PostReport on next launch (without TimeBasedReadings).
                string basicJson = JsonConvert.SerializeObject(reportRecordBody);
                ReferenceManager.SaveUploadMarker(null, "posting", basicJson);

                // Needed by the TimeBasedReadings section below — resolved from the saved body
                string resolvedUserName = reportRecordBody.UserName;

                //////////////// TimeBasedReadingThing ////////////////////////////
                // CSV generation and consent panel can fail if recording data isn't loaded
                // (e.g. retrying after app restart). If they fail, we still post the basic record.
                try
                {
                    string theCSVJson =
                        await GeneralStaticManager.ConvertCsvStringToJson(ReferenceManager.instance.LightBuzzMain
                            .GenerateCSVString());
                    // Patient mode never asks which leg: the clinic set the operated side when it added the patient.
                    string patientLeg = PatientCaptureMode.Active ? PatientCaptureMode.Instance.SelectedLeg : null;
                    if (patientLeg == null)
                    {
                        ReferenceManager.instance.UserUploadLegConsentPanel.gameObject.SetActive(true);
                        while (!ReferenceManager.instance.UserUploadLegConsentPanel.LeftToggle.isOn && !ReferenceManager.instance.UserUploadLegConsentPanel.RightToggle.isOn)
                        {
                            await Task.Delay(100);
                        }
                        ReferenceManager.instance.UserUploadLegConsentPanel.gameObject.SetActive(false);
                    }
                    reportRecordBody.TimeBasedReadings = JsonConvert.DeserializeObject<List<TimeBasedReadingRequest>>(theCSVJson) ?? new List<TimeBasedReadingRequest>();
                    reportRecordBody.TimeBasedReadings.ForEach(x =>
                    {
                        x.UserName = resolvedUserName;
                        x.ReportsRecordId = ReferenceManager.instance.SelectedVideoID;
                        x.SelectedLeg = patientLeg ?? (ReferenceManager.instance.UserUploadLegConsentPanel.LeftToggle.isOn ? "Left Leg" : "Right Leg");
                    });
                    ReferenceManager.instance.UserUploadLegConsentPanel.LeftToggle.isOn = false;
                    ReferenceManager.instance.UserUploadLegConsentPanel.RightToggle.isOn = false;
                }
                catch (Exception csvEx)
                {
                    Debug.LogWarning($"[Upload] CSV generation / consent panel failed, posting without TimeBasedReadings: {csvEx.Message}");
                    // Hide consent panel if it was shown
                    if (ReferenceManager.instance.UserUploadLegConsentPanel != null)
                        ReferenceManager.instance.UserUploadLegConsentPanel.gameObject.SetActive(false);
                    reportRecordBody.TimeBasedReadings = new List<TimeBasedReadingRequest>();
                }
                //////////////// TimeBasedReadingThing ////////////////////////////
                string json = JsonConvert.SerializeObject(reportRecordBody);
                Debug.Log("Upload json:" +json);

                // Upgrade "posting" marker with full payload (including TimeBasedReadings if available)
                ReferenceManager.SaveUploadMarker(null, "posting", json);

                APIHandler.instance.Post("UserReport/PostReport", json, onSuccess: (response) =>
                {
                    ResponseWithNoObject responseWithNoObject = JsonConvert.DeserializeObject<ResponseWithNoObject>(response);
                    if (responseWithNoObject.isSuccess)
                    {
                        AzureConnector.Instance.NumberOfVideosUploading -= 1;
                        if (AzureConnector.Instance.NumberOfVideosUploading <= 0)
                        {
                            ReferenceManager.instance.UploadingImage.gameObject.SetActive(false);
                            ReferenceManager.instance.PopupManager.Show("Upload Complete",
                                "Your recording has been saved successfully! Would you like to fetch the latest data?",
                                "No",
                                okPressed: () =>
                                {
                                    ReferenceManager.instance.userReportController.DeleteUserReportJsonLocally();
                                },
                                yesButtonName: "Fetch Data");
                        }
                        ReferenceManager.instance.UploadingImage.transform.GetChild(1).GetComponent<TMP_Text>().text = AzureConnector.Instance.NumberOfVideosUploading.ToString();
                        PlayerPrefs.SetString("LastVidURL", uri);
                        ClearUploadState();
                        RaiseUploadFinished(true, "");
                    }
                    if (responseWithNoObject.isError)
                    {
                        string reasons = "";
                        foreach (var item in responseWithNoObject.serviceErrors)
                        {
                            reasons += $"\n {item.code} {item.description}";
                        }
                        ReferenceManager.instance.PopupManager.Show("Video Save To DB Failed!", $"Your video was uploaded but the report record could not be saved.\nReasons: {reasons}");
                        AzureConnector.Instance.NumberOfVideosUploading -= 1;
                        if (AzureConnector.Instance.NumberOfVideosUploading <= 0)
                        {
                            ReferenceManager.instance.UploadingImage.gameObject.SetActive(false);
                        }
                        ReferenceManager.instance.UploadingImage.transform.GetChild(1).GetComponent<TMP_Text>().text = AzureConnector.Instance.NumberOfVideosUploading.ToString();
                        ClearUploadState();
                        RaiseUploadFinished(false, "The server did not accept the walk." + reasons);
                    }
                    else if (!responseWithNoObject.isSuccess)
                    {
                        RaiseUploadFinished(false, "The server did not answer as expected.");
                    }
                }, onError: (error) =>
                {
                    ReferenceManager.instance.PopupManager.Show("Video Save To DB Failed!", $"Your video was uploaded but saving the report record failed.\nError: {error}\n\nYour data is preserved and will be retried on next launch.");
                    AzureConnector.Instance.NumberOfVideosUploading -= 1;
                    if (AzureConnector.Instance.NumberOfVideosUploading <= 0)
                    {
                        ReferenceManager.instance.UploadingImage.gameObject.SetActive(false);
                    }
                    ReferenceManager.instance.UploadingImage.transform.GetChild(1).GetComponent<TMP_Text>().text = AzureConnector.Instance.NumberOfVideosUploading.ToString();
                    // Network/timeout error — keep marker so user can retry on next launch
                    ClearUploadInMemoryState();
                    RaiseUploadFinished(false, "The connection dropped while sending.");
                });

            }
            else
            {
                // Azure upload failed. Clear in-memory flags immediately so the user's "Retry" click
                // can start a new UploadVideo flow (the concurrent-upload guard would otherwise block it).
                // Keep the marker on disk in case the user closes the popup — they can retry on next launch.
                string retryPath = ReferenceManager.instance.recorderPath;
                ClearUploadInMemoryState();

                ReferenceManager.instance.PopupManager.Show("Upload Failed", $"Could not upload the video to cloud storage.\nError: {error}\n\nWould you like to retry?",
                    yesButtonName: "Retry",
                    noButtonName: "Cancel",
                    okPressed: () =>
                    {
                        ReferenceManager.instance.UploadVideo(retryPath);
                    },
                    noPressed: () =>
                    {
                        // User cancelled — discard the marker too
                        string markerPath = Path.Combine(Application.persistentDataPath, "pending_upload.json");
                        if (File.Exists(markerPath)) File.Delete(markerPath);
                    });
                AzureConnector.Instance.NumberOfVideosUploading -= 1;
                if (AzureConnector.Instance.NumberOfVideosUploading <= 0)
                {
                    ReferenceManager.instance.UploadingImage.gameObject.SetActive(false);
                }
                ReferenceManager.instance.UploadingImage.transform.GetChild(1).GetComponent<TMP_Text>().text = AzureConnector.Instance.NumberOfVideosUploading.ToString();
                RaiseUploadFinished(false, "The video could not be sent. Check the internet connection.");
            }
            reportURL = "";
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Upload] Critical error in upload callback: {ex}");
            // If Azure upload succeeded (we have a uri), the video IS in the cloud — preserve marker for recovery
            bool azureSucceeded = success && !string.IsNullOrEmpty(uri);
            string errorMsg = azureSucceeded
                ? $"An unexpected error occurred while saving the report record.\n\nError: {ex.Message}\n\nYour video was uploaded and your data is preserved — you'll be prompted to retry on next launch."
                : $"An unexpected error occurred during the upload process.\n\nError: {ex.Message}";
            ReferenceManager.instance.PopupManager.Show("Upload Failed", errorMsg);
            AzureConnector.Instance.NumberOfVideosUploading -= 1;
            if (AzureConnector.Instance.NumberOfVideosUploading <= 0)
            {
                ReferenceManager.instance.UploadingImage.gameObject.SetActive(false);
            }
            if (azureSucceeded)
                ClearUploadInMemoryState(); // Keep marker so user can retry PostReport on next launch
            else
                ClearUploadState(); // Azure never succeeded — no recovery possible, clean up fully
            reportURL = "";
            RaiseUploadFinished(false, "Something went wrong while sending.");
        }
    }

    private void ListBlobsCallback(bool success, string error, string text)
    {
        if (success)
        {
            Debug.Log(text);
        }
        else
        {
            Debug.LogWarning("List Blobs failed. " + error);
        }
    }
    private void ListContainersCallback(bool success, string error, string text)
    {
        if (success)
        {
            Debug.Log(text);
        }
        else
        {
            Debug.LogWarning("List Containers failed. " + error);
        }
    }

   
    
}
