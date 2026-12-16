using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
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
        _clinicIndex = 0;
        PickDefaultDoctor();
        BuildForm();
    }

    private void PickDefaultDoctor()
    {
        var result = ReferenceManager.instance.LoginManager.signinResponse.result;
        long clinicId = _clinics[_clinicIndex].ClinicId;
        _doctors = (result.doctors ?? new List<Doctor>()).Where(d => d.DoctorClinicId == clinicId)
            .GroupBy(d => d.DoctorId).Select(g => g.First()).ToList();
        string me = GeneralStaticManager.GlobalVar.ContainsKey("UserName") ? GeneralStaticManager.GlobalVar["UserName"] : "";
        int mine = _doctors.FindIndex(d => string.Equals(d.DoctorName, me, StringComparison.OrdinalIgnoreCase));
        _doctorIndex = mine >= 0 ? mine : 0;
    }

    private void BuildForm()
    {
        string email = _email != null ? _email.text : "";
        string subject = _subject != null ? _subject.text : "";

        var p = Ui.NewPage();
        Ui.Title(p, "Patient who records at home");
        _status = Ui.Body(p, "", small: true);
        _status.color = RuntimeUi.Danger;
        _status.gameObject.SetActive(false);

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
            Ui.Button(p, _clinics[_clinicIndex].ClinicName + "   (tap to change)", false, () =>
            {
                _clinicIndex = (_clinicIndex + 1) % _clinics.Count;
                PickDefaultDoctor();
                BuildForm();
            });

        Ui.Label(p, "Doctor");
        if (_doctors.Count == 0)
            Ui.Body(p, "This clinic has no doctor yet.");
        else if (_doctors.Count == 1)
            Ui.Body(p, _doctors[0].DoctorName);
        else
            Ui.Button(p, _doctors[_doctorIndex].DoctorName + "   (tap to change)", false, () =>
            {
                _doctorIndex = (_doctorIndex + 1) % _doctors.Count;
                BuildForm();
            });

        Ui.Label(p, "Pre-op group");
        Ui.Choice(p, PreOpSubGroups, _subGroup, i => _subGroup = i);

        Ui.Label(p, "Side of the operation");
        Ui.Choice(p, new[] { "Left", "Right" }, _side, i => _side = i);

        Ui.Button(p, "Add patient", true, Submit);
        Ui.Button(p, "Cancel", false, () => { Close(); ResetForm(); });
        Ui.Show(p);
    }

    private void ResetForm()
    {
        _email = _subject = null;
        _subGroup = _side = -1;
    }

    private void Problem(string text)
    {
        _status.text = text;
        _status.gameObject.SetActive(true);
    }

    private void Submit()
    {
        string email = (_email.text ?? "").Trim();
        string subject = (_subject.text ?? "").Trim();
        if (email.Length < 5 || !email.Contains("@") || !email.Substring(email.IndexOf('@')).Contains("."))
        { Problem("Please enter the patient's email address."); return; }
        if (subject.Length == 0) { Problem("Please enter a subject ID."); return; }
        if (_doctors.Count == 0) { Problem("This clinic has no doctor yet."); return; }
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
        Ui.Show(Ui.Message("Adding the patient", "One moment.", spinner: true));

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
                    string reasons = r?.errorMessages != null
                        ? string.Join("\n", r.errorMessages.Select(e => $"{e.code} {e.description}"))
                        : "Unknown error";
                    BuildForm();
                    Problem("The patient was not added.\n" + reasons);
                }
            },
            onError: error =>
            {
                BuildForm();
                Problem("The patient was not added: " + error);
            });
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
