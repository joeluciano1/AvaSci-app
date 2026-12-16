using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using DG.Tweening;
using UnityEngine.UI;
using System.Threading.Tasks;
using UnityEngine.Events;
using System;

public class PopupManager : MonoBehaviour
{
    public TMP_Text HeadingText;
    public TMP_Text ContentText;
    [HideInInspector] public bool doFade;
    [HideInInspector] public Image MyImage;
    public UnityEvent onSuccess;
    public Button SampleButton;
    
    public Button NoButton;

    public GameObject Toast;
    public TMP_Text ToastText;
    public async void Show(string heading, string content,string noButtonName = "", System.Action okPressed = null, string yesButtonName = "Yes",System.Action noPressed = null )
    {
        if (PatientCaptureMode.Active)
        {
            // Patient mode draws its own screens over the app; a popup underneath could never be answered.
            Debug.Log($"[PatientMode] popup not shown: {heading}: {content}");
            return;
        }
        Debug.Log("Popup Message: " + content);
        gameObject.SetActive(true);
        HeadingText.text = heading;
        ContentText.text = content;
        NoButton.gameObject.SetActive(false);
        SampleButton.onClick.RemoveAllListeners();
        NoButton.onClick.RemoveAllListeners();
        if (okPressed != null)
        {
            // IOSNativeAlert.ShowAlertMessage(heading, content,new IOSNativeAlert.AlertButton("No", null, ButtonStyle.Cancel), new IOSNativeAlert.AlertButton("Yes", () => { okPressed.Invoke(); }));
                SampleButton.GetComponentInChildren<TextMeshProUGUI>().text = yesButtonName;
                SampleButton.onClick.AddListener(()=>okPressed?.Invoke());

                if (!string.IsNullOrEmpty(noButtonName))
                {
                    NoButton.gameObject.SetActive(true);
                    NoButton.GetComponentInChildren<TextMeshProUGUI>().text = noButtonName;
                    

                    NoButton.onClick.AddListener(() => gameObject.SetActive(false));
                }
        }
        else
        {
            // IOSNativeAlert.ShowAlertMessage(heading, content);
            
            SampleButton.GetComponentInChildren<TextMeshProUGUI>().text = "Ok";
            
            SampleButton.onClick.AddListener(()=>gameObject.SetActive(false));
        }

        if (noPressed != null)
        {
            NoButton.onClick.AddListener(noPressed.Invoke);
        }

        
    }

    public void ShowToast(string content)
    {
        if (PatientCaptureMode.Active) return;
        Toast.SetActive(true);
        ToastText.text = content;
    }
  
    public void OnOkClick()
    {

        onSuccess?.Invoke();

        Destroy(gameObject);
    }

    public void OnCancel()
    {
        Destroy(gameObject);
    }
}
