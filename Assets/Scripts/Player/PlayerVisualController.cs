using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sincroniza el Animator del personaje, la velocidad dinámica de clips y la rotación visual desacoplada del slide según el estado activo.
/// </summary>
public class PlayerVisualController
{
    /// <summary>Rotación local de -90° en Y aplicada únicamente al modelo visual durante el estado Sliding.</summary>
    private static readonly Quaternion SlideLocalRotation = Quaternion.Euler(0f, -90f, 0f);

    /// <summary>Referencia al componente Animator del modelo del jugador.</summary>
    private readonly Animator animator;

    /// <summary>Transform del nodo hijo visual sobre el que se aplican rotaciones estéticas sin afectar la física.</summary>
    private readonly Transform visualRoot;

    /// <summary>Duraciones cacheadas de los clips de animación por nombre.</summary>
    private readonly Dictionary<string, float> clipLengths = new Dictionary<string, float>(4);

    /// <summary>Indica si el Animator cuenta con el parámetro opcional "waitingDecision".</summary>
    private readonly bool hasWaitingDecisionParam;

    /// <summary>
    /// Crea el controlador visual cacheando las duraciones de los clips relevantes del Animator.
    /// </summary>
    public PlayerVisualController(Animator animator, Transform visualRoot)
    {
        this.animator = animator;
        this.visualRoot = visualRoot;

        if (this.visualRoot == null)
        {
            Debug.LogWarning("PlayerVisualController: visualRoot no está asignado. La rotación visual del slide no se aplicará.");
        }

        hasWaitingDecisionParam = HasBoolParameter(animator, "waitingDecision");
        CacheClipLengths();
    }

    /// <summary>
    /// Actualiza los parámetros booleanos y de velocidad del Animator, reinicia el clip si corresponde y orienta <see cref="visualRoot"/>.
    /// </summary>
    public void ApplyState(PlayerState state, float actionDuration = 0f, float speedMultiplier = 1f, int turnDirection = 0)
    {
        if (animator != null)
        {
            animator.SetBool("running", state == PlayerState.Boosted);
            animator.SetBool("left", state == PlayerState.MovingLeft);
            animator.SetBool("right", state == PlayerState.MovingRight);
            animator.SetBool("sliding", state == PlayerState.Sliding);
            animator.SetBool("braking", state == PlayerState.Braking);
            animator.SetBool("stopped", state == PlayerState.Stopped || state == PlayerState.WaitingDecision);
            animator.SetBool("turnLeft", state == PlayerState.Turning && turnDirection < 0);
            animator.SetBool("turnRight", state == PlayerState.Turning && turnDirection > 0);

            if (hasWaitingDecisionParam)
            {
                animator.SetBool("waitingDecision", state == PlayerState.WaitingDecision);
            }

            switch (state)
            {
                case PlayerState.MovingLeft:
                    ApplyScaledClip("slideLeft", speedMultiplier > 1f ? 0.03f : 0.06f, speedMultiplier);
                    break;

                case PlayerState.MovingRight:
                    ApplyScaledClip("slideRight", speedMultiplier > 1f ? 0.03f : 0.06f, speedMultiplier);
                    break;

                case PlayerState.Sliding:
                    ApplyScaledClip("slide", 0.03f, speedMultiplier);
                    break;

                case PlayerState.Braking:
                    ApplyTimedClip("suddenStop", "fastStop", 0.04f, actionDuration);
                    break;

                case PlayerState.Turning:
                    if (turnDirection != 0)
                    {
                        string turnClip = turnDirection < 0 ? "slideRight" : "slideLeft";
                        string turnState = turnDirection < 0 ? "turnLeft" : "turnRight";
                        ApplyTimedClip(turnClip, turnState, 0.04f, actionDuration);
                    }
                    else
                    {
                        animator.SetFloat("actionAnimSpeed", 1f);
                    }
                    break;

                default:
                    animator.SetFloat("actionAnimSpeed", 1f);
                    break;
            }
        }

        if (visualRoot != null)
        {
            visualRoot.localRotation = state == PlayerState.Sliding
                ? SlideLocalRotation
                : Quaternion.identity;
        }
    }

    private static bool HasBoolParameter(Animator targetAnimator, string paramName)
    {
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
        {
            return false;
        }

        AnimatorControllerParameter[] parameters = targetAnimator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].type == AnimatorControllerParameterType.Bool && parameters[i].name == paramName)
            {
                return true;
            }
        }

        return false;
    }

    private void CacheClipLengths()
    {
        if (animator == null || animator.runtimeAnimatorController == null)
        {
            return;
        }

        AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
        for (int i = 0; i < clips.Length; i++)
        {
            AnimationClip clip = clips[i];
            if (clip == null)
            {
                continue;
            }

            if (clip.name == "slideLeft" ||
                clip.name == "slideRight" ||
                clip.name == "slide" ||
                clip.name == "suddenStop")
            {
                clipLengths[clip.name] = clip.length;
            }
        }
    }

    private void ApplyScaledClip(string crossFadeState, float crossFadeTime, float speedMultiplier)
    {
        animator.SetFloat("actionAnimSpeed", Mathf.Max(1f, speedMultiplier));
        animator.CrossFadeInFixedTime(crossFadeState, crossFadeTime, 0, 0f);
    }

    private void ApplyTimedClip(string clipName, string crossFadeState, float crossFadeTime, float targetDuration)
    {
        animator.SetFloat("actionAnimSpeed", ComputeAnimSpeed(clipName, targetDuration));
        animator.CrossFadeInFixedTime(crossFadeState, crossFadeTime, 0, 0f);
    }

    private float ComputeAnimSpeed(string clipName, float targetDuration)
    {
        return clipLengths.TryGetValue(clipName, out float clipLength) && clipLength > 0f && targetDuration > 0f
            ? clipLength / targetDuration
            : 1f;
    }
}
