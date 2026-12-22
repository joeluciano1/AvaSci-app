using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

/// <summary>
/// Adding a patient who records their own walks at home (Dr. Dundon's pre-op study, Dec 2026).
///
/// When a clinician opens the app's "Create New Patient" panel from the reports screen, this first asks
/// who will record the patient's walks. "The clinic" carries on with the app's own panel, unchanged.
/// "The patient, at home" opens a short form: the patient's real email (the sign-in details are emailed
/// there), subject ID, clinic, doctor, pre-op sub-group and operated side. The server keeps the group and
/// sub-group on the patient, so every walk the patient records in patient mode is filed there by itself.
/// Built at runtime (RuntimeUi); the scene is not changed.
/// </summary>
public class HomePatientForm : MonoBehaviour
{
    private const string PanelPath = "AppContainer/Create New Pateint";
    private const string UploadSheetPath = "AppContainer/UploadVideoQuestionnaire";
    public const string PreOpGroup = "Pre-op";
    private static readonly string[] PreOpSubGroups = { "Varus", "Valgus", "Hip", "Revisions" };

    private RuntimeUi _ui;
    private bool _formOpen;

    // form state
    private TMP_InputField _email, _subject;
    // What was typed, kept while the "Adding" page replaces the form (that destroys the fields), so a
    // server error brings the form back filled in (device test 22 Dec: it came back empty).
    private string _emailText = "", _subjectText = "";
    private TextMeshProUGUI _status;
    private int _clinicIndex, _doctorIndex, _subGroup = -1, _side = -1;
    private List<Clinic> _clinics = new List<Clinic>();
    private List<Doctor> _doctors = new List<Doctor>();

    /// <summary>Called after a clinician signs in: attaches the question to the app's add-patient panel.</summary>
    public static void Install()
    {
        var panel = FindOnCanvas(PanelPath);
        if (panel == null)
        {
            Debug.LogWarning("[HomePatient] add-patient panel not found");
            return;
        }
        if (panel.GetComponent<HomePatientForm>() == null) panel.gameObject.AddComponent<HomePatientForm>();
    }

    private void OnEnable()
    {
        if (_formOpen || PatientCaptureMode.Active) return;
        // Adding a patient from the save sheet during a capture: that patient is recorded here, in the clinic.
        var sheet = FindOnCanvas(UploadSheetPath);
        if (sheet != null && sheet.gameObject.activeInHierarchy) return;
        ShowChooser();
    }

    private void OnDestroy()
    {
        if (_ui != null) Destroy(_ui.gameObject);
    }

    private RuntimeUi Ui => _ui != null ? _ui : (_ui = RuntimeUi.Create("HomePatientCanvas", 29000));

    private void Close()
    {
        _formOpen = false;
        if (_ui != null) _ui.Clear();
    }

    // ------------------------------------------------------------------ pages

    private void ShowChooser()
    {
        var p = Ui.NewPage();
        Ui.Title(p, "Add a patient");
        Ui.Body(p, "Who will record this patient's walks?");
        Ui.Button(p, "Our clinic, in this app", true, Close);
        Ui.Button(p, "The patient, at home (pre-op)", true, OpenForm);
        Ui.Body(p, "Home patients get an email with their sign-in details. When they sign in, the app only shows them how to record their walk, and every walk they record is filed under Pre-op and the sub-group you pick.", small: true);
        Ui.Button(p, "Cancel", false, () => { Close(); gameObject.SetActive(false); });
        Ui.Show(p);
    }

    private void OpenForm()
    {
        var result = ReferenceManager.instance.LoginManager.signinResponse?.result;
        _clinics = result?.clinics?.GroupBy(c => c.ClinicId).Select(g => g.First()).ToList() ?? new List<Clinic>();
        if (_clinics.Count == 0)
        {
            var p0 = Ui.NewPage();
            Ui.Title(p0, "No clinic on this account");
            Ui.Body(p0, "Only a clinic's doctor or admin can add a patient.");
            Ui.Button(p0, "Back", false, () => { Close(); gameObject.SetActive(false); });
            Ui.Show(p0);
            return;
        }
        _formOpen = true;
        gameObject.SetActive(false); // the app's own panel is not needed
        // Run on the form's own canvas: this panel was just switched off, and Unity starts no coroutine
        // on an inactive object, so the wake-up never ran in 114.
        Ui.StartCoroutine(WakeServer());
        // The study patients belong to the "Research Project" clinic, so start there when the account has it.
        int research = _clinics.FindIndex(c => string.Equals(c.ClinicName, "Research Project", StringComparison.OrdinalIgnoreCase));
        _clinicIndex = research >= 0 ? research : 0;
        PickDefaultDoctor();
        BuildForm();
    }

    /// <summary>
    /// The research server sleeps when nobody uses it, and its first answer then takes 15 to 20 seconds
    /// (measured 22 Dec). Joe's add timed out like that on 18 Dec, so wake it while the form is filled in.
    /// </summary>
    private static IEnumerator WakeServer()
    {
        using (var req = UnityWebRequest.Get($"{StringConstants.BASEENDPOINT}/UserReport/GetSubgroups"))
        {
            req.timeout = 90;
            yield return req.SendWebRequest();
            Debug.Log($"[HomePatient] server wake-up: {req.result} {req.responseCode}");
        }
    }

    private void PickDefaultDoctor()
    {
        var result = ReferenceManager.instance.LoginManager.signinResponse.result;
        long clinicId = _clinics[_clinicIndex].ClinicId;
        _doctors = (result.doctors ?? new List<Doctor>()).Where(d => d.DoctorClinicId == clinicId)
            .GroupBy(d => d.DoctorId).Select(g => g.First()).ToList();
        string me = GeneralStaticManager.GlobalVar.ContainsKey("UserName") ? GeneralStaticManager.GlobalVar["UserName"] : "";
        int mine = _doctors.FindIndex(d => string.Equals(d.DoctorName, me, StringComparison.OrdinalIgnoreCase));
        // Signed in as one of the clinic's doctors: that doctor. Otherwise nobody is picked, so the clinic
        // chooses the patient's doctor on purpose (Joe, 18 Dec: make sure we have the right doctor).
        _doctorIndex = mine >= 0 ? mine : (_doctors.Count == 1 ? 0 : -1);
    }

    private void BuildForm()
    {
        string email = _email != null ? _email.text : _emailText;
        string subject = _subject != null ? _subject.text : _subjectText;

        var p = Ui.NewPage();
        Ui.Title(p, "Patient who records at home");

        Ui.Label(p, "Patient's email (their sign-in details are sent here)");
        _email = Ui.Input(p, "name@example.com", TMP_InputField.ContentType.EmailAddress);
        _email.text = email;

        Ui.Label(p, "Subject ID");
        _subject = Ui.Input(p, "e.g. Subject 121", TMP_InputField.ContentType.Standard);
        _subject.text = subject;

        Ui.Label(p, "Clinic");
        if (_clinics.Count == 1)
            Ui.Body(p, _clinics[0].ClinicName);
        else
            Ui.ChoiceList(p, _clinics.Select(c => c.ClinicName).ToArray(), _clinicIndex, i =>
            {
                if (i == _clinicIndex) return;
                _clinicIndex = i;
                PickDefaultDoctor();
                BuildForm(); // the doctors depend on the clinic
            });

        Ui.Label(p, "The patient's doctor");
        if (_doctors.Count == 0)
            Ui.Body(p, "This clinic has no doctor yet.");
        else if (_doctors.Count == 1)
            Ui.Body(p, _doctors[0].DoctorName);
        else
            Ui.ChoiceList(p, _doctors.Select(d => d.DoctorName).ToArray(), _doctorIndex, i => _doctorIndex = i);

        Ui.Label(p, "Pre-op group");
        Ui.Choice(p, PreOpSubGroups, _subGroup, i => _subGroup = i);

        Ui.Label(p, "Side of the operation");
        Ui.Choice(p, new[] { "Left", "Right" }, _side, i => _side = i);

        // Problems show here, beside the button that was just tapped. At the top of this long form they
        // were out of sight, so the button seemed to do nothing (device test 22 Dec).
        _status = Ui.Body(p, "", small: true);
        _status.color = RuntimeUi.Danger;
        _status.gameObject.SetActive(false);

        Ui.Button(p, "Add patient", true, Submit);
        Ui.Button(p, "Cancel", false, () => { Close(); ResetForm(); });
        Ui.Show(p);
    }

    private void ResetForm()
    {
        _email = _subject = null;
        _emailText = _subjectText = "";
        _subGroup = _side = -1;
    }

    private void Problem(string text)
    {
        _status.text = text;
        _status.gameObject.SetActive(true);
        Ui.StartCoroutine(ScrollToBottom(_status.GetComponentInParent<UnityEngine.UI.ScrollRect>()));
    }

    /// <summary>Brings the problem line and the Add patient button into view once the layout has updated.</summary>
    private static IEnumerator ScrollToBottom(UnityEngine.UI.ScrollRect scroll)
    {
        if (scroll == null) yield break;
        yield return null;
        Canvas.ForceUpdateCanvases();
        if (scroll != null) scroll.verticalNormalizedPosition = 0f;
    }

    private void Submit()
    {
        string email = (_email.text ?? "").Trim();
        string subject = (_subject.text ?? "").Trim();
        if (email.Length < 5 || !email.Contains("@") || !email.Substring(email.IndexOf('@')).Contains("."))
        { Problem("Please enter the patient's email address."); return; }
        if (subject.Length == 0) { Problem("Please enter a subject ID."); return; }
        if (_doctors.Count == 0) { Problem("This clinic has no doctor yet."); return; }
        if (_doctorIndex < 0) { Problem("Please pick the patient's doctor."); return; }
        if (_subGroup < 0) { Problem("Please pick the pre-op group."); return; }
        if (_side < 0) { Problem("Please pick the side of the operation."); return; }

        var clinic = _clinics[_clinicIndex];
        var doctor = _doctors[_doctorIndex];
        var body = new AddClinicPatientBody
        {
            Email = email,
            SubjectId = subject,
            ClinicId = clinic.ClinicId,
            DoctorId = doctor.DoctorId,
            GroupName = PreOpGroup,
            SubGroupName = PreOpSubGroups[_subGroup],
            AffectedSide = _side == 0 ? "L" : "R",
        };
        string subGroup = body.SubGroupName;
        _emailText = email;
        _subjectText = subject;
        Ui.Show(Ui.Message("Adding the patient", "This can take up to a minute. Please keep the app open.", spinner: true));

        APIHandler.instance.Post("General/AddClinicPatient", JsonConvert.SerializeObject(body),
            onSuccess: response =>
            {
                var r = JsonConvert.DeserializeObject<GenericStringResponse>(response);
                if (r != null && r.isOk)
                {
                    AddToLocalLists(subject, email, clinic, doctor);
                    var p = Ui.NewPage();
                    Ui.Title(p, "Patient added");
                    Ui.Body(p, $"We emailed {email} their sign-in details.");
                    Ui.Body(p, $"They install the Research Project AvaSci app on their iPhone and sign in. The app then shows them how to record their walk, and each walk they send appears here under {PreOpGroup} > {subGroup}.");
                    Ui.Button(p, "Done", true, () => { Close(); ResetForm(); });
                    Ui.Show(p);
                }
                else
                {
                    string reasons = r?.errorMessages != null && r.errorMessages.Count > 0
                        ? string.Join("\n", r.errorMessages.Select(e => Explain(e.code, e.description)))
                        : "Something went wrong on the server.";
                    BuildForm();
                    Problem("The patient was not added. " + reasons);
                }
            },
            onError: error =>
            {
                Debug.LogWarning("[HomePatient] add failed: " + error);
                BuildForm();
                Problem("The server did not answer in time (" + error + "). Wait a minute and check whether the welcome email arrived. If it did not, tap Add patient again.");
            });
    }

    /// <summary>The server's error codes, in words a clinic understands.</summary>
    private static string Explain(string code, string description)
    {
        switch (code)
        {
            case "E0009": return "This email already has an AvaSci account. Each patient needs their own email address.";
            case "E0034": return "This subject ID is already used. Please choose another one.";
            case "E0028": return "This patient is already in this clinic.";
            case "E0030": return "That doctor is not in this clinic.";
            case "E0025": return "That clinic was not found.";
            default: return string.IsNullOrEmpty(description) ? code : description;
        }
    }

    private static void AddToLocalLists(string subject, string email, Clinic clinic, Doctor doctor)
    {
        var rm = ReferenceManager.instance;
        var patient = new Patient
        {
            DoctorName = doctor.DoctorName,
            PatientName = email.Split('@')[0],
            SubjectId = subject,
            ClinicId = clinic.ClinicId,
            ClinicName = clinic.ClinicName,
        };
        rm.LoginManager.signinResponse.result.patients.Add(patient);
        rm.commentQuestionnaire.PatientsDropDown.options.Add(new TMP_Dropdown.OptionData(subject));
        try { rm.reportSectionManager.FeedClinicData(); }
        catch (Exception ex) { Debug.LogWarning("[HomePatient] clinic list refresh: " + ex.Message); }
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
}
