using UnityEngine;

/// <summary>
/// Encapsula la física de movimiento horizontal, el alineado a carril y la rotación física de giros en esquinas.
/// </summary>
public class PlayerMotor
{
    /// <summary>Rigidbody raíz del jugador sobre el cual se aplican velocidades y rotaciones físicas.</summary>
    private readonly Rigidbody rigidbody;

    /// <summary>Transform raíz del jugador usado para obtener los vectores forward y right.</summary>
    private readonly Transform rootTransform;

    /// <summary>Datos de velocidades del personaje (regularSpeed, boostedSpeed).</summary>
    private readonly CharacterData characterData;

    /// <summary>Indica si hay una interpolación de rotación de esquina actualmente en curso.</summary>
    private bool isRotatingTurn;

    /// <summary>Ángulo Y inicial al comenzar la rotación de esquina.</summary>
    private float turnStartYaw;

    /// <summary>Ángulo Y objetivo al finalizar la rotación de esquina.</summary>
    private float turnTargetYaw;

    /// <summary>Tiempo acumulado transcurrido durante la rotación de esquina actual.</summary>
    private float turnElapsed;

    /// <summary>Duración total configurada para completar la rotación de esquina.</summary>
    private float turnDuration;

    /// <summary>Verdadero mientras el motor está ejecutando la rotación física de una esquina.</summary>
    public bool IsRotatingTurn => isRotatingTurn;

    /// <summary>
    /// Inicializa el motor físico con las referencias al cuerpo rígido, transform raíz y datos del personaje.
    /// </summary>
    public PlayerMotor(Rigidbody rigidbody, Transform rootTransform, CharacterData characterData)
    {
        this.rigidbody = rigidbody;
        this.rootTransform = rootTransform;
        this.characterData = characterData;
    }

    /// <summary>
    /// Calcula y aplica la velocidad horizontal según el <see cref="PlayerState"/> activo, multiplicador de acción y progreso de frenado.
    /// </summary>
    public void ApplyMovement(PlayerState state, float speedMultiplier = 1f, float brakingProgress = 0f)
    {
        Vector3 horizontalVelocity;
        switch (state)
        {
            case PlayerState.Stopped:
            case PlayerState.Turning:
                horizontalVelocity = Vector3.zero;
                break;

            case PlayerState.Boosted:
                horizontalVelocity = rootTransform.forward * characterData.ActiveBoostSpeed;
                break;

            case PlayerState.Sliding:
                horizontalVelocity = rootTransform.forward * (characterData.boostedSpeed * Mathf.Max(1f, speedMultiplier));
                break;

            case PlayerState.MovingLeft:
                horizontalVelocity = -rootTransform.right * (characterData.boostedSpeed * Mathf.Max(1f, speedMultiplier));
                break;

            case PlayerState.MovingRight:
                horizontalVelocity = rootTransform.right * (characterData.boostedSpeed * Mathf.Max(1f, speedMultiplier));
                break;

            case PlayerState.Braking:
                horizontalVelocity = rootTransform.forward * Mathf.Lerp(characterData.ActiveBoostSpeed, 0f, Mathf.Clamp01(brakingProgress));
                break;

            case PlayerState.Running:
            default:
                horizontalVelocity = rootTransform.forward * characterData.regularSpeed;
                break;
        }

        rigidbody.linearVelocity = new Vector3(
            horizontalVelocity.x,
            rigidbody.linearVelocity.y,
            horizontalVelocity.z
        );
    }

    /// <summary>
    /// Alinea instantáneamente la posición XZ del Rigidbody al punto objetivo preservando su altura Y actual.
    /// </summary>
    public void SnapHorizontalPosition(Vector2 targetXZ)
    {
        Vector3 pos = rigidbody.position;
        rigidbody.position = new Vector3(targetXZ.x, pos.y, targetXZ.y);
    }

    /// <summary>
    /// Inicia una rotación física suave en el eje Y de <paramref name="deltaDegrees"/> grados durante <paramref name="duration"/> segundos.
    /// </summary>
    public void BeginTurnRotation(float deltaDegrees, float duration = 0.3f)
    {
        turnStartYaw = rigidbody.rotation.eulerAngles.y;
        turnTargetYaw = turnStartYaw + deltaDegrees;
        turnElapsed = 0f;
        turnDuration = Mathf.Max(0.001f, duration);
        isRotatingTurn = true;
    }

    /// <summary>
    /// Avanza un paso físico de la rotación de esquina usando MoveRotation. Devuelve verdadero en el tick en que finaliza.
    /// </summary>
    public bool StepTurnRotation(float fixedDeltaTime)
    {
        if (!isRotatingTurn)
        {
            return false;
        }

        turnElapsed += fixedDeltaTime;
        float t = Mathf.Clamp01(turnElapsed / turnDuration);
        float newYaw = Mathf.LerpAngle(turnStartYaw, turnTargetYaw, t);
        Vector3 currentEuler = rigidbody.rotation.eulerAngles;
        rigidbody.MoveRotation(Quaternion.Euler(currentEuler.x, newYaw, currentEuler.z));

        if (turnElapsed >= turnDuration)
        {
            rigidbody.MoveRotation(Quaternion.Euler(currentEuler.x, turnTargetYaw, currentEuler.z));
            isRotatingTurn = false;
            return true;
        }

        return false;
    }
}
