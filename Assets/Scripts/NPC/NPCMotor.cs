using UnityEngine;

/// <summary>
/// Encapsula la física de movimiento horizontal de un NPC: avance recto, cambio lateral suave,
/// alineado a carril y rotación física en intersecciones.
/// </summary>
public class NPCMotor
{
    private readonly Rigidbody rigidbody;
    private readonly Transform rootTransform;

    private bool isRotatingTurn;
    private float turnStartYaw;
    private float turnTargetYaw;
    private float turnElapsed;
    private float turnDuration;

    private bool isChangingLane;
    private float laneChangeElapsed;
    private float laneChangeDuration;
    private float laneChangeTotalOffset;
    private float laneChangeAppliedOffset;
    private Vector2 laneChangeRightDir;

    /// <summary>Verdadero mientras el NPC está ejecutando la rotación física de una intersección.</summary>
    public bool IsRotatingTurn => isRotatingTurn;

    /// <summary>Verdadero mientras el NPC está ejecutando un desplazamiento lateral entre carriles.</summary>
    public bool IsChangingLane => isChangingLane;

    /// <summary>Dirección del cambio lateral activo (-1 izquierda, +1 derecha, 0 ninguno).</summary>
    public int ActiveLaneChangeDirection { get; private set; }

    public NPCMotor(Rigidbody rigidbody, Transform rootTransform)
    {
        this.rigidbody = rigidbody;
        this.rootTransform = rootTransform;
    }

    /// <summary>
    /// Devuelve la posición actual del NPC proyectada en el plano XZ.
    /// </summary>
    public Vector2 GetPositionXZ()
    {
        Vector3 pos = rigidbody != null ? rigidbody.position : rootTransform.position;
        return new Vector2(pos.x, pos.z);
    }

    /// <summary>
    /// Orienta inmediatamente al NPC hacia la dirección del <see cref="RailAxis"/> dado.
    /// </summary>
    public void OrientToAxis(RailAxis axis)
    {
        Quaternion targetRot = Quaternion.Euler(0f, axis.YawDegrees, 0f);

        if (rigidbody != null)
        {
            rigidbody.rotation = targetRot;
        }
        else
        {
            rootTransform.rotation = targetRot;
        }
    }

    /// <summary>
    /// Alinea instantáneamente la posición horizontal XZ preservando la altura Y actual.
    /// </summary>
    public void SnapHorizontalPosition(Vector2 targetXZ)
    {
        if (rigidbody != null)
        {
            Vector3 pos = rigidbody.position;
            Vector3 snapped = new Vector3(targetXZ.x, pos.y, targetXZ.y);
            if (rigidbody.isKinematic)
            {
                rigidbody.MovePosition(snapped);
            }
            else
            {
                rigidbody.position = snapped;
            }
        }
        else
        {
            Vector3 pos = rootTransform.position;
            rootTransform.position = new Vector3(targetXZ.x, pos.y, targetXZ.y);
        }
    }

    /// <summary>
    /// Detiene la velocidad horizontal del NPC preservando gravedad vertical si usa Rigidbody dinámico.
    /// </summary>
    public void StopHorizontalMovement()
    {
        if (rigidbody != null && !rigidbody.isKinematic)
        {
            rigidbody.linearVelocity = new Vector3(0f, rigidbody.linearVelocity.y, 0f);
        }
    }

    /// <summary>
    /// Avanza al NPC a lo largo del eje indicado a la velocidad configurada.
    /// </summary>
    public void ApplyForwardMovement(RailAxis axis, float speed, float fixedDeltaTime)
    {
        Vector3 forwardVel = new Vector3(axis.Direction.x, 0f, axis.Direction.y) * Mathf.Max(0f, speed);

        if (rigidbody != null)
        {
            if (rigidbody.isKinematic)
            {
                rigidbody.MovePosition(rigidbody.position + forwardVel * fixedDeltaTime);
            }
            else
            {
                rigidbody.linearVelocity = new Vector3(forwardVel.x, rigidbody.linearVelocity.y, forwardVel.z);
            }
        }
        else
        {
            rootTransform.position += forwardVel * fixedDeltaTime;
        }
    }

    /// <summary>
    /// Inicia un desplazamiento lateral suave (en metros con signo respecto a <paramref name="axis"/>.Right)
    /// mientras el NPC continúa avanzando sobre su eje.
    /// </summary>
    public void BeginLaneChange(RailAxis axis, float signedLateralDistance, float duration)
    {
        laneChangeRightDir = axis.Right;
        laneChangeTotalOffset = signedLateralDistance;
        laneChangeAppliedOffset = 0f;
        laneChangeElapsed = 0f;
        laneChangeDuration = Mathf.Max(0.05f, duration);
        ActiveLaneChangeDirection = signedLateralDistance < -0.001f ? -1 : (signedLateralDistance > 0.001f ? 1 : 0);
        isChangingLane = ActiveLaneChangeDirection != 0;
    }

    /// <summary>
    /// Cancela cualquier desplazamiento lateral en curso.
    /// </summary>
    public void CancelLaneChange()
    {
        isChangingLane = false;
        ActiveLaneChangeDirection = 0;
        laneChangeElapsed = 0f;
        laneChangeTotalOffset = 0f;
        laneChangeAppliedOffset = 0f;
    }

    /// <summary>
    /// Avanza un paso físico combinando el avance frontal y el desplazamiento lateral suave.
    /// Devuelve verdadero en el tick en que el cambio lateral finaliza.
    /// </summary>
    public bool StepLaneChange(RailAxis axis, float forwardSpeed, float fixedDeltaTime)
    {
        if (!isChangingLane)
        {
            return false;
        }

        laneChangeElapsed += fixedDeltaTime;
        float t = Mathf.Clamp01(laneChangeElapsed / laneChangeDuration);
        float smoothT = t * t * (3f - 2f * t);

        float targetApplied = laneChangeTotalOffset * smoothT;
        float deltaLateral = targetApplied - laneChangeAppliedOffset;
        laneChangeAppliedOffset = targetApplied;

        Vector2 forwardStep = axis.Direction * (Mathf.Max(0f, forwardSpeed) * fixedDeltaTime);
        Vector2 lateralStep = laneChangeRightDir * deltaLateral;
        Vector2 totalStep = forwardStep + lateralStep;

        if (rigidbody != null)
        {
            if (rigidbody.isKinematic)
            {
                Vector3 pos = rigidbody.position;
                rigidbody.MovePosition(new Vector3(pos.x + totalStep.x, pos.y, pos.z + totalStep.y));
            }
            else
            {
                float invDt = fixedDeltaTime > 0.0001f ? (1f / fixedDeltaTime) : 0f;
                rigidbody.linearVelocity = new Vector3(
                    totalStep.x * invDt,
                    rigidbody.linearVelocity.y,
                    totalStep.y * invDt
                );
            }
        }
        else
        {
            Vector3 pos = rootTransform.position;
            rootTransform.position = new Vector3(pos.x + totalStep.x, pos.y, pos.z + totalStep.y);
        }

        if (laneChangeElapsed >= laneChangeDuration)
        {
            isChangingLane = false;
            ActiveLaneChangeDirection = 0;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Inicia una rotación física suave en el eje Y de <paramref name="deltaDegrees"/> grados.
    /// </summary>
    public void BeginTurnRotation(float deltaDegrees, float duration = 0.3f)
    {
        float currentYaw = rigidbody != null
            ? rigidbody.rotation.eulerAngles.y
            : rootTransform.rotation.eulerAngles.y;

        turnStartYaw = currentYaw;
        turnTargetYaw = currentYaw + deltaDegrees;
        turnElapsed = 0f;
        turnDuration = Mathf.Max(0.01f, duration);
        isRotatingTurn = true;
    }

    /// <summary>
    /// Avanza un paso físico de la rotación de esquina. Devuelve verdadero en el tick en que finaliza.
    /// </summary>
    public bool StepTurnRotation(float fixedDeltaTime)
    {
        if (!isRotatingTurn)
        {
            return false;
        }

        StopHorizontalMovement();

        turnElapsed += fixedDeltaTime;
        float t = Mathf.Clamp01(turnElapsed / turnDuration);
        float newYaw = Mathf.LerpAngle(turnStartYaw, turnTargetYaw, t);
        Quaternion rot = Quaternion.Euler(0f, newYaw, 0f);

        if (rigidbody != null)
        {
            rigidbody.MoveRotation(rot);
        }
        else
        {
            rootTransform.rotation = rot;
        }

        if (turnElapsed >= turnDuration)
        {
            Quaternion finalRot = Quaternion.Euler(0f, turnTargetYaw, 0f);
            if (rigidbody != null)
            {
                rigidbody.MoveRotation(finalRot);
            }
            else
            {
                rootTransform.rotation = finalRot;
            }

            isRotatingTurn = false;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Desplaza suavemente al NPC hacia un punto objetivo en el plano XZ a la velocidad indicada (usado por Interceptores).
    /// Devuelve verdadero cuando el NPC llega dentro de <paramref name="arrivalTolerance"/>.
    /// </summary>
    public bool MoveTowardsXZ(
        Vector2 targetXZ,
        float speed,
        float fixedDeltaTime,
        float arrivalTolerance = 0.25f,
        bool faceMovement = true)
    {
        Vector2 currentXZ = GetPositionXZ();
        Vector2 toTarget = targetXZ - currentXZ;
        float dist = toTarget.magnitude;

        if (dist <= Mathf.Max(0.05f, arrivalTolerance))
        {
            StopHorizontalMovement();
            return true;
        }

        Vector2 dir = toTarget / dist;
        float stepDist = Mathf.Min(dist, Mathf.Max(0.1f, speed) * fixedDeltaTime);
        Vector2 stepXZ = dir * stepDist;

        if (faceMovement)
        {
            float targetYaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            RotateTowardsYaw(targetYaw, 540f, fixedDeltaTime);
        }

        if (rigidbody != null)
        {
            if (rigidbody.isKinematic)
            {
                Vector3 pos = rigidbody.position;
                rigidbody.MovePosition(new Vector3(pos.x + stepXZ.x, pos.y, pos.z + stepXZ.y));
            }
            else
            {
                float invDt = fixedDeltaTime > 0.0001f ? (1f / fixedDeltaTime) : 0f;
                rigidbody.linearVelocity = new Vector3(
                    stepXZ.x * invDt,
                    rigidbody.linearVelocity.y,
                    stepXZ.y * invDt
                );
            }
        }
        else
        {
            Vector3 pos = rootTransform.position;
            rootTransform.position = new Vector3(pos.x + stepXZ.x, pos.y, pos.z + stepXZ.y);
        }

        return dist - stepDist <= Mathf.Max(0.05f, arrivalTolerance);
    }

    /// <summary>
    /// Rota suavemente al NPC en el eje Y para mirar hacia un punto XZ (por ejemplo, hacia Robert al conversar).
    /// </summary>
    public void FacePointXZ(Vector2 targetXZ, float turnSpeedDegPerSec, float fixedDeltaTime)
    {
        Vector2 toTarget = targetXZ - GetPositionXZ();
        if (toTarget.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        float targetYaw = Mathf.Atan2(toTarget.x, toTarget.y) * Mathf.Rad2Deg;
        RotateTowardsYaw(targetYaw, turnSpeedDegPerSec, fixedDeltaTime);
    }

    private void RotateTowardsYaw(float targetYaw, float maxDegreesPerSec, float fixedDeltaTime)
    {
        float currentYaw = rigidbody != null
            ? rigidbody.rotation.eulerAngles.y
            : rootTransform.rotation.eulerAngles.y;

        float nextYaw = Mathf.MoveTowardsAngle(currentYaw, targetYaw, Mathf.Max(1f, maxDegreesPerSec) * fixedDeltaTime);
        Quaternion rot = Quaternion.Euler(0f, nextYaw, 0f);

        if (rigidbody != null)
        {
            rigidbody.MoveRotation(rot);
        }
        else
        {
            rootTransform.rotation = rot;
        }
    }
}
