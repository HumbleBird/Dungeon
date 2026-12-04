using UnityEngine;

namespace DungeonDice
{
    /// <summary>횃불 깜빡임.</summary>
    public class TorchFlicker : MonoBehaviour
    {
        public Light Target;
        float baseIntensity;
        float seed;

        void Start()
        {
            baseIntensity = Target != null ? Target.intensity : 1f;
            seed = Random.value * 100f;
        }

        void Update()
        {
            if (Target == null) return;
            float n = Mathf.PerlinNoise(seed, Time.time * 3f);
            Target.intensity = baseIntensity * (0.75f + n * 0.5f);
        }
    }
}
