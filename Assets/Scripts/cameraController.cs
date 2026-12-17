using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Controla el ángulo Pan/Tilt de la <see cref="CinemachineCamera"/> respecto al eje activo de Robert,
/// manteniendo el offset estético configurado y ejecutando las rotaciones elásticas en esquinas.
/// </summary>
public class cameraController : MonoBehaviour
{
    [Header("Target")]
    /// <summary>Referencia opcional al jugador. Si es null se resuelve automáticamente desde CinemachineCamera.Target.TrackingTarget.</summary>
    [SerializeField] private playerController playerTarget;

    [Header("Aesthetic Framing Offset")]
    /// <summary>Offset angular horizontal (en grados) aplicado sobre el eje hacia el que mira Robert (ej. -5.4°).</summary>
    public float standardPan = -5.4f;

    /// <summary>Inclinación vertical (Tilt) deseada para la cámara.</summary>
    public float tilt = 4.5f;

    /// <summary>Velocidad de referencia para rotaciones.</summary>
    public float rotationSpeed = 3f;

    [Header("Alignment Options")]
    /// <summary>Si es verdadero, al iniciar Play Mode alinea instantáneamente la cámara al eje inicial de Robert.</summary>
    [SerializeField] private bool alignToPlayerOnStart = true;

    /// <summary>Si es verdadero, al alinear también sincroniza TiltAxis.Value con <see cref="tilt"/>.</summary>
    [SerializeField] private bool applyTiltOnAlign = true;

    /// <summary>Si es verdadero, al cambiar el eje/banqueta en el Inspector del Editor la cámara se realinea automáticamente (sin costo en Play Mode).</summary>
    [SerializeField] private bool autoAlignInEditor = false;

    [Header("Runtime Debug")]
    /// <summary>Ángulo Pan objetivo actual en espacio de mundo ([-180, 180]).</summary>
    public float targetPan;

    private CinemachineCamera vcam;
    private CinemachinePanTilt panTilt;
    private Coroutine rotateCoroutine;

    /// <summary>Indica si la cámara debe realinearse automáticamente al editar propiedades en el Inspector.</summary>
    public bool AutoAlignInEditor
    {
        get => autoAlignInEditor;
        set => autoAlignInEditor = value;
    }

    private void Awake()
    {
        CacheComponents();
    }

    private void Start()
    {
        CacheComponents();

        if (panTilt == null)
        {
            Debug.LogError("No se encontró el componente CinemachinePanTilt en este GameObject.", this);
            return;
        }

        if (alignToPlayerOnStart)
        {
            AlignToPlayerAxis(snapImmediately: true);
        }
        else
        {
            targetPan = NormalizeAngle180(panTilt.PanAxis.Value);
        }
    }

    private void Update()
    {
        if (GameMaster.Instance == null || panTilt == null)
        {
            return;
        }

        float rotation = GameMaster.Instance.cameraRotation;
        if (Mathf.Abs(rotation) > 0.001f)
        {
            rotate(rotation);
            if (rotateCoroutine != null)
            {
                StopCoroutine(rotateCoroutine);
            }
            rotateCoroutine = StartCoroutine(RotateRoutine());
            GameMaster.Instance.cameraRotation = 0f;
        }
    }

    /// <summary>
    /// Suma un delta de rotación en grados al Pan objetivo normalizado en [-180, 180].
    /// </summary>
    public void rotate(float grades)
    {
        targetPan = NormalizeAngle180(targetPan + grades);
    }

    /// <summary>
    /// Resuelve la referencia a <see cref="playerController"/> desde el campo asignado, el TrackingTarget de Cinemachine o la escena.
    /// </summary>
    public playerController ResolvePlayerController()
    {
        if (playerTarget != null)
        {
            return playerTarget;
        }

        CacheComponents();
        if (vcam != null && vcam.Target.TrackingTarget != null)
        {
            playerController fromTarget = vcam.Target.TrackingTarget.GetComponentInParent<playerController>();
            if (fromTarget != null)
            {
                return fromTarget;
            }
        }

        return FindAnyObjectByType<playerController>();
    }

    /// <summary>
    /// Alinea la cámara en Cinemachine al eje de Robert aplicando el offset estético <see cref="standardPan"/> y opcionalmente <see cref="tilt"/>.
    /// Funciona tanto en Edit Mode como en Play Mode.
    /// </summary>
    [ContextMenu("Align Camera to Robert Axis")]
    public bool AlignToPlayerAxis(bool snapImmediately = true)
    {
        CacheComponents();
        if (panTilt == null)
        {
            return false;
        }

        playerController player = ResolvePlayerController();
        if (player == null)
        {
            return false;
        }

        RailAxis axis = Application.isPlaying ? player.CurrentAxis : player.ResolveInitialAxis();
        float desiredPan = NormalizeAngle180(axis.YawDegrees + standardPan);

        targetPan = desiredPan;
        panTilt.PanAxis.Value = desiredPan;

        if (applyTiltOnAlign)
        {
            panTilt.TiltAxis.Value = tilt;
        }

        if (snapImmediately && vcam != null)
        {
            vcam.PreviousStateIsValid = false;
            vcam.UpdateCameraState(Vector3.up, -1f);
        }

        return true;
    }

    /// <summary>
    /// Captura el valor actual de PanAxis y TiltAxis en <see cref="CinemachinePanTilt"/> y lo guarda como offset estético relativo al eje de Robert.
    /// </summary>
    [ContextMenu("Capture Offset From PanTilt")]
    public bool CaptureOffsetFromPanTilt()
    {
        CacheComponents();
        if (panTilt == null)
        {
            return false;
        }

        playerController player = ResolvePlayerController();
        if (player == null)
        {
            return false;
        }

        RailAxis axis = Application.isPlaying ? player.CurrentAxis : player.ResolveInitialAxis();
        standardPan = Mathf.DeltaAngle(axis.YawDegrees, panTilt.PanAxis.Value);
        tilt = panTilt.TiltAxis.Value;
        targetPan = NormalizeAngle180(panTilt.PanAxis.Value);
        return true;
    }

    private void CacheComponents()
    {
        if (vcam == null)
        {
            vcam = GetComponent<CinemachineCamera>();
        }

        if (panTilt == null)
        {
            panTilt = GetComponent<CinemachinePanTilt>();
        }
    }

    private static float NormalizeAngle180(float angle)
    {
        float normalized = Mathf.Repeat(angle + 180f, 360f) - 180f;
        return Mathf.Approximately(normalized, -180f) ? 180f : normalized;
    }

    private IEnumerator RotateRoutine()
    {
        float startPan = panTilt.PanAxis.Value;
        float delta = Mathf.DeltaAngle(startPan, targetPan);
        float elapsed = 0f;
        float duration = 0.4f;
        float durationTwo = 0.2f;
        float durationThree = 0.1f;
        float targetPanOne = targetPan + delta * 0.2f;
        float targetPanTwo = targetPan - delta * 0.1f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            panTilt.PanAxis.Value = Mathf.LerpAngle(startPan, targetPanOne, t * t);
            yield return null;
        }

        elapsed = 0f;
        while (elapsed < durationTwo)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / durationTwo);
            panTilt.PanAxis.Value = Mathf.LerpAngle(targetPanOne, targetPanTwo, t * t);
            yield return null;
        }

        elapsed = 0f;
        while (elapsed < durationThree)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / durationThree);
            panTilt.PanAxis.Value = Mathf.LerpAngle(targetPanTwo, targetPan, t * t);
            yield return null;
        }

        panTilt.PanAxis.Value = NormalizeAngle180(targetPan);
        rotateCoroutine = null;
    }
}
