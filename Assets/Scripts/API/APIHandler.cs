using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;
using DG.Tweening;
public class APIHandler : MonoBehaviour
{
    public static APIHandler instance;


    private void Awake()
    {
        instance = this;

    }

    public void Get(string endpoint, System.Action<string> onSuccess, System.Action<string> onError)
    {
        ReferenceManager.instance?.LoadingManager.Show($"Working on <b>{endpoint.Split('/')[1]}</b> in the backend");
        StartCoroutine(GetRequest($"{StringConstants.BASEENDPOINT}/{endpoint}", onSuccess, onError));
    }

    private IEnumerator GetRequest(string url, System.Action<string> onSuccess, System.Action<string> onError)
    {

        using (UnityWebRequest www = UnityWebRequest.Get(url))
        {
            www.timeout = 60;
            www.SendWebRequest();
            while (!www.isDone)
            {
                if (ReferenceManager.instance != null)
                {
                    ReferenceManager.instance.LoadingManager.DownloadedBytes.text =
                        Math.Round(www.downloadProgress) * 100 + "%";
                    if (ReferenceManager.instance?.LoadingManager.LoadingImage.fillAmount < www.downloadProgress)
                        ReferenceManager.instance.LoadingManager.LoadingImage.DOFillAmount(www.downloadProgress, 0.5f);
                }

                yield return null;
            }
            if (www.result == UnityWebRequest.Result.ConnectionError || www.result == UnityWebRequest.Result.ProtocolError)
            {
                onError?.Invoke(www.error);
            }
            else
            {
                onSuccess?.Invoke(www.downloadHandler.text);
            }
            ReferenceManager.instance?.LoadingManager.Hide();
        }
    }

    public void Post(string endpoint, string json, System.Action<string> onSuccess, System.Action<string> onError, bool isSilent = false)
    {
        if(!isSilent) 
            ReferenceManager.instance?.LoadingManager.Show($"Working on <b>{endpoint.Split('/')[1]}</b> in the backend");
        StartCoroutine(PostRequest($"{StringConstants.BASEENDPOINT}/{endpoint}", json, onSuccess, onError, isSilent));
    }

    private IEnumerator PostRequest(string url, string json, System.Action<string> onSuccess, System.Action<string> onError, bool isSilent = false)
    {

        var request = new UnityWebRequest(url, "POST");
        byte[] jsonToSend = new System.Text.UTF8Encoding().GetBytes(json);
        request.uploadHandler = (UploadHandler)new UploadHandlerRaw(jsonToSend);
        request.downloadHandler = (DownloadHandler)new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.timeout = 60;
        request.SendWebRequest();
        while (!request.isDone)
        {
            if (isSilent)
            {
              //Do Nothing  
            }
            else if (!isSilent)
            {
                if (ReferenceManager.instance != null)
                {
                    ReferenceManager.instance.LoadingManager.DownloadedBytes.text =
                        Math.Round(request.downloadProgress) * 100 + "%";
                    if (ReferenceManager.instance.LoadingManager.LoadingImage.fillAmount < request.downloadProgress)
                        ReferenceManager.instance.LoadingManager.LoadingImage.DOFillAmount(request.downloadProgress,
                            0.5f);
                }
            }

            yield return null;
        }
        if (request.result == UnityWebRequest.Result.ConnectionError || request.result == UnityWebRequest.Result.ProtocolError)
        {
            onError?.Invoke(request.error);
        }
        else
        {
            onSuccess?.Invoke(request.downloadHandler.text);
        }
        if(!isSilent)
        ReferenceManager.instance.LoadingManager.Hide();
    }
}
