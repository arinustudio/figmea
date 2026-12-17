using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector personalizado para <see cref="playerController"/> que facilita:
/// 1) Seleccionar <see cref="playerController.currentAxis"/> mediante lista de los 8 ejes válidos.
/// 2) Elegir explícitamente el carril inicial dentro del ancho de la banqueta.
/// 3) Alinear a Robert y/o la cámara de Cinemachine desde el Editor con soporte de Undo y toggle de auto-alineación en vivo.
/// </summary>
[CustomEditor(typeof(playerController))]
public class PlayerControllerEditor : Editor
{
    private SerializedProperty startingSidewalkProp;
    private SerializedProperty currentAxisProp;
    private SerializedProperty initialLaneIndexProp;
    private SerializedProperty snapToLaneOnStartProp;
    private SerializedProperty orientToAxisOnStartProp;
    private SerializedProperty laneSpacingProp;

    private void OnEnable()
    {
        startingSidewalkProp = serializedObject.FindProperty("startingSidewalk");
        currentAxisProp = serializedObject.FindProperty("currentAxis");
        initialLaneIndexProp = serializedObject.FindProperty("initialLaneIndex");
        snapToLaneOnStartProp = serializedObject.FindProperty("snapToLaneOnStart");
        orientToAxisOnStartProp = serializedObject.FindProperty("orientToAxisOnStart");
        laneSpacingProp = serializedObject.FindProperty("laneSpacing");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        playerController player = (playerController)target;

        string prevAxis = currentAxisProp.stringValue;
        UnityEngine.Object prevSidewalk = startingSidewalkProp.objectReferenceValue;
        int prevLane = initialLaneIndexProp.intValue;
        float prevSpacing = laneSpacingProp.floatValue;

        DrawPropertiesExcluding(
            serializedObject,
            "m_Script",
            "currentAxis",
            "initialLaneIndex",
            "snapToLaneOnStart",
            "orientToAxisOnStart"
        );

        // Sección de eje y carril inicial
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Axis & Initial Lane Placement", EditorStyles.boldLabel);

        string[] validAxes = RailAxis.ValidNames;
        int currentAxisIndex = Array.IndexOf(validAxes, currentAxisProp.stringValue);
        if (currentAxisIndex < 0)
        {
            currentAxisIndex = 0;
        }

        int selectedAxisIndex = EditorGUILayout.Popup("Current Axis", currentAxisIndex, validAxes);
        if (selectedAxisIndex >= 0 && selectedAxisIndex < validAxes.Length)
        {
            currentAxisProp.stringValue = validAxes[selectedAxisIndex];
        }

        banquetaData sidewalk = startingSidewalkProp.objectReferenceValue as banquetaData;
        int maxLane = sidewalk != null ? Mathf.Max(0, sidewalk.LaneCount - 1) : 4;
        initialLaneIndexProp.intValue = EditorGUILayout.IntSlider("Initial Lane Index", initialLaneIndexProp.intValue, 0, maxLane);

        EditorGUILayout.PropertyField(snapToLaneOnStartProp, new GUIContent("Snap To Lane On Start"));
        EditorGUILayout.PropertyField(orientToAxisOnStartProp, new GUIContent("Orient To Axis On Start"));

        serializedObject.ApplyModifiedProperties();

        bool placementChanged =
            prevAxis != currentAxisProp.stringValue ||
            prevSidewalk != startingSidewalkProp.objectReferenceValue ||
            prevLane != initialLaneIndexProp.intValue ||
            !Mathf.Approximately(prevSpacing, laneSpacingProp.floatValue);

        cameraController linkedCamera = CameraControllerEditor.FindCameraForPlayer(player);

        // Sección de sincronización de cámara en el Editor
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Editor Alignment Tools", EditorStyles.boldLabel);

        if (linkedCamera != null)
        {
            bool newAutoAlign = EditorGUILayout.Toggle(
                new GUIContent("Auto-Align Camera in Editor", "Realinea automáticamente la cámara al cambiar el eje o la banqueta en el Inspector (cero impacto en Play Mode)."),
                linkedCamera.AutoAlignInEditor
            );

            if (newAutoAlign != linkedCamera.AutoAlignInEditor)
            {
                Undo.RecordObject(linkedCamera, "Toggle Auto-Align Camera in Editor");
                linkedCamera.AutoAlignInEditor = newAutoAlign;
                EditorUtility.SetDirty(linkedCamera);

                if (newAutoAlign && !Application.isPlaying)
                {
                    CameraControllerEditor.AlignCameraWithUndo(linkedCamera);
                }
            }

            if (placementChanged && !Application.isPlaying && linkedCamera.AutoAlignInEditor)
            {
                CameraControllerEditor.AlignCameraWithUndo(linkedCamera);
            }
        }
        else
        {
            EditorGUILayout.HelpBox("No se encontró un cameraController en la escena para alinear la cámara.", MessageType.Info);
        }

        EditorGUILayout.Space(4f);
        if (GUILayout.Button("Snap Robert to Lane & Axis", GUILayout.Height(26f)))
        {
            SnapPlayerWithUndo(player);
            if (!Application.isPlaying && linkedCamera != null && linkedCamera.AutoAlignInEditor)
            {
                CameraControllerEditor.AlignCameraWithUndo(linkedCamera);
            }
        }

        using (new EditorGUI.DisabledScope(linkedCamera == null))
        {
            if (GUILayout.Button("Align Camera to Robert Axis", GUILayout.Height(24f)))
            {
                CameraControllerEditor.AlignCameraWithUndo(linkedCamera);
            }

            if (GUILayout.Button("Align Robert & Camera", GUILayout.Height(26f)))
            {
                SnapPlayerWithUndo(player);
                CameraControllerEditor.AlignCameraWithUndo(linkedCamera);
            }
        }
    }

    private static void SnapPlayerWithUndo(playerController player)
    {
        if (player == null)
        {
            return;
        }

        Undo.RecordObject(player.transform, "Snap Robert to Lane & Axis");
        player.SnapToConfiguredLane();
        EditorUtility.SetDirty(player.transform);
        SceneView.RepaintAll();
    }
}
