using UnityEngine;

namespace ArenaRL
{
    /// Flickering torch: flame size and light intensity follow Perlin noise. Decoration only.
    public class TorchFlicker : MonoBehaviour
    {
        public Transform flame;
        public Light torchLight;
        float seed, baseIntensity;
        Vector3 baseScale;

        void Start()
        {
            seed = Random.value * 100f;
            baseIntensity = torchLight != null ? torchLight.intensity : 1f;
            baseScale = flame != null ? flame.localScale : Vector3.one;
        }

        void Update()
        {
            float n = Mathf.PerlinNoise(seed, Time.time * 6f);
            if (torchLight != null) torchLight.intensity = baseIntensity * (0.75f + 0.5f * n);
            if (flame != null) flame.localScale = new Vector3(baseScale.x * (0.9f + 0.2f * n), baseScale.y * (0.85f + 0.4f * n), baseScale.z * (0.9f + 0.2f * n));
        }
    }

}
