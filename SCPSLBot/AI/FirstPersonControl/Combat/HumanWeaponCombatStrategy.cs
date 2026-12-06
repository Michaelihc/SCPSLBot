using InventorySystem;
using InventorySystem.Items;
using InventorySystem.Items.Firearms;
using InventorySystem.Items.Firearms.Modules;
using InventorySystem.Items.Firearms.ShotEvents;
using PlayerStatsSystem;
using SCPSLBot.AI.FirstPersonControl.Rotation;
using SCPSLBot.Api;
using UnityEngine;

namespace SCPSLBot.AI.FirstPersonControl.Combat
{
    /// <summary>
    /// Owns human firearm selection, reload cadence, aiming, ADS bursts, recoil feedback, and firing behavior.
    /// Only Standard warmup hands out a firearm; in a normal round a human without a usable firearm does not
    /// engage (<see cref="CanEngage"/>) and the brain's survival behaviors take over.
    /// </summary>
    internal sealed class HumanWeaponCombatStrategy
    {
        private const float ChaseDistance = 11f;
        private const float RetreatDistance = 4.5f;

        private readonly FpcBotCombat combat;
        private float nextReloadAttemptTime;
        private bool adsRequested;
        private ushort adsFirearmSerial;

        public HumanWeaponCombatStrategy(FpcBotCombat combat)
        {
            this.combat = combat;
        }

        public bool IsAdsActive => adsRequested;

        /// <summary>
        /// True when this human can fight: Standard warmup (a firearm is granted on demand) or a
        /// carried firearm with loaded or reserve ammo. Allocation-free; safe to call every frame.
        /// </summary>
        public bool CanEngage()
        {
            return BotServerPolicy.IsStandardWarmup || HasUsableFirearm(combat.BotPlayer.BotHub.PlayerHub);
        }

        /// <summary>A carried firearm that can still fire: loaded rounds, reserve ammo, or no magazine model at all.</summary>
        internal static bool HasUsableFirearm(ReferenceHub hub)
        {
            return TryGetUsableFirearm(hub, out _);
        }

        internal static bool TryGetUsableFirearm(ReferenceHub hub, out Firearm firearm)
        {
            firearm = null;
            var inventory = hub != null ? hub.inventory : null;
            if (inventory == null)
            {
                return false;
            }

            if (inventory.CurInstance is Firearm held && HasAmmo(held))
            {
                firearm = held;
                return true;
            }

            foreach (var item in inventory.UserInventory.Items.Values)
            {
                if (item is Firearm candidate && HasAmmo(candidate))
                {
                    firearm = candidate;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Rounds in the gun plus reserve ammo of its type; firearms without a magazine model count as armed.</summary>
        internal static bool HasAmmo(Firearm firearm)
        {
            if (!firearm.TryGetModule<IPrimaryAmmoContainerModule>(out var primaryAmmo))
            {
                return true;
            }

            return GetLoadedAmmo(firearm, primaryAmmo) > 0 || firearm.Owner.inventory.GetCurAmmo(primaryAmmo.AmmoType) > 0;
        }

        public void OnCombatEnded()
        {
            ReleaseAds();
        }

        public void NotifyShotFired(Firearm firearm)
        {
            if (!BotCombatTuning.HumanlikeCombat || !BotCombatTuning.SimulatedRecoil)
            {
                return;
            }

            GetWeaponRecoilKick(firearm, combat.BotPlayer.Look.ConsecutiveShots, out var upKick, out var sideKick);
            combat.BotPlayer.Look.NotifyShotFired(upKick, sideKick, adsRequested);
        }

        public void Run(CombatTarget target)
        {
            var firearm = EnsureFirearmEquipped();
            var targetPosition = target.Hub.transform.position;
            var surfaceDoorBlockingTarget = combat.OpenSurfaceDoorTowardTarget(target.Hub);

            if (!BotCombatTuning.HumanlikeCombat)
            {
                ReleaseAds();
                RunLegacy(target, firearm, targetPosition, surfaceDoorBlockingTarget);
                return;
            }

            var isReloading = firearm != null && IsReloading(firearm);
            var canAds = firearm != null
                         && !isReloading
                         && firearm.TryGetModule<IAdsModule>(out _);

            var decision = combat.StepHumanMovement(
                targetPosition,
                target.Distance,
                RetreatDistance,
                ChaseDistance,
                target.HasLineOfSight,
                isReloading,
                combat.BotPlayer.ItemLease.IsHeld,
                canAds);

            SyncAds(firearm, decision.WantsAds);

            if (decision.ShouldJump)
            {
                // Drop ADS cleanly before takeoff so jump-strafes hipfire naturally.
                ReleaseAds();
                combat.TriggerCombatJump();
            }

            if (surfaceDoorBlockingTarget || target.Distance > ChaseDistance)
            {
                combat.MoveToCombatPosition(targetPosition);
            }
            else
            {
                combat.ApplyHumanStrafe(targetPosition, target.Distance, RetreatDistance, in decision);
            }

            var aimPoint = ComputeHumanAimPoint(target, adsRequested);
            var aimContext = isReloading ? AimContext.Reloading : AimContext.Combat;
            combat.BotPlayer.Look.ToPosition(aimPoint, aimContext, adsRequested);

            if (!target.HasLineOfSight || firearm == null || Time.time < combat.NextShotTime)
            {
                return;
            }

            PrepareActionForShot(firearm);
            if (isReloading)
            {
                return;
            }

            if (ShouldReload(firearm))
            {
                ReleaseAds();
                TryReloadNormally();
                return;
            }

            if (!decision.BurstAllowsFire)
            {
                return;
            }

            var settings = FpcBotCombat.CurrentSettings;
            // Allow realistic full-auto spray continuation while recoil kick is temporarily above center.
            var recoilAllowance = Mathf.Abs(combat.BotPlayer.Look.RecoilPitch) + (adsRequested ? 1.8f : 3.5f);
            if (!combat.IsAimedAt(aimPoint, settings.AimAngleDegrees + recoilAllowance))
            {
                return;
            }

            combat.NextShotTime = Time.time + settings.ShotCooldownSeconds;
            if (!combat.TryClickDummyAction("Shoot->Click"))
            {
                FireDirectly(firearm, target.Hub);
                NotifyShotFired(firearm);
            }
        }

        private void RunLegacy(CombatTarget target, Firearm firearm, Vector3 targetPosition, bool surfaceDoorBlockingTarget)
        {
            if (surfaceDoorBlockingTarget || target.Distance > ChaseDistance)
            {
                combat.MoveToCombatPosition(targetPosition);
            }
            else
            {
                combat.StrafeAroundTarget(targetPosition, target.Distance, RetreatDistance, ChaseDistance);
            }

            combat.BotPlayer.LookToPosition(target.AimPoint);
            if (!target.HasLineOfSight || firearm == null || Time.time < combat.NextShotTime)
            {
                return;
            }

            PrepareActionForShot(firearm);
            if (IsReloading(firearm))
            {
                return;
            }

            if (ShouldReload(firearm))
            {
                TryReloadNormally();
                return;
            }

            var settings = FpcBotCombat.CurrentSettings;
            if (!combat.IsAimedAt(target.AimPoint, settings.AimAngleDegrees))
            {
                return;
            }

            combat.NextShotTime = Time.time + settings.ShotCooldownSeconds;
            if (!combat.TryClickDummyAction("Shoot->Click"))
            {
                FireDirectly(firearm, target.Hub);
            }
        }

        private Vector3 ComputeHumanAimPoint(CombatTarget target, bool isAds)
        {
            var ratio = combat.BotPlayer.Look.SampleAimHeightRatio(isAds);
            var bodyBase = target.Hub.transform.position;
            var camera = target.Hub.PlayerCameraReference;
            var headPos = camera != null ? camera.position : bodyBase + Vector3.up * 1.65f;
            // Shift smoothly between mid-chest and head, automatically tracking target jumps and crouches.
            return Vector3.Lerp(bodyBase, headPos, ratio);
        }

        private void SyncAds(Firearm firearm, bool wantsAds)
        {
            if (!wantsAds || firearm == null)
            {
                ReleaseAds();
                return;
            }

            var currentlyAds = LinearAdsModule.GetAdsTargetForSerial(firearm.ItemSerial);
            if (currentlyAds)
            {
                adsRequested = true;
                adsFirearmSerial = firearm.ItemSerial;
                return;
            }

            if (combat.TryClickExactDummyAction("Zoom->Hold"))
            {
                adsRequested = true;
                adsFirearmSerial = firearm.ItemSerial;
            }
        }

        private void ReleaseAds()
        {
            // Always query/click Zoom->Release whenever the dummy emulator reports Zoom held, even if
            // a previous release raced DummyKeyEmulator._scheduledEntries before LateUpdate().
            if (combat.TryClickExactDummyAction("Zoom->Release"))
            {
                adsRequested = false;
                adsFirearmSerial = 0;
                return;
            }

            var held = combat.BotPlayer.BotHub.PlayerHub.inventory?.CurInstance as Firearm;
            if (held == null || !LinearAdsModule.GetAdsTargetForSerial(held.ItemSerial))
            {
                adsRequested = false;
                adsFirearmSerial = 0;
            }
        }

        private static void GetWeaponRecoilKick(Firearm firearm, int consecutiveShots, out float upKick, out float sideKick)
        {
            if (firearm != null
                && firearm.TryGetModule<RecoilPatternModule>(out var recoilMod)
                && recoilMod.VerticalKickScale != null
                && recoilMod.HorizontalKickScale != null)
            {
                var eval = recoilMod.Evaluate(consecutiveShots, 1f);
                if (eval.UpKick > 0.05f || Mathf.Abs(eval.SideKick) > 0.02f)
                {
                    upKick = Mathf.Clamp(Mathf.Abs(eval.UpKick), 0.55f, 5.2f);
                    sideKick = Mathf.Clamp(Mathf.Abs(eval.SideKick), 0.25f, 2.4f);
                    return;
                }
            }

            var category = firearm != null ? firearm.FirearmCategory : FirearmCategory.Rifle;
            switch (category)
            {
                case FirearmCategory.LightMachineGun:
                    upKick = 1.95f;
                    sideKick = 0.95f;
                    break;
                case FirearmCategory.Shotgun:
                    upKick = 4.20f;
                    sideKick = 1.25f;
                    break;
                case FirearmCategory.SubmachineGun:
                    upKick = 1.00f;
                    sideKick = 0.55f;
                    break;
                case FirearmCategory.Revolver:
                    upKick = 3.10f;
                    sideKick = 0.80f;
                    break;
                case FirearmCategory.Pistol:
                    upKick = 1.75f;
                    sideKick = 0.60f;
                    break;
                default:
                    upKick = 1.45f;
                    sideKick = 0.70f;
                    break;
            }
        }

        private Firearm EnsureFirearmEquipped()
        {
            var inventory = combat.BotPlayer.BotHub.PlayerHub.inventory;
            if (inventory.CurInstance is Firearm currentFirearm)
            {
                if (adsRequested && adsFirearmSerial != currentFirearm.ItemSerial)
                {
                    ReleaseAds();
                }

                return currentFirearm;
            }

            ReleaseAds();

            if (combat.BotPlayer.ItemLease.IsHeld)
            {
                // Something else holds the hands for a moment (a keycard at a door); fire once it is done.
                return null;
            }

            Firearm firearm = null;
            foreach (var item in inventory.UserInventory.Items.Values)
            {
                if (item is not Firearm candidate)
                {
                    continue;
                }

                firearm ??= candidate;
                if (HasAmmo(candidate))
                {
                    firearm = candidate;
                    break;
                }
            }

            // Standard warmup arms every human; a normal round never conjures a weapon.
            if (firearm == null && BotServerPolicy.IsStandardWarmup)
            {
                firearm = inventory.ServerAddItem(ItemType.GunCOM15, ItemAddReason.AdminCommand) as Firearm;
            }

            if (firearm == null)
            {
                return null;
            }

            inventory.ServerSelectItem(firearm.ItemSerial);
            PrepareActionForShot(firearm);
            return firearm;
        }

        private static void PrepareActionForShot(Firearm firearm)
        {
            if (!firearm.TryGetModule<AutomaticActionModule>(out var action))
            {
                return;
            }

            action.Cocked = true;
            if (!action.OpenBolt
                && action.AmmoStored <= 0
                && firearm.TryGetModule<IPrimaryAmmoContainerModule>(out var primaryAmmo)
                && primaryAmmo.AmmoStored > 0)
            {
                action.ServerCycleAction();
            }

            action.BoltLocked = false;
            action.ServerResync();
        }

        private static bool ShouldReload(Firearm firearm)
        {
            if (!firearm.TryGetModule<IPrimaryAmmoContainerModule>(out var primaryAmmo))
            {
                return false;
            }

            return HumanWeaponReloadPolicy.ShouldAttemptReload(
                GetLoadedAmmo(firearm, primaryAmmo),
                firearm.Owner.inventory.GetCurAmmo(primaryAmmo.AmmoType));
        }

        private static int GetLoadedAmmo(Firearm firearm, IPrimaryAmmoContainerModule primaryAmmo)
        {
            var loaded = primaryAmmo.AmmoStored;
            if (firearm.TryGetModule<AutomaticActionModule>(out var action))
            {
                loaded += action.AmmoStored;
            }

            return loaded;
        }

        private static bool IsReloading(Firearm firearm)
        {
            return firearm.TryGetModule<IReloaderModule>(out var reloader) && reloader.IsReloadingOrUnloading;
        }

        private void TryReloadNormally()
        {
            if (Time.time < nextReloadAttemptTime)
            {
                return;
            }

            nextReloadAttemptTime = Time.time + 0.45f;
            combat.TryClickDummyAction("Reload->Click");
        }

        private static void FireDirectly(Firearm firearm, ReferenceHub target)
        {
            if (firearm.TryGetModule<IHitregModule>(out var hitreg))
            {
                hitreg.Fire(target, new BulletShotEvent(firearm.ItemId));
                return;
            }

            target.playerStats.DealDamage(new FirearmDamageHandler(firearm, 18f, 0.35f)
            {
                Hitbox = HitboxType.Body,
            });
        }
    }
}
