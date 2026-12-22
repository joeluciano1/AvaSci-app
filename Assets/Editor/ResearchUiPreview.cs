using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Draws the runtime-built screens (patient mode, home-patient form) into PNGs at iPhone size, without Play
/// mode, so their layout can be checked from batchmode:
/// Unity -batchmode -quit -projectPath ... -executeMethod ResearchUiPreview.Render -out &lt;folder&gt;
/// Editor only; nothing here ships in the app.
/// </summary>
public static class ResearchUiPreview
{
    const int W = 1179, H = 2556;               // iPhone 15/16 Pro portrait, pixels
    const float SafeTop = 177f, SafeBottom = 102f;

    static string Arg(string name)
    {
        string[] a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }

    public static void Render()
    {
        string outDir = Arg("-out") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Desktop", "research-ui-preview");
        Directory.CreateDirectory(outDir);
        int code = 0;
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("PreviewCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.orthographic = true;
            cam.targetTexture = new RenderTexture(W, H, 24);

            var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

            // 1. Patient mode: start page
            {
                var go = new GameObject("PatientCaptureMode");
                var pcm = go.AddComponent<PatientCaptureMode>();
                var ui = NewUi("PatientModeCanvas");
                typeof(PatientCaptureMode).GetField("_ui", flags).SetValue(pcm, ui);
                typeof(PatientCaptureMode).GetField("_firstName", flags).SetValue(pcm, "");
                typeof(PatientCaptureMode).GetMethod("ShowHomePage", flags).Invoke(pcm, null);
                Snap(ui, cam, Path.Combine(outDir, "1-patient-start.png"), new Color32(0x22, 0x22, 0x22, 255));
                Snap(ui, cam, Path.Combine(outDir, "1b-patient-start-bottom.png"), new Color32(0x22, 0x22, 0x22, 255), scrollToBottom: true);
                UnityEngine.Object.DestroyImmediate(ui.gameObject);
                UnityEngine.Object.DestroyImmediate(go);
            }
            // 2. Countdown over the camera (camera simulated by a grey background)
            {
                var ui = NewUi("Overlay");
                ui.Show(ui.Overlay("7", "Walk to your start point, about 4 metres from the phone, and face it.", "Cancel", null));
                Snap(ui, cam, Path.Combine(outDir, "2-countdown.png"), new Color32(0x6B, 0x72, 0x80, 255));
                UnityEngine.Object.DestroyImmediate(ui.gameObject);
            }
            // 2b. Aiming the camera
            {
                var ui = NewUi("Aim");
                var root = ui.CameraCard("Aim the camera",
                    "Stand at the far end of the walking path, about 4 metres away, facing the phone. Point the back camera at you so your whole body, head to feet, is on the screen.",
                    new (string, bool, Action)[] { ("Ready", true, null), ("Switch camera", false, null), ("Cancel", false, null) }, out var status);
                status.text = "Whole body in view. Tap Ready.";
                status.color = new Color32(0x86, 0xEF, 0xAC, 0xFF);
                ui.Show(root);
                Snap(ui, cam, Path.Combine(outDir, "2b-aim.png"), new Color32(0x6B, 0x72, 0x80, 255));
                UnityEngine.Object.DestroyImmediate(ui.gameObject);
            }
            // 3. Sending
            {
                var ui = NewUi("Sending");
                ui.Show(ui.Message("Sending your walk", "Please keep the app open until this finishes.", spinner: true));
                Snap(ui, cam, Path.Combine(outDir, "3-sending.png"), Color.black);
                UnityEngine.Object.DestroyImmediate(ui.gameObject);
            }
            // 4. Could not be sent (three buttons)
            {
                var ui = NewUi("Failed");
                var p = ui.NewPage();
                ui.Title(p, "Your walk could not be sent");
                ui.Body(p, "The connection dropped while sending.");
                ui.Button(p, "Send again", true, null);
                ui.Button(p, "Record again", false, null);
                ui.Button(p, "Back", false, null);
                ui.Show(p);
                Snap(ui, cam, Path.Combine(outDir, "4-not-sent.png"), Color.black);
                UnityEngine.Object.DestroyImmediate(ui.gameObject);
            }
            // 4b. Thank you (as PatientCaptureMode.Send shows it)
            {
                var ui = NewUi("ThankYou");
                var p = ui.NewPage();
                ui.Title(p, "Thank you");
                ui.Body(p, "Your walk was sent to your care team. You can close the app now.");
                ui.Button(p, "Done", true, null);
                ui.Button(p, "Record again", false, null);
                ui.Show(p);
                Snap(ui, cam, Path.Combine(outDir, "4b-thank-you.png"), Color.black);
                UnityEngine.Object.DestroyImmediate(ui.gameObject);
            }
            // 4c. Patient added (as HomePatientForm.Submit shows it)
            {
                var ui = NewUi("Added");
                var p = ui.NewPage();
                ui.Title(p, "Patient added");
                ui.Body(p, "We emailed name@example.com their sign-in details.");
                ui.Body(p, "They install the Research Project AvaSci app on their iPhone and sign in. The app then shows them how to record their walk, and each walk they send appears here under Pre-op > Varus.");
                ui.Button(p, "Done", true, null);
                ui.Show(p);
                Snap(ui, cam, Path.Combine(outDir, "7-patient-added.png"), Color.black);
                UnityEngine.Object.DestroyImmediate(ui.gameObject);
            }
            // 5. Clinician: who records? and the home-patient form
            {
                var host = new GameObject("Create New Pateint");
                host.SetActive(false);
                var form = host.AddComponent<HomePatientForm>();
                var ui = NewUi("HomePatientCanvas");
                typeof(HomePatientForm).GetField("_ui", flags).SetValue(form, ui);
                typeof(HomePatientForm).GetMethod("ShowChooser", flags).Invoke(form, null);
                Snap(ui, cam, Path.Combine(outDir, "5-clinic-chooser.png"), Color.black);

                typeof(HomePatientForm).GetField("_clinics", flags).SetValue(form, new List<Clinic> { new Clinic { ClinicName = "Research Project", ClinicId = 4 } });
                typeof(HomePatientForm).GetField("_doctors", flags).SetValue(form, new List<Doctor>
                {
                    new Doctor { DoctorName = "skylaralewis", DoctorId = "d1", DoctorClinicId = 4 },
                    new Doctor { DoctorName = "ncbrown2002", DoctorId = "d2", DoctorClinicId = 4 }
                });
                typeof(HomePatientForm).GetField("_subGroup", flags).SetValue(form, 0);
                typeof(HomePatientForm).GetField("_side", flags).SetValue(form, 1);
                typeof(HomePatientForm).GetField("_doctorIndex", flags).SetValue(form, 0);
                typeof(HomePatientForm).GetMethod("BuildForm", flags).Invoke(form, null);
                Snap(ui, cam, Path.Combine(outDir, "6-home-patient-form.png"), Color.black);
                Snap(ui, cam, Path.Combine(outDir, "6b-home-patient-form-bottom.png"), Color.black, scrollToBottom: true);
                UnityEngine.Object.DestroyImmediate(ui.gameObject);
                UnityEngine.Object.DestroyImmediate(host);
            }
            File.WriteAllText(Path.Combine(outDir, "result.txt"), "ok\n");
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(outDir, "result.txt"), "failed: " + e + "\n");
            code = 1;
        }
        EditorApplication.Exit(code);
    }

    static RuntimeUi NewUi(string name)
    {
        var ui = RuntimeUi.Create(name, 100);
        // Simulate the iPhone safe area (notch and home bar).
        var safe = (RectTransform)ui.transform.Find("SafeArea");
        safe.anchorMin = new Vector2(0, SafeBottom / H);
        safe.anchorMax = new Vector2(1, 1 - SafeTop / H);
        safe.offsetMin = safe.offsetMax = Vector2.zero;
        return ui;
    }

    static void Snap(RuntimeUi ui, Camera cam, string file, Color background, bool scrollToBottom = false)
    {
        cam.backgroundColor = background;
        var canvas = ui.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = cam;
        canvas.planeDistance = 5;
        var scaler = ui.GetComponent<CanvasScaler>();
        scaler.enabled = false;
        float logW = Mathf.Log(W / 1080f, 2), logH = Mathf.Log(H / 1920f, 2);
        canvas.scaleFactor = Mathf.Pow(2, Mathf.Lerp(logW, logH, 0.5f));
        for (int i = 0; i < 4; i++)
        {
            Canvas.ForceUpdateCanvases();
            foreach (var t in ui.GetComponentsInChildren<TMP_Text>(true)) t.ForceMeshUpdate();
            foreach (var rt in ui.GetComponentsInChildren<RectTransform>(true)) LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        }
        if (scrollToBottom)
            foreach (var sr in ui.GetComponentsInChildren<ScrollRect>(true)) sr.verticalNormalizedPosition = 0f;
        Canvas.ForceUpdateCanvases();
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = cam.targetTexture;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        File.WriteAllBytes(file, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }
}
