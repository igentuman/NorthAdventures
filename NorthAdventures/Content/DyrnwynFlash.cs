using UnityEngine;

namespace NorthAdventures.Content
{
    // The seal disappears on impact, so its light and sparks need their own lifetime.
    internal sealed class DyrnwynFlash : MonoBehaviour
    {
        private static readonly Color Fire = new Color(1f, .29f, .045f);
        private static readonly Color Frost = new Color(.28f, .78f, 1f);
        private Light glow = null!;
        private Material? material;
        private bool impact;
        private float age;

        internal static void Play(Vector3 hit, Vector3 outward, bool impact)
        {
            var camera = GameCamera.instance;
            if (!camera || (camera.transform.position - hit).sqrMagnitude > 80 * 80) return;
            if (impact) camera.AddShake(hit, 32f, 1.3f, false);
            var root = new GameObject("Dyrnwyn flash");
            root.transform.SetPositionAndRotation(hit + outward * .15f, Quaternion.LookRotation(outward));
            var flash = root.AddComponent<DyrnwynFlash>();
            flash.impact = impact;
            flash.glow = new GameObject("Glow").AddComponent<Light>();
            flash.glow.transform.SetParent(root.transform, false);
            flash.glow.transform.localPosition = Vector3.forward * .9f;
            flash.glow.range = impact ? 6 : 3.5f;
            flash.glow.intensity = 0;
            Destroy(root, impact ? 2f : 1.15f);
            var shader = Shader.Find("Sprites/Default");
            if (!shader) return;
            flash.material = new Material(shader);
            flash.Sparks();
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (impact)
            {
                glow.color = Color.Lerp(new Color(1f, .8f, .45f), Frost, age * 4);
                glow.intensity = 1.8f * Mathf.Exp(-age * 6);
            }
            else
            {
                glow.color = Fire;
                glow.intensity = .65f * Mathf.SmoothStep(0, 1, age) * Mathf.Clamp01((1.1f - age) * 5);
            }
        }

        private void Sparks()
        {
            var sparks = gameObject.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.loop = false;
            main.gravityModifier = impact ? .85f : 0;
            var emission = sparks.emission;
            emission.enabled = false;
            var shape = sparks.shape;
            shape.enabled = false;
            var size = sparks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1, 1, 0));
            var renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = .035f;
            renderer.lengthScale = 1.5f;
            sparks.Play();
            // The same spread on every client, independent of world generation's random stream.
            var random = new System.Random(704);
            float Roll() => (float)random.NextDouble();
            int count = impact ? 220 : 64;
            for (int i = 0; i < count; ++i)
            {
                float angle = i * 2.39996f;
                Vector3 ray = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), Roll() * .5f);
                bool wave = impact && i < 80;
                float life = wave ? .55f : impact ? .65f + Roll() : .45f + .5f * Roll();
                Vector3 start = impact ? Vector3.zero : ray * (1 + 2 * Roll());
                sparks.Emit(new ParticleSystem.EmitParams
                {
                    position = start,
                    velocity = wave ? ray * 16 : impact ? ray * (3 + 9 * Roll()) + Vector3.up * 3 : -start / life,
                    startLifetime = life,
                    startSize = wave ? .085f : .025f + .055f * Roll(),
                    startColor = Color.Lerp(impact && (wave || i % 2 == 0) ? Frost : Fire, Color.white, Roll() * .7f)
                }, 1);
            }
        }

        private void OnDestroy()
        {
            if (material) Destroy(material);
        }
    }
}
