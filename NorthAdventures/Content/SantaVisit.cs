using System;
using System.Collections.Generic;
using NorthAdventures.Patches;
using UnityEngine;
using Random = UnityEngine.Random;

namespace NorthAdventures.Content
{
    // One world key is replaced on each transition. Late joiners get the same start time
    // and gift counter as the host through the normal global-key snapshot.
    internal sealed class SantaVisit : MonoBehaviour
    {
        internal const string Key = "na_santa";
        private const string Offer = "NA_OfferView";
        private const float HalfPath = 65;
        private int night = -1, mode, gifts, delivered, yaw;
        private long observer, start;
        private Vector3 center, dropHeights;
        private string? snapshot;
        private float nextTick, retry, nextProjection, nextDrop;
        private SantaView? view;
        private Vector3 displayCenter, displayDirection;
        private bool Fly => mode == 2;
        private float Duration => Fly ? 28.19f : 6.5f;
        private Vector3 Direction => Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        private double Now => ZNet.instance.GetTimeSeconds();

        private void Awake()
        {
            if (ZNet.instance.IsServer()) ZRoutedRpc.instance.Register<int, Vector3, int, Vector3>(Offer, Accept);
        }

        private void Publish()
        {
            snapshot = string.Join(":", night, mode, observer, start, Mathf.RoundToInt(center.x * 100),
                Mathf.RoundToInt(center.y * 100), Mathf.RoundToInt(center.z * 100), yaw, gifts, delivered,
                Mathf.RoundToInt(dropHeights.x * 100), Mathf.RoundToInt(dropHeights.y * 100),
                Mathf.RoundToInt(dropHeights.z * 100));
            ZoneSystem.instance.SetGlobalKey(Key + " " + snapshot);
        }

        private bool Read(string value)
        {
            string[] fields = value.Split(':');
            // Worlds saved before 1.0.3 have no terrain samples.
            if ((fields.Length != 10 && fields.Length != 13) || !int.TryParse(fields[0], out var night) ||
                !int.TryParse(fields[1], out var mode) || !long.TryParse(fields[2], out var observer) ||
                !long.TryParse(fields[3], out var start) || !int.TryParse(fields[4], out int x) ||
                !int.TryParse(fields[5], out int y) || !int.TryParse(fields[6], out int z) ||
                !int.TryParse(fields[7], out var yaw) || !int.TryParse(fields[8], out var gifts) ||
                !int.TryParse(fields[9], out var delivered) || gifts < 1 || gifts > 3 ||
                delivered < 0 || delivered > gifts || mode < 0 || mode > 2) return false;
            Vector3 heights = default;
            for (int i = 10; i < fields.Length; i++)
            {
                if (!int.TryParse(fields[i], out int height)) return false;
                heights[i - 10] = height / 100f;
            }
            this.night = night;
            this.mode = mode;
            this.observer = observer;
            this.start = start;
            this.yaw = yaw;
            this.gifts = gifts;
            this.delivered = delivered;
            dropHeights = heights;
            center = new Vector3(x, y, z) / 100;
            snapshot = value;
            return true;
        }

        private void Update()
        {
            if (!ZNet.instance || !ZoneSystem.instance || !EnvMan.instance || !ZNetScene.instance) return;
            if (Time.time >= nextTick)
            {
                nextTick = Time.time + .5f;
                if (ZoneSystem.instance.GetGlobalKey(Key, out string value) && snapshot != value && !Read(value)) return;
                if (ZNet.instance.IsServer()) Schedule();
                if (mode > 0 && start == 0 && observer == ZNet.GetUID() && TryView(out var point, out int angle, out var heights, true))
                    ZRoutedRpc.instance.InvokeRoutedRPC(Offer, night, point, angle, heights);
            }
            if (mode == 0 || start == 0) return;
            float age = (float)(Now - start / 1000d);
            if (age < 0) return;
            if (ZNet.instance.IsServer() && delivered < gifts && Time.time >= nextDrop)
            {
                nextDrop = Time.time + .5f;
                DropGifts(age);
            }
            if (age >= Duration || !EnvMan.IsNight() || Player.m_localPlayer && Player.m_localPlayer.InInterior())
            {
                Clear();
                return;
            }
            if (!Player.m_localPlayer || ZNet.instance.IsDedicated()) return;
            if (view == null)
            {
                displayCenter = center;
                displayDirection = Direction;
                // Beyond draw distance, replay the same event on the viewer's horizon.
                // Only the server drops gifts, always at the original location.
                if (Utils.DistanceXZ(Player.m_localPlayer.transform.position, center) > 120)
                {
                    if (Time.time < nextProjection) return;
                    nextProjection = Time.time + .5f;
                    if (!TryView(out displayCenter, out int heading, out _, false)) return;
                    displayDirection = Quaternion.Euler(0, heading, 0) * Vector3.forward;
                }
                view = new SantaView(Fly, displayCenter, Quaternion.LookRotation(displayDirection), age);
            }
            Vector3 position = Fly ? displayCenter + displayDirection * Mathf.Lerp(-HalfPath, HalfPath, age / Duration) : displayCenter;
            view.Move(position, age, Duration);
        }

        private void Schedule()
        {
            long length = EnvMan.instance.m_dayLengthSec;
            // The night crosses midnight. Use the same ID from dusk (85%) to dawn (15%).
            int current = (int)Math.Floor(Now / length + .15);
            double untilDawn = (current + .15) * length - Now;
            if (!EnvMan.IsNight() || untilDawn < 31 || untilDawn > .30 * length || start > 0 && current == night) return;
            if (night == current && (mode == 0 || Time.time < retry)) return;
            var peers = new List<long>();
            if (Player.m_localPlayer && !Player.m_localPlayer.InInterior()) peers.Add(ZNet.GetUID());
            foreach (var peer in ZNet.instance.GetPeers())
                if (peer.IsReady() && !peer.m_characterID.IsNone() && !Character.InInterior(peer.m_refPos))
                    peers.Add(peer.m_uid);
            if (peers.Count == 0) return;
            if (night != current)
            {
                Clear();
                night = current;
                int roll = Random.Range(0, 4);
                mode = roll < 2 ? 0 : roll - 1;
                gifts = Random.Range(1, 4);
                delivered = 0;
                dropHeights = default;
                start = 0;
            }
            observer = peers[Random.Range(0, peers.Count)];
            retry = Time.time + 5;
            Publish();
        }

        private bool TryView(out Vector3 result, out int heading, out Vector3 heights, bool checkGifts)
        {
            heights = default;
            result = default;
            heading = 0;
            var player = Player.m_localPlayer;
            var camera = Utils.GetMainCamera();
            if (!player || !camera || player.InInterior() || player.IsDead() || player.InIntro() || !EnvMan.IsNight()) return false;
            var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .5f) return false;
            int obstacles = LayerMask.GetMask("terrain", "Default", "static_solid", "piece");
            for (int i = 0; i < 16; i++)
            {
                var radial = Quaternion.Euler(0, Random.Range(-32f, 32f), 0) * forward;
                var point = player.transform.position + radial * Random.Range(12f, Fly ? 32f : 23f);
                if (!ZoneSystem.instance.GetGroundHeight(point, out point.y) || point.y < 31 ||
                    ZoneSystem.instance.IsBlocked(point)) continue;
                var dir = Fly ? Vector3.Cross(radial, Vector3.up) : -radial;
                int angle = Mathf.RoundToInt(Quaternion.LookRotation(dir).eulerAngles.y);
                dir = Quaternion.Euler(0, angle, 0) * Vector3.forward;
                if (Fly)
                {
                    point.y = FlightHeight(point, dir);
                    if (Physics.Linecast(point - dir * HalfPath, point + dir * HalfPath, obstacles)) continue;
                }
                var target = point + Vector3.up;
                var screen = camera.WorldToViewportPoint(target);
                if (screen.z <= 0 || screen.x < .1f || screen.x > .9f || screen.y < .1f || screen.y > .9f ||
                    Vector3.Distance(camera.transform.position, target) * RenderSettings.fogDensity > 1 ||
                    Physics.Linecast(camera.transform.position, target, obstacles)) continue;
                if (checkGifts && !FindDrops(point, dir, out heights)) continue;
                result = point;
                heading = angle;
                return true;
            }
            return false;
        }

        private static float FlightHeight(Vector3 midpoint, Vector3 direction)
        {
            float highest = 0;
            for (float d = -HalfPath; d <= HalfPath; d += 1)
            {
                var point = midpoint + direction * d;
                float height = WorldGenerator.instance.GetHeight(point);
                if (ZoneSystem.instance.GetGroundHeight(point, out float local)) height = Mathf.Max(height, local);
                highest = Mathf.Max(highest, height);
            }
            return highest + 9;
        }

        private Vector3 Offset(Vector3 direction, int index) => Fly
            ? direction * Mathf.Lerp(-HalfPath, HalfPath, Rules.GiftFraction(index, gifts))
            : Quaternion.Euler(0, 120 * index, 0) * Vector3.forward * 1.4f;

        // The observer has the terrain edits and buildings loaded even on a headless server.
        // Only heights cross the network. The server derives all horizontal positions.
        private bool FindDrops(Vector3 point, Vector3 direction, out Vector3 heights)
        {
            heights = default;
            for (int i = 0; i < gifts; i++)
            {
                Vector3 p = point + Offset(direction, i);
                if (!ZoneSystem.instance.GetGroundHeight(p, out p.y) || ZoneSystem.instance.IsBlocked(p) ||
                    !Rules.ValidDropHeight(p.y, WorldGenerator.instance.GetHeight(p)))
                    return false;
                heights[i] = p.y;
            }
            return true;
        }

        private void Accept(long sender, int id, Vector3 point, int angle, Vector3 heights)
        {
            if (sender == ZNet.GetUID() && !Player.m_localPlayer) return;
            if (sender != observer || id != night || start != 0 || mode == 0 || !EnvMan.IsNight() ||
                !(point.sqrMagnitude < 10000 * 10000) || angle < 0 || angle > 360) return;
            Vector3? anchor = sender == ZNet.GetUID() ? Player.m_localPlayer.transform.position :
                ZNet.instance.GetPeer(sender)?.m_refPos;
            if (!anchor.HasValue || Utils.DistanceXZ(anchor.Value, point) > 40) return;
            yaw = angle;
            float ground = WorldGenerator.instance.GetHeight(point);
            if (ground < 31 || !Fly && Mathf.Abs(point.y - ground) > 5) return;
            if (Fly)
            {
                float closest = Mathf.Clamp(Vector3.Dot(anchor.Value - point, Direction), -HalfPath, HalfPath);
                if (Utils.DistanceXZ(anchor.Value, point + Direction * closest) < 10) return;
                float minimum = FlightHeight(point, Direction);
                if (point.y > minimum + 8) return;
                point.y = Mathf.Max(minimum, point.y);
            }
            for (int i = 0; i < gifts; i++)
            {
                float reference = WorldGenerator.instance.GetHeight(point + Offset(Direction, i));
                if (!Rules.ValidDropHeight(heights[i], reference)) return;
            }
            dropHeights = heights;
            center = point;
            start = (long)(Now * 1000);
            Publish();
        }

        private void DropGifts(float age)
        {
            var prefab = ZNetScene.instance.GetPrefab("TreasureChest_meadows");
            if (!prefab) return;
            while (delivered < gifts)
            {
                float fraction = Rules.GiftFraction(delivered, gifts);
                if (age < Duration * (Fly ? fraction : 1)) return;
                Vector3 p = center + Offset(Direction, delivered);
                if (!ZoneSystem.instance.GetGroundHeight(p, out p.y))
                    p.y = dropHeights[delivered] > 31 ? dropHeights[delivered] : WorldGenerator.instance.GetHeight(p);
                if (p.y <= 31 || ZoneSystem.instance.IsBlocked(p))
                {
                    // Construction during the flight can block a previously clear spot.
                    bool found = false;
                    for (int i = 0; i < 12; i++)
                    {
                        Vector3 nearby = p + Quaternion.Euler(0, i * 30, 0) * Vector3.forward * 3;
                        if (!ZoneSystem.instance.GetGroundHeight(nearby, out nearby.y) || nearby.y <= 31 ||
                            ZoneSystem.instance.IsBlocked(nearby)) continue;
                        p = nearby;
                        found = true;
                        break;
                    }
                    if (!found) return;
                }
                try
                {
                    Containers.CreatingGift = true;
                    Instantiate(prefab, p + Vector3.up * .05f, Quaternion.Euler(0, yaw, 0));
                }
                finally { Containers.CreatingGift = false; }
                delivered++;
                Publish();
            }
        }

        private void Clear()
        {
            view?.Remove();
            view = null;
        }

        private void OnDestroy() => Clear();
    }
}
