using UnityEngine;

/// <summary>
/// Sincroniza un Animator opcional del NPC sin generar advertencias si el modelo aún no tiene clips o parámetros definidos.
/// </summary>
public class NPCVisualController
{
    private readonly Animator animator;
    private readonly bool hasWalkingParam;
    private readonly bool hasStoppedParam;
    private readonly bool hasSpeedParam;
    private readonly bool hasLeftParam;
    private readonly bool hasRightParam;

    public NPCVisualController(Animator animator)
    {
        this.animator = animator;
        hasWalkingParam = HasParameter(animator, "walking", AnimatorControllerParameterType.Bool);
        hasStoppedParam = HasParameter(animator, "stopped", AnimatorControllerParameterType.Bool);
        hasSpeedParam = HasParameter(animator, "speed", AnimatorControllerParameterType.Float);
        hasLeftParam = HasParameter(animator, "left", AnimatorControllerParameterType.Bool);
        hasRightParam = HasParameter(animator, "right", AnimatorControllerParameterType.Bool);
    }

    /// <summary>
    /// Actualiza los parámetros existentes en el Animator según el estado de locomoción actual del NPC.
    /// </summary>
    public void ApplyState(NPCMovementState state, float currentSpeed = 0f, int lateralDirection = 0)
    {
        if (animator == null)
        {
            return;
        }

        bool isMoving = state == NPCMovementState.Walking || state == NPCMovementState.ChangingLane;
        bool isStopped = state == NPCMovementState.Idle || state == NPCMovementState.Stopped;

        if (hasWalkingParam)
        {
            animator.SetBool("walking", isMoving);
        }

        if (hasStoppedParam)
        {
            animator.SetBool("stopped", isStopped);
        }

        if (hasSpeedParam)
        {
            animator.SetFloat("speed", isMoving ? currentSpeed : 0f);
        }

        if (hasLeftParam)
        {
            animator.SetBool("left", state == NPCMovementState.ChangingLane && lateralDirection < 0);
        }

        if (hasRightParam)
        {
            animator.SetBool("right", state == NPCMovementState.ChangingLane && lateralDirection > 0);
        }
    }

    private static bool HasParameter(Animator targetAnimator, string paramName, AnimatorControllerParameterType expectedType)
    {
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
        {
            return false;
        }

        AnimatorControllerParameter[] parameters = targetAnimator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].type == expectedType && parameters[i].name == paramName)
            {
                return true;
            }
        }

        return false;
    }
}
