using UnityEngine;

/// <summary>
/// Sincroniza el Animator del personaje y la rotación visual desacoplada del slide según el estado activo.
/// </summary>
public class PlayerVisualController
{
    /// <summary>Rotación local de -90° en Y aplicada únicamente al modelo visual durante el estado Sliding.</summary>
    private static readonly Quaternion SlideLocalRotation = Quaternion.Euler(0f, -90f, 0f);

    /// <summary>Referencia al componente Animator del modelo del jugador.</summary>
    private readonly Animator animator;

    /// <summary>Transform del nodo hijo visual sobre el que se aplican rotaciones estéticas sin afectar la física.</summary>
    private readonly Transform visualRoot;

    /// <summary>
    /// Crea el controlador visual validando que exista un nodo visual asignado para la rotación del slide.
    /// </summary>
    public PlayerVisualController(Animator animator, Transform visualRoot)
    {
        this.animator = animator;
        this.visualRoot = visualRoot;

        if (this.visualRoot == null)
        {
            Debug.LogWarning("PlayerVisualController: visualRoot no está asignado. La rotación visual del slide no se aplicará.");
        }
    }

    /// <summary>
    /// Actualiza los parámetros booleanos del Animator y orienta <see cref="visualRoot"/> según el estado actual.
    /// </summary>
    public void ApplyState(PlayerState state)
    {
        if (animator != null)
        {
            animator.SetBool("running", state == PlayerState.Boosted);
            animator.SetBool("left", state == PlayerState.MovingLeft);
            animator.SetBool("right", state == PlayerState.MovingRight);
            animator.SetBool("sliding", state == PlayerState.Sliding);
            animator.SetBool("stopped", state == PlayerState.Stopped);
        }

        if (visualRoot != null)
        {
            visualRoot.localRotation = state == PlayerState.Sliding
                ? SlideLocalRotation
                : Quaternion.identity;
        }
    }
}
