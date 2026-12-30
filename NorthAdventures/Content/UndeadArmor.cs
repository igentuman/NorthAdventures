using System.Collections.Generic;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Content
{
    // Player armor for skeletons and draugr. It is only for show, since the game ignores armor on monsters.
    internal static class UndeadArmor
    {
        // Leather, troll and rag trousers are painted on the player's skin and have no mesh of their own.
        // Pieces with cloth simulation are left out because a horde wears dozens of them.
        private static readonly string[] Helmets =
        {
            "HelmetLeather", "HelmetTrollLeather", "HelmetBronze", "HelmetIron", "HelmetRoot", "HelmetDrake",
            "HelmetFenring", "HelmetPadded", "HelmetLox", "HelmetCarapace", "HelmetBerserkerHood",
            "HelmetBerserkerUndead", "HelmetAshlandsMediumHood", "HelmetFlametal", "HelmetDNMediumHood", "HelmetDNHeavy"
        };
        private static readonly string[] Chests =
        {
            "ArmorBronzeChest", "ArmorIronChest", "ArmorRootChest", "ArmorWolfChest", "ArmorFenringChest",
            "ArmorPaddedCuirass", "ArmorLoxChest", "ArmorCarapaceChest", "ArmorBerserkerChest",
            "ArmorBerserkerUndeadChest", "ArmorAshlandsMediumChest", "ArmorFlametalChest",
            "ArmorDeepNorthMediumChest", "ArmorDeepNorthHeavyChest"
        };
        private static readonly string[] Legs =
        {
            "ArmorBronzeLegs", "ArmorIronLegs", "ArmorRootLegs", "ArmorWolfLegs", "ArmorFenringLegs",
            "ArmorPaddedGreaves", "ArmorLoxLegs", "ArmorCarapaceLegs", "ArmorBerserkerLegs",
            "ArmorBerserkerUndeadLegs", "ArmorAshlandsMediumlegs", "ArmorFlametalLegs",
            "ArmorDeepNorthMediumlegs", "ArmorDeepNorthHeavylegs"
        };

        private static readonly Dictionary<Mesh, Mesh> Fitted = new Dictionary<Mesh, Mesh>();
        private static Matrix4x4[]? fit;
        private static string[] bones = new string[0];

        // Each monster picks a set by its saved seed. The list has to be the same on every client and after
        // every restart, or the monster would change clothes when another player takes it over.
        internal static Humanoid.ItemSet[] Sets(string name)
        {
            var rng = new System.Random(name.GetStableHashCode());
            var helmets = Load(Helmets);
            var chests = Load(Chests);
            var legs = Load(Legs);
            var sets = new Humanoid.ItemSet[160];
            for (int i = 0; i < sets.Length; i++)
            {
                var items = new List<GameObject>();
                // Going round the list keeps every helmet equally common.
                if (helmets.Length > 0) items.Add(helmets[i % helmets.Length]);
                int roll = rng.Next(100);
                if (roll < 75 && chests.Length > 0) items.Add(chests[rng.Next(chests.Length)]);
                if (roll >= 35 && legs.Length > 0) items.Add(legs[rng.Next(legs.Length)]);
                sets[i] = new Humanoid.ItemSet { m_name = "NA_Horde" + i, m_items = items.ToArray() };
            }
            return sets;
        }

        private static GameObject[] Load(string[] names)
        {
            var found = new List<GameObject>();
            foreach (string name in names)
            {
                var prefab = PrefabManager.Instance.GetPrefab(name);
                if (prefab) found.Add(prefab);
                else Plugin.Log.LogWarning($"Missing horde armor {name}");
            }
            return found.ToArray();
        }

        // The skeleton shares the player's 53 bones. The draugr has 21 of its own, and the game would hand
        // them to the armor mesh in the wrong order.
        internal static void Refit(VisEquipment wearer, GameObject part)
        {
            var body = wearer.m_bodyModel;
            if (!body || !body.bones.Any(b => b && b.name == "Spine0")) return;
            foreach (var skin in part.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = Fit(body, skin.sharedMesh);
                if (!mesh)
                {
                    skin.enabled = false;
                    continue;
                }
                var own = body.bones.ToDictionary(b => b.name);
                skin.sharedMesh = mesh;
                skin.bones = bones.Select(b => own[Match(b)]).ToArray();
                skin.rootBone = body.rootBone;
                // The draugr's root bone lies on the ground instead of in the pelvis.
                skin.localBounds = body.localBounds;
            }
        }

        private static Mesh? Fit(SkinnedMeshRenderer body, Mesh source)
        {
            if (!source) return null;
            if (Fitted.TryGetValue(source, out var mesh)) return mesh;
            fit ??= Measure(body);
            var poses = source.bindposes;
            if (fit == null || poses.Length != fit.Length) return null;
            for (int i = 0; i < poses.Length; i++) poses[i] = fit[i] * poses[i];
            mesh = Object.Instantiate(source);
            mesh.name = source.name + "_draugr";
            mesh.bindposes = poses;
            Fitted.Add(source, mesh);
            return mesh;
        }

        // For every player bone, finds the transform from that bone to the matching draugr bone at rest.
        private static Matrix4x4[]? Measure(SkinnedMeshRenderer body)
        {
            var player = PrefabManager.Instance.GetPrefab("Player");
            var model = player ? player.GetComponent<VisEquipment>().m_bodyModel : null;
            if (!model) return null;
            bones = model!.bones.Select(b => b.name).ToArray();
            var human = Rest(model);
            var undead = Rest(body);
            // The two bodies were modelled facing opposite ways.
            var turn = Quaternion.Euler(0, 0, 180);
            var result = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                string bone = bones[i], match = Match(bone);
                var place = Matrix4x4.Rotate(turn);
                // Move the limbs joint to joint and turn them along the draugr's own arms and legs.
                // The torso has the same proportions, so it stays where it is.
                if (match.EndsWith("Arm") || match.EndsWith("Hand") || match.EndsWith("Leg") || match.EndsWith("Foot"))
                {
                    var (start, end) = Segment(match);
                    var swing = Quaternion.FromToRotation(turn * (human[end].GetPosition() - human[start].GetPosition()),
                        undead[end].GetPosition() - undead[start].GetPosition());
                    if (match.EndsWith("Foot")) swing = Quaternion.identity;
                    place = Matrix4x4.Translate(undead[match].GetPosition()) * Matrix4x4.Rotate(swing * turn) *
                        Matrix4x4.Translate(-human[match].GetPosition());
                }
                result[i] = undead[match].inverse * place * human[bone];
            }
            return result;
        }

        private static Dictionary<string, Matrix4x4> Rest(SkinnedMeshRenderer model)
        {
            var poses = model.sharedMesh.bindposes;
            var rest = new Dictionary<string, Matrix4x4>();
            for (int i = 0; i < poses.Length; i++) rest[model.bones[i].name] = poses[i].inverse;
            return rest;
        }

        private static (string start, string end) Segment(string bone)
        {
            string side = bone.StartsWith("Left") ? "Left" : "Right";
            switch (bone.Substring(side.Length))
            {
                case "Arm": return (side + "Arm", side + "ForeArm");
                case "ForeArm": case "Hand": return (side + "ForeArm", side + "Hand");
                case "UpLeg": return (side + "UpLeg", side + "Leg");
                default: return (side + "Leg", side + "Foot");
            }
        }

        private static string Match(string bone)
        {
            switch (bone)
            {
                case "Spine": return "Spine0";
                case "Neck": return "Spine2";
                case "Jaw": return "Head";
                case "LeftToeBase": return "LeftFoot";
                case "RightToeBase": return "RightFoot";
            }
            // The draugr has no fingers.
            if (bone.StartsWith("LeftHand")) return "LeftHand";
            return bone.StartsWith("RightHand") ? "RightHand" : bone;
        }

        internal static void Clear()
        {
            foreach (var mesh in Fitted.Values) Object.Destroy(mesh);
            Fitted.Clear();
        }
    }
}
