using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class ForgetPasswordManager : MonoBehaviour
{
    public string EmailRequested;
    /// <summary>The emailed code the server accepted. Sent again with the new password, because the server
    /// checks it there too (23 Dec 2026).</summary>
    [System.NonSerialized] public string CheckedCode;
    public GameObject EnterCodeSection;
    public GameObject EnterNewPasswordSecion;
    public TMP_InputField NewPasswordField;
    public TMP_InputField ConfirmPasswordField;


}
