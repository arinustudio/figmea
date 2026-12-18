using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector personalizado para <see cref="NPCController"/> que facilita:
/// 1) Aplicar presets de velocidad (Lento / Estándar / Rápido) permitiendo editar libremente el valor numérico.
/// 2) Elegir el carril exacto dentro del ancho de la banqueta o activar Carril Irregular con desplazamiento perpendicular libre.
/// 3) Alinear el NPC con un clic en la vista Scene.
/// </summary>
[CustomEditor(typeof(NPCController))]
[CanEditMultipleObjects]
public class NPCControllerEditor : Editor
{
    private SerializedProperty archetypeProp;
    private SerializedProperty suddenStopSettingsProp;
    private SerializedProperty lateLaneChangeSettingsProp;
    private SerializedProperty indecisiveSettingsProp;
    private SerializedProperty perpendicularSettingsProp;
    private SerializedProperty smartSettingsProp;
    private SerializedProperty interceptorSettingsProp;
    private SerializedProperty speedPresetProp;
    private SerializedProperty moveSpeedProp;
    private SerializedProperty startingSidewalkProp;
    private SerializedProperty irregularLaneProp;
    private SerializedProperty laneIndexProp;
    private SerializedProperty irregularLateralOffsetProp;
    private SerializedProperty overrideActivationDistanceProp;
    private SerializedProperty customActivationDistanceProp;
    private SerializedProperty overrideDespawnDistanceProp;
    private SerializedProperty customDespawnDistanceProp;

    private void OnEnable()
    {
        archetypeProp = serializedObject.FindProperty("archetype");
        suddenStopSettingsProp = serializedObject.FindProperty("suddenStopSettings");
        lateLaneChangeSettingsProp = serializedObject.FindProperty("lateLaneChangeSettings");
        indecisiveSettingsProp = serializedObject.FindProperty("indecisiveSettings");
        perpendicularSettingsProp = serializedObject.FindProperty("perpendicularSettings");
        smartSettingsProp = serializedObject.FindProperty("smartSettings");
        interceptorSettingsProp = serializedObject.FindProperty("interceptorSettings");
        speedPresetProp = serializedObject.FindProperty("speedPreset");
        moveSpeedProp = serializedObject.FindProperty("moveSpeed");
        startingSidewalkProp = serializedObject.FindProperty("startingSidewalk");
        irregularLaneProp = serializedObject.FindProperty("irregularLane");
        laneIndexProp = serializedObject.FindProperty("laneIndex");
        irregularLateralOffsetProp = serializedObject.FindProperty("irregularLateralOffset");
        overrideActivationDistanceProp = serializedObject.FindProperty("overrideActivationDistance");
        customActivationDistanceProp = serializedObject.FindProperty("customActivationDistance");
        overrideDespawnDistanceProp = serializedObject.FindProperty("overrideDespawnDistance");
        customDespawnDistanceProp = serializedObject.FindProperty("customDespawnDistance");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        NPCController npc = (NPCController)target;
        NPCSpeedPreset previousPreset = (NPCSpeedPreset)speedPresetProp.enumValueIndex;
        float previousSpeed = moveSpeedProp.floatValue;

        // Dibujar todas las propiedades excepto las que personalizamos condicionalmente
        DrawPropertiesExcluding(
            serializedObject,
            "m_Script",
            "speedPreset",
            "moveSpeed",
            "irregularLane",
            "laneIndex",
            "irregularLateralOffset",
            "customActivationDistance",
            "customDespawnDistance",
            "suddenStopSettings",
            "lateLaneChangeSettings",
            "indecisiveSettings",
            "perpendicularSettings",
            "smartSettings",
            "interceptorSettings"
        );

        // Campos condicionales de overrides de ciclo de vida
        if (overrideActivationDistanceProp.boolValue)
        {
            EditorGUILayout.PropertyField(customActivationDistanceProp);
        }

        if (overrideDespawnDistanceProp.boolValue)
        {
            EditorGUILayout.PropertyField(customDespawnDistanceProp);
        }

        // Sección de Velocidad (Preset + valor libre)
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Speed Configuration", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(speedPresetProp);

        NPCSpeedPreset currentPreset = (NPCSpeedPreset)speedPresetProp.enumValueIndex;
        if (currentPreset != previousPreset && currentPreset != NPCSpeedPreset.Custom)
        {
            float presetSpeed = npc.ProfileData != null
                ? npc.ProfileData.GetSpeedForPreset(currentPreset, moveSpeedProp.floatValue)
                : NPCData.GetFallbackSpeedForPreset(currentPreset, moveSpeedProp.floatValue);
            moveSpeedProp.floatValue = presetSpeed;
            previousSpeed = presetSpeed;
        }

        EditorGUILayout.PropertyField(moveSpeedProp);

        // Si el usuario editó moveSpeed manualmente distinto al preset, pasar a Custom sin perder su valor
        if (!Mathf.Approximately(moveSpeedProp.floatValue, previousSpeed) && currentPreset != NPCSpeedPreset.Custom)
        {
            speedPresetProp.enumValueIndex = (int)NPCSpeedPreset.Custom;
        }

        // Sección de Carril / Carril Irregular
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Lane & Irregular Placement", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(irregularLaneProp);

        banquetaData sidewalk = startingSidewalkProp.objectReferenceValue as banquetaData;
        if (irregularLaneProp.boolValue)
        {
            EditorGUILayout.PropertyField(irregularLateralOffsetProp, new GUIContent("Irregular Lateral Offset (m)"));
            if (sidewalk != null)
            {
                float halfWidth = sidewalk.LaneCount * 2f * 0.5f;
                EditorGUILayout.HelpBox(
                    $"Modo Carril Irregular activo. Rango aproximado de '{sidewalk.name}' ({sidewalk.LaneCount} carriles): [{-halfWidth:0.0} m, +{halfWidth:0.0} m] respecto al centro.",
                    MessageType.Info
                );
            }
        }
        else
        {
            if (sidewalk != null)
            {
                int maxLane = Mathf.Max(0, sidewalk.LaneCount - 1);
                laneIndexProp.intValue = EditorGUILayout.IntSlider("Lane Index", laneIndexProp.intValue, 0, maxLane);
            }
            else
            {
                EditorGUILayout.PropertyField(laneIndexProp);
            }
        }

        // Sección condicional de Arquetipo Reactivo
        NPCArchetype selectedArchetype = (NPCArchetype)archetypeProp.enumValueIndex;
        if (selectedArchetype != NPCArchetype.Standard)
        {
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Archetype Configuration", EditorStyles.boldLabel);

            switch (selectedArchetype)
            {
                case NPCArchetype.SuddenStop:
                    EditorGUILayout.PropertyField(suddenStopSettingsProp, new GUIContent("Sudden Stop (Freno en seco)"), true);
                    break;

                case NPCArchetype.LateLaneChange:
                    DrawLateLaneChangeSettings(sidewalk);
                    break;

                case NPCArchetype.Indecisive:
                    EditorGUILayout.PropertyField(indecisiveSettingsProp, new GUIContent("Indecisive (Bloqueador / Espejo)"), true);
                    break;

                case NPCArchetype.Perpendicular:
                    EditorGUILayout.PropertyField(perpendicularSettingsProp, new GUIContent("Perpendicular (Cruce ±90°)"), true);
                    break;

                case NPCArchetype.Smart:
                    EditorGUILayout.PropertyField(smartSettingsProp, new GUIContent("Smart (Esquiva Peatones / Carrera)"), true);
                    break;

                case NPCArchetype.Interceptor:
                    EditorGUILayout.PropertyField(interceptorSettingsProp, new GUIContent("Interceptor (Corre o Habla)"), true);
                    break;
            }
        }

        serializedObject.ApplyModifiedProperties();

        // Botón rápido para alinear en la escena
        EditorGUILayout.Space(8f);
        if (GUILayout.Button("Snap NPC to Lane / Offset", GUILayout.Height(26f)))
        {
            foreach (Object obj in targets)
            {
                NPCController controller = (NPCController)obj;
                Undo.RecordObject(controller.transform, "Snap NPC to Lane");
                controller.SnapToConfiguredLane();
                EditorUtility.SetDirty(controller.transform);
            }
        }
    }

    private void DrawLateLaneChangeSettings(banquetaData sidewalk)
    {
        SerializedProperty triggerDist = lateLaneChangeSettingsProp.FindPropertyRelative("triggerDistance");
        SerializedProperty minTriggerDist = lateLaneChangeSettingsProp.FindPropertyRelative("minTriggerDistance");
        SerializedProperty dynamicTarget = lateLaneChangeSettingsProp.FindPropertyRelative("dynamicTargetPlayerLane");
        SerializedProperty targetLane = lateLaneChangeSettingsProp.FindPropertyRelative("targetLaneIndex");
        SerializedProperty customDuration = lateLaneChangeSettingsProp.FindPropertyRelative("customLaneChangeDuration");

        EditorGUI.indentLevel++;
        EditorGUILayout.PropertyField(triggerDist);
        EditorGUILayout.PropertyField(minTriggerDist);
        EditorGUILayout.PropertyField(dynamicTarget, new GUIContent("Dynamic Target Player Lane"));

        if (!dynamicTarget.boolValue)
        {
            if (sidewalk != null)
            {
                int maxLane = Mathf.Max(0, sidewalk.LaneCount - 1);
                targetLane.intValue = EditorGUILayout.IntSlider("Target Lane Index", targetLane.intValue, 0, maxLane);
            }
            else
            {
                EditorGUILayout.PropertyField(targetLane);
            }
        }

        EditorGUILayout.PropertyField(customDuration);
        EditorGUI.indentLevel--;
    }
}
