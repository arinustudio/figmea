using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector personalizado para <see cref="cameraController"/> que permite alinear la cámara en el Editor
/// al eje de Robert, capturar el offset estético desde <see cref="CinemachinePanTilt"/> y activar la auto-alineación en vivo.
/// </summary>
[CustomEditor(typeof(cameraController))]
public class CameraControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        cameraController cam = (cameraController)target;

        EditorGUI.BeginChangeCheck();
        DrawDefaultInspector();
        bool changed = EditorGUI.EndChangeCheck();

        playerController player = cam.ResolvePlayerController();
        if (player != null)
        {
            RailAxis axis = Application.isPlaying ? player.CurrentAxis : player.ResolveInitialAxis();
            float previewPan = Mathf.Repeat(axis.YawDegrees + cam.standardPan + 180f, 360f) - 180f;
            EditorGUILayout.Space(4f);
            EditorGUILayout.HelpBox(
                $"Target: '{player.name}' | Eje: {axis.Name} ({axis.YawDegrees:0.#}°) | Pan resultante: {previewPan:0.##}° (offset {cam.standardPan:+0.##;-0.##;0}°)",
                MessageType.Info
            );
        }
        else
        {
            EditorGUILayout.Space(4f);
            EditorGUILayout.HelpBox(
                "No se encontró un playerController en el TrackingTarget ni en la escena.",
                MessageType.Warning
            );
        }

        if (changed && !Application.isPlaying && cam.AutoAlignInEditor)
        {
            AlignCameraWithUndo(cam);
        }

        EditorGUILayout.Space(8f);
        if (GUILayout.Button("Align Camera to Robert Axis", GUILayout.Height(26f)))
        {
            AlignCameraWithUndo(cam);
        }

        if (GUILayout.Button("Capture Offset from Current PanTilt", GUILayout.Height(22f)))
        {
            CaptureOffsetWithUndo(cam);
        }
    }

    /// <summary>
    /// Alinea la cámara en Cinemachine registrando el cambio en Undo y refrescando Scene View y Game View al instante.
    /// </summary>
    public static void AlignCameraWithUndo(cameraController cam)
    {
        if (cam == null)
        {
            return;
        }

        CinemachinePanTilt panTilt = cam.GetComponent<CinemachinePanTilt>();
        CinemachineCamera vcam = cam.GetComponent<CinemachineCamera>();

        if (panTilt != null)
        {
            Undo.RecordObject(panTilt, "Align Camera to Robert Axis");
        }
        Undo.RecordObject(cam, "Align Camera to Robert Axis");
        Undo.RecordObject(cam.transform, "Align Camera to Robert Axis");

        if (!cam.AlignToPlayerAxis(snapImmediately: true))
        {
            return;
        }

        if (panTilt != null)
        {
            EditorUtility.SetDirty(panTilt);
        }
        if (vcam != null)
        {
            EditorUtility.SetDirty(vcam);
        }
        EditorUtility.SetDirty(cam);
        EditorUtility.SetDirty(cam.transform);

        if (!Application.isPlaying)
        {
            RefreshEditorCinemachine();
        }
    }

    /// <summary>
    /// Guarda el valor actual de <see cref="CinemachinePanTilt"/> como offset estético relativo al eje de Robert.
    /// </summary>
    public static void CaptureOffsetWithUndo(cameraController cam)
    {
        if (cam == null)
        {
            return;
        }

        Undo.RecordObject(cam, "Capture Camera Pan/Tilt Offset");
        if (cam.CaptureOffsetFromPanTilt())
        {
            EditorUtility.SetDirty(cam);
        }
    }

    /// <summary>
    /// Encuentra el <see cref="cameraController"/> asociado al jugador indicado (o el primero activo en la escena).
    /// </summary>
    public static cameraController FindCameraForPlayer(playerController player)
    {
        cameraController[] cameras = Object.FindObjectsByType<cameraController>();
        cameraController fallback = null;

        for (int i = 0; i < cameras.Length; i++)
        {
            cameraController candidate = cameras[i];
            if (candidate == null)
            {
                continue;
            }

            if (fallback == null)
            {
                fallback = candidate;
            }

            if (player != null && candidate.ResolvePlayerController() == player)
            {
                return candidate;
            }
        }

        return fallback;
    }

    private static void RefreshEditorCinemachine()
    {
        CinemachineBrain[] brains = Object.FindObjectsByType<CinemachineBrain>();
        for (int i = 0; i < brains.Length; i++)
        {
            if (brains[i] != null && brains[i].isActiveAndEnabled &&
                brains[i].UpdateMethod == CinemachineBrain.UpdateMethods.ManualUpdate)
            {
                brains[i].ManualUpdate();
            }
        }

        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }
}
