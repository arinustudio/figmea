using UnityEngine;

/// <summary>
/// Singleton coordinador de entrada global y eventos de rotación de cámara en la escena.
/// </summary>
[DefaultExecutionOrder(-100)]
public class GameMaster : MonoBehaviour
{
    /// <summary>Instancia global activa de GameMaster.</summary>
    public static GameMaster Instance { get; private set; }

    [Header("Input Settings")]
    /// <summary>Dispositivo de entrada activo (PC o Smartphone).</summary>
    public InputDeviceMode device = InputDeviceMode.PC;

    /// <summary>Habilita o bloquea temporalmente la lectura de entrada del jugador.</summary>
    public bool activeInput = true;

    /// <summary>Distancia física mínima en milímetros para reconocer un swipe táctil.</summary>
    [SerializeField, Min(1f)] private float minSwipeMillimeters = 6.5f;

    /// <summary>DPI de respaldo cuando Screen.dpi devuelve 0 (ej. Editor o dispositivos sin reporte).</summary>
    [SerializeField, Min(72f)] private float fallbackDpi = 250f;

    /// <summary>Tiempo en segundos de pulsación sostenida requerido para emitir el comando Stop continuo en táctil.</summary>
    [SerializeField, Min(0.05f)] private float requiredHoldTime = 0.25f;

    [Header("Runtime State")]
    /// <summary>Comando de entrada detectado en el frame actual.</summary>
    public PlayerCommand currentInput = PlayerCommand.None;

    /// <summary>Ángulo de rotación pendiente (en grados) para que la cámara ejecute un giro de esquina.</summary>
    public float cameraRotation = 0f;

    private InputWatcher inputWatcher;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
            return;
        }

        inputWatcher = new InputWatcher(minSwipeMillimeters, fallbackDpi, requiredHoldTime);
    }

    private void OnValidate()
    {
        inputWatcher?.Configure(minSwipeMillimeters, fallbackDpi, requiredHoldTime);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            inputWatcher?.Reset();
            currentInput = PlayerCommand.None;
        }
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus)
        {
            inputWatcher?.Reset();
            currentInput = PlayerCommand.None;
        }
    }

    private void Update()
    {
        currentInput = inputWatcher.ReadInput(device, activeInput, Time.deltaTime);
    }
}
