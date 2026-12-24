using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Content
{
    internal sealed class SantaView
    {
        private readonly GameObject root = new GameObject("NA_Santa");
        private readonly AudioSource? sound;
        private readonly Material? spark;
        private readonly bool flying;

        internal SantaView(bool fly, Vector3 position, Quaternion rotation, float age)
        {
            flying = fly;
            root.transform.SetPositionAndRotation(position, rotation);
            if (fly)
            {
                // Thor is referenced by Thunder, not registered in ZNetScene. Only copy the
                // meshes so ThorFly, lightning and the original audio can never start.
                var thunder = Resources.FindObjectsOfTypeAll<Thunder>().FirstOrDefault(t => t.m_thorPrefab);
                if (thunder)
                {
                    foreach (Transform child in thunder.m_thorPrefab.transform)
                        if (child.name.StartsWith("Deer") || child.name.StartsWith("wagon"))
                            Object.Instantiate(child.gameObject, root.transform, false).SetActive(true);
                }
                spark = AddTrail();
            }
            else
            {
                var visual = ZNetScene.instance.GetPrefab("odin")?.transform.Find("visual");
                if (visual)
                {
                    var model = Object.Instantiate(visual!.gameObject, root.transform, false);
                    model.SetActive(true);
                    var red = new MaterialPropertyBlock();
                    red.SetColor("_Color", new Color(.8f, .045f, .035f));
                    foreach (var mesh in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                        mesh.SetPropertyBlock(red);
                    var head = model.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Head");
                    var hat = WinterAssets.Load<GameObject>("NA_SantaHat");
                    if (hat && head)
                    {
                        var cap = Object.Instantiate(hat!, head, false);
                        cap.transform.localPosition = Vector3.up * .16f;
                        cap.SetActive(true);
                    }
                }
            }

            var clip = WinterAssets.Load<AudioClip>(fly ? "NA_SleighFlyby" : "NA_SantaGreeting");
            if (clip && age < clip!.length)
            {
                sound = root.AddComponent<AudioSource>();
                sound.spatialBlend = 1;
                sound.minDistance = 12;
                sound.maxDistance = 130;
                sound.clip = clip;
                sound.time = age;
                sound.Play();
            }
        }

        private Material? AddTrail()
        {
            var particles = root.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = .65f;
            main.startLifetime = 2.5f;
            main.startSize = new ParticleSystem.MinMaxCurve(.025f, .14f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(1f, .75f, .25f));
            var emission = particles.emission;
            emission.rateOverTime = 80;
            var shader = Shader.Find("Sprites/Default");
            if (!shader) return null;
            var material = new Material(shader);
            particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            return material;
        }

        internal void Move(Vector3 position, float age, float duration)
        {
            root.transform.position = position;
            if (!flying)
            {
                float laugh = Mathf.SmoothStep(0, 1, age - 1) * Mathf.Clamp01(5.1f - age);
                root.transform.localRotation = Quaternion.Euler(0, root.transform.eulerAngles.y, 0) *
                    Quaternion.Euler(laugh * (4 * Mathf.Sin(age * 16) - 6), 0, 0);
            }
            if (sound) sound!.volume = Mathf.Clamp01(duration - age);
        }

        internal void Remove()
        {
            Object.Destroy(root);
            if (spark) Object.Destroy(spark);
        }

        internal static void DressGift(Container chest)
        {
            var box = WinterAssets.Load<GameObject>("NA_GiftBox");
            if (!box) return;
            foreach (var renderer in chest.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            var gift = Object.Instantiate(box!, chest.transform, false);
            gift.transform.localScale = Vector3.one * 1.5f;
            gift.SetActive(true);
        }
    }
}
