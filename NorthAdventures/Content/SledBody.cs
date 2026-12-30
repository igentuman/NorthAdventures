using System;
using System.Collections.Generic;
using HarmonyLib;
using NorthAdventures.Patches;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Content
{
    // Moves the sled and seats the rider. Only the client that owns the sled runs the physics,
    // so the rider takes ownership, just like a player who pulls a cart.
    internal sealed class SledBody : MonoBehaviour, IDoodadController
    {
        internal const string RiderPoint = "NA_SledRider";
        private const string Request = "NA_RequestRide", Response = "NA_RideResponse";
        private const float ParkedMass = 1000;
        // Sideways, the runners hold on gentle slopes and drift a little in fast turns.
        private const float SideBite = 6, SideGrip = 5, CarveEnergy = .8f;
        // How fast the nose follows the steering, and half the distance between the runners.
        private const float TurnResponse = 8, HalfWidth = .8f;
        // Share of the downhill pull that the game's light player body is spared while towing.
        private const float TowHelp = .85f;
        // Trodden snow stays at a mask of about 0.16, so only untouched snow is worth another step.
        private const float SnowDepth = .2f;

        // Copied with the prefab. Lowers the snow beside the furrow, so the sled stays in view.
        public GameObject? shoulder;

        private static readonly Action LetGoOfCarts =
            AccessTools.MethodDelegate<Action>(AccessTools.Method(typeof(Vagon), "DetachAll"));
        private static PhysicsMaterial? glide, park;

        private ZNetView view = null!;
        private Rigidbody body = null!;
        private Vagon vagon = null!;
        private ConfigurableJoint? tow;
        private Transform seat = null!;
        private Collider[] shell = null!;
        private GameObject? footprint;
        private Player? rider;
        private float input, lean, groundTime = -1;
        private bool parked, wasOwner, seam, obstacle;
        private float travelBaseMass, travelLoadFactor;
        private bool towMass;
        private GrapplingPoint? hook;
        private Vector3 rope;
        private float slackTime;
        private bool reeling;
        private Vector3 contacts, ground = Vector3.up, lastStep, lastShoulder;
        private Vector3 sentVelocity, sentSpin;
        private readonly List<(IDestructible target, float time)> impacts = new List<(IDestructible, float)>();

        internal bool Ridden => rider;

        private void Awake()
        {
            view = GetComponent<ZNetView>();
            // The placement ghost has no network data.
            if (view.GetZDO() == null)
            {
                enabled = false;
                return;
            }
            body = GetComponent<Rigidbody>();
            vagon = GetComponent<Vagon>();
            travelBaseMass = vagon.m_baseMass;
            travelLoadFactor = vagon.m_itemWeightMassFactor;
            seat = transform.Find(RiderPoint);
            shell = Array.FindAll(GetComponentsInChildren<Collider>(), c => !c.isTrigger);
            body.centerOfMass = new Vector3(0, .4f, -.3f);
            if (!glide)
            {
                glide = new PhysicsMaterial("NA_SledGlide")
                {
                    dynamicFriction = 0, staticFriction = 0, frictionCombine = PhysicsMaterialCombine.Minimum
                };
                park = new PhysicsMaterial("NA_SledPark")
                {
                    dynamicFriction = 1, staticFriction = 1, frictionCombine = PhysicsMaterialCombine.Maximum
                };
            }
            footprint = ZNetScene.instance.GetPrefab("Player")?.GetComponent<Character>().m_deepSnowWalkObj;
            view.Register(Request, OnRequest);
            view.Register<bool>(Response, OnResponse);
        }

        private void Start()
        {
            if (!enabled || !view.IsOwner()) return;
            // Snow settles again within two hours. Uncover a sled that was left standing in it.
            Tread(shoulder, transform.position);
            for (int i = -2; i <= 2; i++) TreadRunners(transform.position + i * transform.forward);
        }

        internal void RequestRide(Player player)
        {
            if (player.IsAttached()) return;
            if (player.IsEncumbered())
            {
                player.Message(MessageHud.MessageType.Center, "$se_encumbered_start");
                return;
            }
            LetGoOfCarts();
            view.InvokeRPC(Request);
        }

        private void OnRequest(long sender)
        {
            if (!view.IsOwner()) return;
            bool free = !vagon.InUse();
            if (free) view.GetZDO().SetOwner(sender);
            view.InvokeRPC(sender, Response, free);
        }

        private void OnResponse(long sender, bool granted)
        {
            var player = Player.m_localPlayer;
            if (!player) return;
            if (!granted)
            {
                player.Message(MessageHud.MessageType.Center, "$msg_inuse");
                return;
            }
            if (player.IsAttached() || player.IsDead() || player.IsTeleporting()) return;
            // The reply can arrive before the new owner does.
            view.ClaimOwnership();
            rider = player;
            input = lean = 0;
            // A rope attached on foot would go on pulling the player.
            if (GrapplingPoint.m_localGrappler) GrapplingPoint.m_localGrappler.Break(early: true);
            body.WakeUp();
            player.StartDoodadControl(this);
            player.AttachStart(seat, gameObject, hideWeapons: !SledGrapple.IsHook(player.GetCurrentWeapon()), isBed: false, onShip: false,
                "attach_chair", new Vector3(-1.7f, -.3f, 0));
        }

        public void OnUseStop(Player player)
        {
            rider = null;
            Unhook();
            player.AttachStop();
        }

        public void ApplyControlls(Vector3 moveDir, Vector3 lookDir, bool run, bool autoRun, bool block)
        {
            input = moveDir.x;
            if (block) Unhook();
        }

        internal void Hook(GrapplingPoint point)
        {
            hook = point;
            rope = Vector3.zero;
            slackTime = 0;
            reeling = false;
        }

        internal bool IsHooked(GrapplingPoint point) => hook && hook == point;

        private void Unhook()
        {
            if (hook) hook!.Break(early: true);
            hook = null;
        }

        // A sled destroyed under its rider gets no OnUseStop. The rope must not carry the player off.
        private void OnDestroy()
        {
            if (ZNetScene.instance) Unhook();
        }

        public Component GetControlledComponent() => this;
        public Vector3 GetPosition() => seat.position;
        public bool IsValid() => this;

        internal void Dismantle(Player player)
        {
            if (!PrivateArea.CheckAccess(transform.position)) return;
            // Other clients only see the rider and the state in the ZDO.
            bool busy = GetComponent<SledModules>().Occupied || Player.GetClosestPlayer(seat.position, .3f) ||
                vagon.IsAttached() && !vagon.IsAttached(player) ||
                view.GetZDO().GetInt(ZDOVars.s_inUse) == 1;
            if (busy) player.Message(MessageHud.MessageType.Center, "$msg_inuse");
            else GetComponent<WearNTear>().Remove();
        }

        private void OnCollisionEnter(Collision hit)
        {
            Touch(hit);
            if (parked || !view.IsOwner() || hit.contactCount == 0) return;
            float speed = Mathf.Min(sentVelocity.magnitude, hit.relativeVelocity.magnitude);
            if (speed < SledMotion.ImpactSpeed) return;

            // Unity has already slowed the body by the time the collision arrives.
            ContactPoint contact = default;
            float approach = 0;
            for (int i = 0; i < hit.contactCount; i++)
            {
                var point = hit.GetContact(i);
                float closing = Mathf.Min(-Vector3.Dot(sentVelocity, point.normal),
                    Vector3.Dot(hit.relativeVelocity, point.normal));
                if (closing <= approach) continue;
                approach = closing;
                contact = point;
            }
            float power = SledMotion.Impact(speed, approach);
            if (power > 0) Strike(contact, power);
        }

        private void Strike(ContactPoint contact, float power)
        {
            var target = contact.otherCollider.GetComponentInParent<IDestructible>();
            if (target == null) return;

            // Both runners and the deck can strike the same target in separate callbacks.
            impacts.RemoveAll(entry => Time.fixedTime - entry.time > .5f);
            foreach (var entry in impacts)
                if (entry.target == target) return;

            var damage = new HitData
            {
                m_point = contact.point, m_dir = sentVelocity.normalized,
                m_hitCollider = contact.otherCollider, m_hitType = HitData.HitType.Cart
            };
            switch (target)
            {
                case Character mob when !mob.IsPlayer() && !mob.IsTamed():
                    damage.m_damage.m_blunt = power * .5f;
                    damage.m_pushForce = Mathf.Sqrt(power);
                    break;
                case TreeBase _:
                    damage.m_damage.m_chop = power * .65f;
                    break;
                case Destructible plant when plant.m_destructibleType == DestructibleType.Tree ||
                                             plant.name.Contains("Bush"):
                    damage.m_damage.m_chop = power;
                    break;
                case Destructible stone when stone.name.StartsWith("rock", StringComparison.OrdinalIgnoreCase):
                case MineRock5 rock when IsRock(rock, rock.m_name):
                case MineRock mine when IsRock(mine, mine.m_name):
                    if (power < 12 * 12) return;
                    damage.m_damage.m_pickaxe = power * .35f;
                    // The intact shell forwards the hit to a new mesh with a slightly different surface.
                    if (target is Destructible) damage.m_radius = .5f;
                    break;
                default:
                    return;
            }
            impacts.Add((target, Time.fixedTime));
            if (rider) damage.SetAttacker(rider);
            target.Damage(damage);
            // A broken bush or sapling should not stop the sled like a wall.
            if (damage.m_damage.m_chop > 0 && target is Destructible brush &&
                !brush.GetComponent<ZNetView>().IsValid())
            {
                body.linearVelocity = sentVelocity * .85f;
                body.angularVelocity = sentSpin;
            }
        }

        private static bool IsRock(Component target, string name)
        {
            if (!string.IsNullOrEmpty(name)) return name == "Rock";
            // MineRock5 renames its root when it builds the fractured mesh.
            var zdo = target.GetComponent<ZNetView>().GetZDO();
            var prefab = zdo != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
            return prefab && prefab!.name.StartsWith("rock", StringComparison.OrdinalIgnoreCase);
        }

        private void OnCollisionStay(Collision hit) => Touch(hit);

        private void Touch(Collision hit)
        {
            var land = hit.collider.GetComponent<Heightmap>();
            if (!land) obstacle = true;
            for (int i = 0; i < hit.contactCount; i++)
            {
                var contact = hit.GetContact(i);
                if (land && Vector3.Dot(contact.normal, ground) < .985f && AtEdge(land, contact.point)) seam = true;
                else if (contact.normal.y > .3f) contacts += contact.normal;
            }
        }

        private static bool AtEdge(Heightmap land, Vector3 point)
        {
            Vector3 offset = point - land.transform.position;
            return Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.z)) > land.m_width * land.m_scale / 2 - .3f;
        }

        internal void StartTowing(ConfigurableJoint joint)
        {
            // Vagon may attach after our FixedUpdate, just before the joint's first solve.
            tow = joint;
            // Keep the original load at the hitch while giving collisions four times the inertia.
            joint.massScale = TowMassScale;
            SetParked(false);
            joint.yMotion = ConfigurableJointMotion.Free;
            AlignTow(joint);
        }

        private void AlignTow(ConfigurableJoint joint)
        {
            // The joint rotates with the runners. Keep its free axis vertical even over a crest
            // so the locked forward axis can't hold the player above the ground.
            Vector3 up = Quaternion.Inverse(body.rotation) * Vector3.up;
            joint.axis = Vector3.Cross(up, Vector3.forward).normalized;
            joint.secondaryAxis = up;
        }

        private void FixedUpdate()
        {
            if (!view.IsValid()) return;
            bool owner = view.IsOwner();
            if (rider && (!owner || !rider!.IsAttached() || rider.IsDead() || rider.IsTeleporting()))
                rider!.StopDoodadControl();
            if (owner) Move();
            wasOwner = owner;
            sentVelocity = body.linearVelocity;
            sentSpin = body.angularVelocity;
        }

        // Each terrain tile has its own collision mesh, and a runner that crosses to the next tile
        // trips over the hidden edge. Replace that kick with the motion over unbroken ground.
        private void CrossSeam()
        {
            Vector3 velocity = sentVelocity + Physics.gravity * Time.fixedDeltaTime;
            body.linearVelocity = velocity - ground * Mathf.Min(0, Vector3.Dot(velocity, ground));
            body.angularVelocity = sentSpin;
        }

        private void Move()
        {
            if (contacts != Vector3.zero)
            {
                ground = contacts.normalized;
                groundTime = Time.time;
                contacts = Vector3.zero;
            }
            bool towed = vagon.IsAttached();
            if (towed && tow) AlignTow(tow!);
            if (!parked && seam && !obstacle && sentVelocity.sqrMagnitude > 9) CrossSeam();
            seam = obstacle = false;
            float speed = body.linearVelocity.magnitude;
            bool grounded = Time.time - groundTime < .1f;
            // On placement or ownership transfer use the incoming speed, not stale local contacts.
            bool hold = SledMotion.Park(parked && wasOwner, towed || rider, grounded || !wasOwner, speed);
            if (!wasOwner || hold != parked || towMass != (bool)tow) SetParked(hold);
            if (parked)
            {
                if (!body.IsSleeping()) ResistPush();
                return;
            }

            Vector3 up = grounded ? ground : Vector3.up;
            if (hook) Reel(up, speed, grounded);
            lean = SledMotion.Lean(lean, rider ? input : 0, Time.fixedDeltaTime);
            float slip = grounded ? Slide(up, speed, towed) : 0;
            Turn(up, speed, slip, towed, grounded);
            if (grounded) Step();
        }

        private const float TowMassScale = 4;

        private void SetParked(bool value)
        {
            parked = value;
            if (parked && view.GetZDO().GetBool(SledModules.Workbench)) ClearWorkbench();
            // Vagon refreshes mass every five seconds. Apply the same load calculation
            // immediately so the hitch never has to pull the parked mass.
            towMass = tow && !parked;
            float scale = towMass ? TowMassScale : 1;
            vagon.m_baseMass = parked ? ParkedMass : travelBaseMass * scale;
            vagon.m_itemWeightMassFactor = travelLoadFactor * scale;
            body.mass = vagon.m_baseMass + vagon.m_container.GetInventory().GetTotalWeight() * vagon.m_itemWeightMassFactor;
            foreach (var part in shell) part.sharedMaterial = value ? park : glide;
        }

        private void ResistPush()
        {
            // Velocity changes bypass mass, and a sleeping body has no fresh contacts.
            // Leave downward motion free so a newly placed sled can settle on the ground.
            var velocity = body.linearVelocity;
            float fall = Mathf.Min(0, velocity.y);
            velocity.y -= fall;
            if (velocity.sqrMagnitude > .08f * .08f)
                body.linearVelocity = Vector3.ClampMagnitude(velocity, .08f) + Vector3.up * fall;
            if (body.angularVelocity.sqrMagnitude > .2f * .2f)
                body.angularVelocity = Vector3.ClampMagnitude(body.angularVelocity, .2f);
        }

        // Only pulls along the ground, and only while the runners touch it, so the rope can't lift the sled.
        private void Reel(Vector3 up, float speed, bool grounded)
        {
            float length = Vector3.Distance(hook!.transform.position, transform.position);
            if (length > hook.m_maxLength ||
                hook.m_equipCheck && !rider!.IsItemTypeEquiped(hook.m_equipCheck.m_itemData))
            {
                Unhook();
                return;
            }
            // A sleeping body reports no ground contact.
            body.WakeUp();
            rope = Vector3.ProjectOnPlane(hook.transform.position - transform.position, up);
            if (Vector3.Dot(body.linearVelocity, rope.normalized) > SledMotion.SlackSpeed)
            {
                reeling = true;
                slackTime = 0;
            }
            else slackTime += Time.fixedDeltaTime;
            if (SledMotion.LetGo(rope.magnitude, reeling, slackTime)) Unhook();
            else if (grounded) body.linearVelocity += rope.normalized * (SledMotion.Pull(speed) * Time.fixedDeltaTime);
        }

        private float Slide(Vector3 up, float speed, bool towed)
        {
            float dt = Time.fixedDeltaTime;
            Vector3 velocity = body.linearVelocity;
            if (towed) velocity -= Vector3.ProjectOnPlane(Physics.gravity, up) * (TowHelp * dt);
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, up).normalized;
            Vector3 right = Vector3.Cross(up, forward);
            float along = Vector3.Dot(velocity, forward);
            float aside = Vector3.Dot(velocity, right);
            float slip = Mathf.MoveTowards(aside, 0, (SideBite + SideGrip * Mathf.Abs(aside)) * dt);
            if (speed > .1f)
            {
                // Carving turns the motion into the new direction instead of braking.
                float gained = CarveEnergy * (aside * aside - slip * slip) * Mathf.Abs(along) / speed;
                along = Mathf.Sign(along) * Mathf.Sqrt(along * along + gained);
            }
            along = Mathf.MoveTowards(along, 0, SledMotion.Slowdown(speed) * dt);
            body.linearVelocity = forward * along + right * slip + up * Vector3.Dot(velocity, up);
            return aside;
        }

        private void Turn(Vector3 up, float speed, float slip, bool towed, bool grounded)
        {
            float dt = Time.fixedDeltaTime;
            Vector3 spin = body.angularVelocity;
            float yaw = Vector3.Dot(spin, up);
            Vector3 roll = spin - up * yaw;
            // Rights a tipped sled. In the air it is weaker, so jumps still look natural.
            roll += Vector3.Cross(transform.up, up) * ((grounded ? 20 : 4) * dt);
            roll *= 1 - 3 * dt;
            if (!towed && grounded)
            {
                float along = Vector3.Dot(body.linearVelocity, transform.forward);
                float target = lean * SledMotion.TurnRate(along) * Mathf.Deg2Rad;
                // A sled that slides sideways swings its nose downhill, unless the rider steers.
                target += (1 - Mathf.Abs(lean)) * slip / Mathf.Max(speed, 2);
                if (hook)
                {
                    Vector3 forward = Vector3.ProjectOnPlane(transform.forward, up);
                    target += SledMotion.Swing(Vector3.SignedAngle(forward, rope, up)) * Mathf.Deg2Rad;
                }
                yaw = Mathf.Lerp(yaw, target, TurnResponse * dt);
            }
            body.angularVelocity = roll + up * yaw;
        }

        private void Step()
        {
            Vector3 way = body.linearVelocity, here = transform.position;
            if (way.sqrMagnitude < .01f || (here - lastStep).sqrMagnitude < 1) return;
            lastStep = here;
            // Collisions run on the ground under the snow, so the way has to be open before the bow gets there.
            Vector3 ahead = here + way.normalized * 2.2f + way * .1f;
            if ((here - lastShoulder).sqrMagnitude > 6)
            {
                lastShoulder = here;
                Tread(shoulder, ahead);
            }
            TreadRunners(ahead);
        }

        // The two runner tracks can leave a ridge down the middle of the worktop.
        internal void ClearWorkbench()
        {
            Tread(footprint, transform.position - transform.forward * 3.2f);
            TreadRunners(transform.position - transform.forward * 2.85f);
            TreadRunners(transform.position - transform.forward * 3.75f);
        }

        // One footprint is two metres wide, which is too narrow for the whole sled.
        private void TreadRunners(Vector3 point)
        {
            Vector3 side = transform.right * HalfWidth;
            Tread(footprint, point - side);
            Tread(footprint, point + side);
        }

        private void Tread(GameObject? shape, Vector3 point)
        {
            var land = Heightmap.FindHeightmap(point);
            if (shape && land && land.GetBiome(point) == Heightmap.Biome.DeepNorth &&
                land.GetCultivationMask(point) > SnowDepth)
                Object.Instantiate(shape, point, transform.rotation);
        }
    }
}
