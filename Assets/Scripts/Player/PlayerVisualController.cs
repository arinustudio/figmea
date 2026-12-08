using UnityEngine;

public class PlayerVisualController
{
    private static readonly Quaternion SlideLocalRotation = Quaternion.Euler(0f, -90f, 0f);

    private readonly Animator animator;
    private readonly Transform visualRoot;

    public PlayerVisualController(Animator animator, Transform visualRoot)
    {
        this.animator = animator;
        this.visualRoot = visualRoot;

        if (this.visualRoot == null)
        {
            Debug.LogWarning("PlayerVisualController: visualRoot no está asignado. La rotación visual del slide no se aplicará.");
        }
    }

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
