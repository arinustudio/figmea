using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Modo de dispositivo de entrada soportado por el juego.
/// </summary>
public enum InputDeviceMode
{
    /// <summary>Entrada mediante teclado en PC.</summary>
    PC = 0,
    /// <summary>Entrada táctil mediante gestos swipe y pulsación prolongada en smartphone.</summary>
    Smartphone = 1
}

/// <summary>
/// Lector de entradas puro (sin MonoBehaviour) que traduce eventos de teclado y pantalla táctil a <see cref="PlayerCommand"/>.
/// Normaliza la distancia mínima de swipe usando milímetros físicos y <see cref="Screen.dpi"/>.
/// </summary>
public class InputWatcher
{
    private const float MillimetersPerInch = 25.4f;
    private const float MinSwipePixelsFloor = 10f;

    private float minSwipeMillimeters;
    private float fallbackDpi;
    private float requiredHoldTime;

    private Vector2 touchStartPos;
    private float holdTime;
    private bool isTouchActive;
    private bool isHoldingStop;
    private bool holdCancelledByMove;

    /// <summary>
    /// Crea una nueva instancia de <see cref="InputWatcher"/> con parámetros físicos para gestos táctiles.
    /// </summary>
    public InputWatcher(float minSwipeMillimeters = 6.5f, float fallbackDpi = 250f, float requiredHoldTime = 0.25f)
    {
        Configure(minSwipeMillimeters, fallbackDpi, requiredHoldTime);
    }

    /// <summary>
    /// Actualiza los parámetros de sensibilidad táctil en tiempo de ejecución o validación del Inspector.
    /// </summary>
    public void Configure(float minSwipeMillimeters, float fallbackDpi, float requiredHoldTime)
    {
        this.minSwipeMillimeters = Mathf.Max(1f, minSwipeMillimeters);
        this.fallbackDpi = Mathf.Max(72f, fallbackDpi);
        this.requiredHoldTime = Mathf.Max(0.05f, requiredHoldTime);
    }

    /// <summary>
    /// Reinicia el estado interno de seguimiento táctil (útil ante pérdida de foco, pausa o cambios de estado externos).
    /// </summary>
    public void Reset()
    {
        ResetTouchState();
    }

    /// <summary>
    /// Convierte el umbral configurado en milímetros a píxeles según el DPI real de la pantalla (o el fallback si <paramref name="screenDpi"/> es 0).
    /// </summary>
    public float GetMinSwipeDistancePixels(float screenDpi)
    {
        float effectiveDpi = screenDpi > 0f ? screenDpi : fallbackDpi;
        float pixels = (minSwipeMillimeters / MillimetersPerInch) * effectiveDpi;
        return Mathf.Max(MinSwipePixelsFloor, pixels);
    }

    /// <summary>
    /// Lee la entrada del frame actual según el dispositivo configurado y devuelve el <see cref="PlayerCommand"/> resultante.
    /// </summary>
    public PlayerCommand ReadInput(InputDeviceMode device, bool activeInput, float deltaTime)
    {
        if (!activeInput)
        {
            ResetTouchState();
            return PlayerCommand.None;
        }

        switch (device)
        {
            case InputDeviceMode.Smartphone:
                return ReadTouch(deltaTime, GetMinSwipeDistancePixels(Screen.dpi));
            case InputDeviceMode.PC:
                ResetTouchState();
                return ReadKeyboard();
            default:
                ResetTouchState();
                return PlayerCommand.None;
        }
    }

    /// <summary>
    /// Evalúa un gesto swipe entre dos posiciones en pantalla y determina el comando direccional correspondiente.
    /// </summary>
    public PlayerCommand EvaluateSwipe(Vector2 swipeStart, Vector2 swipeEnd, float minDistancePixels)
    {
        Vector2 delta = swipeEnd - swipeStart;
        if (delta.magnitude < minDistancePixels)
        {
            return PlayerCommand.None;
        }

        float absX = Mathf.Abs(delta.x);
        float absY = Mathf.Abs(delta.y);

        if (absY >= absX)
        {
            if (absY < minDistancePixels)
            {
                return PlayerCommand.None;
            }

            return delta.y > 0f ? PlayerCommand.Run : PlayerCommand.Slide;
        }

        if (absX < minDistancePixels)
        {
            return PlayerCommand.None;
        }

        return delta.x > 0f ? PlayerCommand.Right : PlayerCommand.Left;
    }

    /// <summary>
    /// Evalúa la muestra táctil del frame actual gestionando hold continuo para <see cref="PlayerCommand.Stop"/>,
    /// tolerancia a micro-movimientos (jitter) y supresión de swipes fantasma al soltar.
    /// </summary>
    public PlayerCommand EvaluateTouchFrame(
        bool isPressed,
        bool wasPressedThisFrame,
        bool wasReleasedThisFrame,
        bool wasCanceled,
        Vector2 position,
        float deltaTime,
        float minDistancePixels)
    {
        if (wasCanceled)
        {
            ResetTouchState();
            return PlayerCommand.None;
        }

        if (wasPressedThisFrame)
        {
            touchStartPos = position;
            holdTime = 0f;
            isTouchActive = true;
            isHoldingStop = false;
            holdCancelledByMove = false;

            if (wasReleasedThisFrame)
            {
                ResetTouchState();
                return PlayerCommand.None;
            }

            return PlayerCommand.None;
        }

        if (wasReleasedThisFrame)
        {
            if (!isTouchActive)
            {
                ResetTouchState();
                return PlayerCommand.None;
            }

            bool suppressSwipe = isHoldingStop;
            Vector2 startPos = touchStartPos;
            ResetTouchState();

            if (suppressSwipe)
            {
                return PlayerCommand.None;
            }

            return EvaluateSwipe(startPos, position, minDistancePixels);
        }

        if (!isPressed)
        {
            if (isTouchActive)
            {
                ResetTouchState();
            }
            return PlayerCommand.None;
        }

        if (!isTouchActive)
        {
            return PlayerCommand.None;
        }

        if (isHoldingStop)
        {
            return PlayerCommand.Stop;
        }

        if (!holdCancelledByMove)
        {
            if (Vector2.Distance(position, touchStartPos) >= minDistancePixels)
            {
                holdCancelledByMove = true;
                holdTime = 0f;
                return PlayerCommand.None;
            }

            holdTime += Mathf.Max(0f, deltaTime);
            if (holdTime >= requiredHoldTime)
            {
                isHoldingStop = true;
                return PlayerCommand.Stop;
            }
        }

        return PlayerCommand.None;
    }

    private PlayerCommand ReadKeyboard()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return PlayerCommand.None;
        }

        if (keyboard.upArrowKey.wasPressedThisFrame) return PlayerCommand.Run;
        if (keyboard.downArrowKey.wasPressedThisFrame) return PlayerCommand.Slide;
        if (keyboard.rightArrowKey.wasPressedThisFrame) return PlayerCommand.Right;
        if (keyboard.leftArrowKey.wasPressedThisFrame) return PlayerCommand.Left;
        if (keyboard.spaceKey.isPressed) return PlayerCommand.Stop;

        return PlayerCommand.None;
    }

    private PlayerCommand ReadTouch(float deltaTime, float minDistancePixels)
    {
        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen == null)
        {
            ResetTouchState();
            return PlayerCommand.None;
        }

        var touch = touchscreen.primaryTouch;
        var phase = touch.phase.ReadValue();
        bool wasCanceled = phase == UnityEngine.InputSystem.TouchPhase.Canceled;
        bool isPressed = touch.press.isPressed;
        bool wasPressedThisFrame = touch.press.wasPressedThisFrame;
        bool wasReleasedThisFrame = touch.press.wasReleasedThisFrame;
        Vector2 position = touch.position.ReadValue();

        return EvaluateTouchFrame(
            isPressed,
            wasPressedThisFrame,
            wasReleasedThisFrame,
            wasCanceled,
            position,
            deltaTime,
            minDistancePixels
        );
    }

    private void ResetTouchState()
    {
        touchStartPos = Vector2.zero;
        holdTime = 0f;
        isTouchActive = false;
        isHoldingStop = false;
        holdCancelledByMove = false;
    }
}
