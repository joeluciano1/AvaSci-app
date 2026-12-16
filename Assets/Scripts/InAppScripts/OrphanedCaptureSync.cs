using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// Syncs orphaned captures and exports report data.
/// Orphans = local {videoId}.txt files whose IDs don't exist in the live DB.
/// Metadata for upload comes from the local {UserID}_UserReport.json cache.
/// </summary>
public class OrphanedCaptureSync : MonoBehaviour
{
    private bool _isSyncing;

    [Header("Buttons")]
    public Button syncCapturesButton;
    public Button exportJsonButton;

    private void Start()
    {
        if (syncCapturesButton != null)
            syncCapturesButton.onClick.AddListener(OnSyncClicked);
        if (exportJsonButton != null)
            exportJsonButton.onClick.AddListener(OnExportClicked);
    }

    // ======================== SYNC ORPHANS ========================

    public void OnSyncClicked()
    {
        if (_isSyncing) return;
        StartCoroutine(SyncOrphans());
    }

    private IEnumerator SyncOrphans()
    {
        _isSyncing = true;
        var lm = ReferenceManager.instance.LoadingManager;

        if (!GeneralStaticManager.GlobalVar.ContainsKey("UserID"))
        {
            ReferenceManager.instance.PopupManager.Show("Error", "Please log in first.");
            _isSyncing = false;
            yield break;
        }

        string userId = GeneralStaticManager.GlobalVar["UserID"];
        string dataPath = Application.persistentDataPath;

        lm.Show("Scanning local files...");
        yield return null;

        // Step 1: Find all local {videoId}.txt files
        HashSet<long> localVideoIds = new HashSet<long>();
        var scanTask = System.Threading.Tasks.Task.Run(() =>
        {
            var ids = new HashSet<long>();
            string[] txtFiles = Directory.GetFiles(dataPath, "*.txt");
            foreach (var file in txtFiles)
            {
                string fileName = Path.GetFileNameWithoutExtension(file);
                // Only consider numeric filenames (videoId.txt), skip others like UserReport caches
                if (long.TryParse(fileName, out long videoId))
                {
                    ids.Add(videoId);
                }
            }
            return ids;
        });

        while (!scanTask.IsCompleted)
            yield return null;

        if (scanTask.IsFaulted)
        {
            lm.Hide();
            ReferenceManager.instance.PopupManager.Show("Error", $"Failed to scan local files: {scanTask.Exception?.InnerException?.Message}");
            _isSyncing = false;
            yield break;
        }

        localVideoIds = scanTask.Result;
        Debug.Log($"[OrphanSync] Found {localVideoIds.Count} local .txt video files");

        if (localVideoIds.Count == 0)
        {
            lm.Hide();
            ReferenceManager.instance.PopupManager.Show("No Local Data", "No locally cached video files found.");
            _isSyncing = false;
            yield break;
        }

        lm.DownloadedBytes.text = $"Found {localVideoIds.Count} local video files";

        // Step 2: Fetch fresh reports from DB
        lm.ReasonLoading_Text.text = "Fetching latest data from server...";

        GetReportsBody getReportsBody = new GetReportsBody { UserID = userId };
        string requestJson = JsonConvert.SerializeObject(getReportsBody);
        string url = $"{StringConstants.BASEENDPOINT}/UserReport/GetReports";

        UserReportResponse dbResponse = null;

        using (var request = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(requestJson);
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");

            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                lm.Hide();
                ReferenceManager.instance.PopupManager.Show("Error", $"Failed to fetch from server: {request.error}");
                _isSyncing = false;
                yield break;
            }

            try
            {
                dbResponse = JsonConvert.DeserializeObject<UserReportResponse>(request.downloadHandler.text);
            }
            catch (Exception e)
            {
                lm.Hide();
                ReferenceManager.instance.PopupManager.Show("Error", $"Failed to parse server response: {e.Message}");
                _isSyncing = false;
                yield break;
            }
        }

        if (dbResponse == null || dbResponse.isError)
        {
            lm.Hide();
            string errorDetail = dbResponse?.serviceErrors != null
                ? string.Join(", ", dbResponse.serviceErrors.Select(e => e.description))
                : "Unknown error";
            ReferenceManager.instance.PopupManager.Show("Error", $"Server returned an error: {errorDetail}");
            _isSyncing = false;
            yield break;
        }

        // Collect all DB report IDs
        HashSet<long> dbIds = new HashSet<long>();
        if (dbResponse.result != null)
        {
            foreach (var report in dbResponse.result)
                dbIds.Add(report.Id);
        }

        Debug.Log($"[OrphanSync] DB has {dbIds.Count} reports");

        // Step 3: Find orphans — local .txt videoIds NOT in DB
        List<long> orphanIds = localVideoIds.Where(id => !dbIds.Contains(id)).ToList();

        Debug.Log($"[OrphanSync] Found {orphanIds.Count} orphan video IDs not in DB");
        foreach (var id in orphanIds.Take(10))
            Debug.Log($"[OrphanSync] Orphan ID: {id}");

        if (orphanIds.Count == 0)
        {
            lm.Hide();
            ReferenceManager.instance.PopupManager.Show(
                "All Synced",
                $"All {localVideoIds.Count} local videos match the {dbIds.Count} database records. Nothing to sync.");
            _isSyncing = false;
            yield break;
        }

        // Step 4: Load metadata from local JSON cache
        lm.ReasonLoading_Text.text = "Loading metadata...";
        yield return null;

        string localCachePath = Path.Combine(dataPath, $"{userId}_UserReport.json");
        Dictionary<long, UserReportData> localMetadataMap = new Dictionary<long, UserReportData>();

        if (File.Exists(localCachePath))
        {
            var metaTask = System.Threading.Tasks.Task.Run(() =>
            {
                string json = File.ReadAllText(localCachePath);
                var response = JsonConvert.DeserializeObject<UserReportResponse>(json);
                var map = new Dictionary<long, UserReportData>();
                if (response?.result != null)
                {
                    foreach (var r in response.result)
                        map[r.Id] = r;
                }
                return map;
            });

            while (!metaTask.IsCompleted)
                yield return null;

            if (!metaTask.IsFaulted)
                localMetadataMap = metaTask.Result;
        }

        Debug.Log($"[OrphanSync] Loaded {localMetadataMap.Count} metadata entries from local cache");

        // Step 5: Upload orphans to DB
        lm.ReasonLoading_Text.text = "Syncing orphaned captures...";
        int synced = 0;
        int failed = 0;
        int noMetadata = 0;
        List<string> failedNames = new List<string>();

        string userName = GeneralStaticManager.GlobalVar.ContainsKey("UserName")
            ? GeneralStaticManager.GlobalVar["UserName"] : "";

        for (int i = 0; i < orphanIds.Count; i++)
        {
            long orphanId = orphanIds[i];
            float progress = (float)(i + 1) / orphanIds.Count;
            lm.LoadingImage.fillAmount = progress;
            lm.DownloadedBytes.text = $"Syncing {i + 1} of {orphanIds.Count}...";

            // Get metadata from local cache
            if (!localMetadataMap.TryGetValue(orphanId, out UserReportData metadata))
            {
                noMetadata++;
                Debug.LogWarning($"[OrphanSync] No metadata found for orphan ID {orphanId}, skipping");
                failedNames.Add($"ID {orphanId} (no metadata)");
                continue;
            }

            var body = new ReportRecordBody
            {
                CreatedBy = userName,
                UserName = metadata.UserName ?? "",
                VideoURL = metadata.VideoURL ?? "",
                ReportURL = metadata.ReportURL ?? "Report Is In Video URL",
                ReportDescription = metadata.ReportDescription ?? "No Description",
                SubjectId = metadata.SubjectId ?? "",
                GroupName = metadata.GroupName ?? "Other",
                SubGroupName = metadata.SubGroupName ?? "",
                ReportId = 0
            };

            if (metadata.JointReadings != null)
                body.jointReadings = metadata.JointReadings;
            if (metadata.TimeBasedReadings != null)
                body.TimeBasedReadings = metadata.TimeBasedReadings;

            string postJson = JsonConvert.SerializeObject(body);
            bool success = false;

            using (var postRequest = new UnityWebRequest($"{StringConstants.BASEENDPOINT}/UserReport/PostReport", "POST"))
            {
                byte[] postBody = Encoding.UTF8.GetBytes(postJson);
                postRequest.uploadHandler = new UploadHandlerRaw(postBody);
                postRequest.downloadHandler = new DownloadHandlerBuffer();
                postRequest.SetRequestHeader("Content-Type", "application/json");

                yield return postRequest.SendWebRequest();

                if (postRequest.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        var result = JsonConvert.DeserializeObject<ResponseWithNoObject>(postRequest.downloadHandler.text);
                        success = result != null && result.isSuccess;
                        if (!success && result?.serviceErrors != null)
                        {
                            string errors = string.Join(", ", result.serviceErrors.Select(e => e.description));
                            Debug.LogWarning($"[OrphanSync] API error for ID {orphanId}: {errors}");
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"[OrphanSync] Parse error for ID {orphanId}: {e.Message}");
                    }
                }
                else
                {
                    Debug.LogWarning($"[OrphanSync] Request failed for ID {orphanId}: {postRequest.error} (HTTP {postRequest.responseCode})");
                }
            }

            if (success)
            {
                synced++;
                Debug.Log($"[OrphanSync] Synced: {metadata.SubjectId} - {metadata.ReportDescription}");
                lm.DownloadedBytes.text = $"Synced {synced} of {orphanIds.Count}";
            }
            else
            {
                failed++;
                string failedName = $"{metadata.SubjectId ?? "Unknown"} ({metadata.ReportDescription ?? ""})";
                failedNames.Add(failedName);
                Debug.LogWarning($"[OrphanSync] Failed: {metadata.SubjectId}");
                lm.DownloadedBytes.text = $"Failed: {failedName}";
                yield return new WaitForSeconds(1f);
            }
        }

        lm.LoadingImage.fillAmount = 1f;
        lm.Hide();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"Synced: {synced} captures");
        if (noMetadata > 0)
            sb.AppendLine($"Skipped (no metadata): {noMetadata}");
        if (failed > 0)
        {
            sb.AppendLine($"Failed: {failed} captures");
            sb.AppendLine();
            foreach (var name in failedNames)
                sb.AppendLine($"  - {name}");
        }

        ReferenceManager.instance.PopupManager.Show(
            failed == 0 && noMetadata == 0 ? "Sync Complete" : $"Sync Complete ({failed + noMetadata} issues)",
            sb.ToString());

        _isSyncing = false;
    }

    // ======================== JSON EXPORT ========================

    public void OnExportClicked()
    {
        if (!GeneralStaticManager.GlobalVar.ContainsKey("UserID"))
        {
            ReferenceManager.instance.PopupManager.Show("Error", "Please log in first.");
            return;
        }

        string userId = GeneralStaticManager.GlobalVar["UserID"];
        string cachePath = Path.Combine(Application.persistentDataPath, $"{userId}_UserReport.json");

        if (!File.Exists(cachePath))
        {
            ReferenceManager.instance.PopupManager.Show("No Data", "No report data found to export.");
            return;
        }

        try
        {
            string tempDir = Path.Combine(Application.persistentDataPath, "Temp");
            if (!Directory.Exists(tempDir))
                Directory.CreateDirectory(tempDir);

            string exportPath = Path.Combine(tempDir, $"UserReports_{userId}.json");
            File.Copy(cachePath, exportPath, overwrite: true);

            if (Application.isMobilePlatform)
            {
                new NativeShare()
                    .AddFile(exportPath)
                    .SetSubject("AvaSci Report Data")
                    .SetText("User report data exported from AvaSci")
                    .Share();
            }
            else
            {
                Application.OpenURL($"file://{Path.GetDirectoryName(exportPath)}");
            }
        }
        catch (Exception e)
        {
            ReferenceManager.instance.PopupManager.Show("Export Failed", $"Error: {e.Message}");
        }
    }
}
