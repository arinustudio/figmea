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
    public bool enableBoostActionChaining = true;
    public float chainedBoostSpeed = 12f;
    public float chainedBoostDuration = 2f;
    public float boostActionBaseMultiplier = 2f;
    public float lateralChainStep = 1f;
    public float slideChainMaxMultiplier = 3f;
    public float boostedBrakeDuration = 0.5f;

    public float ActiveBoostSpeed => enableBoostActionChaining ? chainedBoostSpeed : boostedSpeed;
    public float ActiveBoostDuration => enableBoostActionChaining ? chainedBoostDuration : boostDuration;
}
