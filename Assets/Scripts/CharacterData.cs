using UnityEngine;

[CreateAssetMenu(fileName = "CharacterData", menuName = "Scriptable Objects/CharacterData")]
public class CharacterData : ScriptableObject
{
    public float regularSpeed;
    public float maxRegularSpeed;

    public float boostedSpeed;
    public float boostDuration;

    public float movementDuration;
    public float slideDuration;

    [Header("Boosted Chaining & Braking")]
    public float boostActionBaseMultiplier = 2f;
    public float lateralChainStep = 1f;
    public float slideChainMaxMultiplier = 3f;
    public float boostedBrakeDuration = 0.5f;
}
