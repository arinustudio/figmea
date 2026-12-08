using UnityEngine;

public class PlayerMotor
{
    private readonly Rigidbody rigidbody;
    private readonly Transform rootTransform;
    private readonly CharacterData characterData;

    private bool isRotatingTurn;
    private float turnStartYaw;
    private float turnTargetYaw;
    private float turnElapsed;
    private float turnDuration;

    public bool IsRotatingTurn => isRotatingTurn;

    public PlayerMotor(Rigidbody rigidbody, Transform rootTransform, CharacterData characterData)
    {
        this.rigidbody = rigidbody;
        this.rootTransform = rootTransform;
        this.characterData = characterData;
    }

    public void ApplyMovement(PlayerState state)
    {
        Vector3 horizontalVelocity;
        switch (state)
        {
            case PlayerState.Stopped:
            case PlayerState.Turning:
                horizontalVelocity = Vector3.zero;
                break;

            case PlayerState.Boosted:
            case PlayerState.Sliding:
                horizontalVelocity = rootTransform.forward * characterData.boostedSpeed;
                break;

            case PlayerState.MovingLeft:
                horizontalVelocity = -rootTransform.right * characterData.boostedSpeed;
                break;

            case PlayerState.MovingRight:
                horizontalVelocity = rootTransform.right * characterData.boostedSpeed;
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

    public void SnapHorizontalPosition(Vector2 targetXZ)
    {
        Vector3 pos = rigidbody.position;
        rigidbody.position = new Vector3(targetXZ.x, pos.y, targetXZ.y);
    }

    public void BeginTurnRotation(float deltaDegrees, float duration = 0.3f)
    {
        turnStartYaw = rigidbody.rotation.eulerAngles.y;
        turnTargetYaw = turnStartYaw + deltaDegrees;
        turnElapsed = 0f;
        turnDuration = Mathf.Max(0.001f, duration);
        isRotatingTurn = true;
    }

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
