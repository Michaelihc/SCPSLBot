using Interactables.Interobjects.DoorUtils;
using PlayerRoles.FirstPersonControl;
using SCPSLBot.AI.FirstPersonControl.Perception;
using SCPSLBot.AI.FirstPersonControl.Perception.Senses;
using SCPSLBot.AI.FirstPersonControl.Brain;
using PlayerRoles;
using SCPSLBot.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Profiling;

namespace SCPSLBot.AI.FirstPersonControl
{
    internal class FpcBotPerception : IDisposable
    {
        // Capacity must be reserved before constructing a sense. If List.Add had to grow after a
        // SightSense constructor succeeded and that growth OOMed, the just-created disposable
        // would never enter this ownership list and constructor rollback could not reach it.
        public List<ISense> Senses { get; } = new(8);
        public DoorsWithinSightSense DoorsSense { get; private set; }
        public ItemsInInventorySense InventorySense { get; private set; }

        #region Debugging
        public Dictionary<Collider, (int, string)> Layers { get; } = new Dictionary<Collider, (int, string)>();
        #endregion

        public FpcBotPerception(FpcBotPlayer fpcBotPlayer)
        {
            try
            {
                Senses.Add(new ItemsWithinSightSense(fpcBotPlayer));

                DoorsSense = new DoorsWithinSightSense(fpcBotPlayer);
                Senses.Add(DoorsSense);

                InventorySense = new ItemsInInventorySense(fpcBotPlayer);
                Senses.Add(InventorySense);

                Senses.Add(new GlassSightSense(fpcBotPlayer));
                Senses.Add(new LockersWithinSightSense(fpcBotPlayer));
                Senses.Add(new SpatialSense(fpcBotPlayer));
                roomSense = new RoomSightSense(fpcBotPlayer);
                Senses.Add(roomSense);
                Senses.Add(new InteractablesWithinSightSense(fpcBotPlayer));

                foreach (var sense in Senses)
                {
                    if (sense is IColliderSense colliderSense)
                        colliderSenses.Add(colliderSense);
                }
                jobHandlesBuffer = new NativeArray<JobHandle>(colliderSenses.Count, Allocator.Persistent);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private readonly List<IColliderSense> colliderSenses = new(5);
        private readonly RoomSightSense roomSense;
        private SphereCollider trigger;

        public void Attach(PerceptionComponent component, SphereCollider sensingTrigger, RoleTypeId role)
        {
            perceptionComponent = component;
            trigger = sensingTrigger;
            int layers = 0;
            foreach (var sense in colliderSenses)
                layers |= sense.CandidateLayers;
            // PhysX need only create pairs for layers which can feed a sight sense.
            trigger.excludeLayers = ~layers;
            component.TriggerEnter += OnTriggerEnter;
            component.TriggerExit += OnTriggerExit;
            SetRole(role);
        }

        public void SetRole(RoleTypeId role)
        {
            if (trigger == null)
                return;

            bool active = ObjectiveBehavior.AppliesTo(role);
            if (trigger.enabled == active)
                return;

            trigger.enabled = active;
            // Disabling a collider does not deliver exit callbacks. The next objective life
            // must start with a fresh overlap set when the trigger is enabled again.
            if (!active)
            {
                foreach (var sense in colliderSenses)
                    sense.ClearCandidates();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!trigger.enabled || other == null)
                return;

            int layer = 1 << other.gameObject.layer;
            foreach (var sense in colliderSenses)
            {
                if ((sense.CandidateLayers & layer) != 0)
                    sense.ProcessEnter(other);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            // Layers may have changed since enter. Remove by identity from every owner.
            foreach (var sense in colliderSenses)
                sense.ProcessExit(other);
        }

        public IEnumerator<JobHandle> Update(bool maintainObjectiveBeliefs)
        {
            if (isDisposed)
                yield break;

            roomSense.RaiseEvents = maintainObjectiveBeliefs;
            if (!maintainObjectiveBeliefs)
            {
                roomSense.ProcessSensedItems();
                yield break;
            }

            int count = 0;
            try
            {
                foreach (var sense in colliderSenses)
                {
                    var job = sense.ScheduleSight();
                    if (job.HasValue)
                        jobHandlesBuffer[count++] = job.Value;
                }

                if (count > 0)
                {
                    yield return JobHandle.CombineDependencies(jobHandlesBuffer.GetSubArray(0, count));
                    count = 0;
                }

                if (isDisposed)
                    yield break;

                // Publish all results before belief callbacks inspect other senses.
                foreach (var sense in colliderSenses)
                    sense.ReadSightResults();
                for (int i = 0; i < Senses.Count; i++)
                    Senses[i].ProcessSensedItems();
            }
            finally
            {
                // Scheduling may have failed after other senses submitted work. Dispose()
                // independently joins each owned job if the bot was torn down mid-frame.
                if (count > 0 && !isDisposed)
                    JobHandle.CompleteAll(jobHandlesBuffer.GetSubArray(0, count));
            }
        }

        public IEnumerable<DoorVariant> GetDoorsOnPath(IEnumerable<Vector3> pathOfPoints)
        {
            var rays = pathOfPoints.Zip(pathOfPoints.Skip(1), (point, nextPoint) => new Ray(point, nextPoint - point));

            var doorsOnPath = rays
                .Select(ray => DoorsSense.DoorsWithinSight
                    .FirstOrDefault(door => door.GetComponentsInChildren<Collider>()
                        .Any(collider => collider.Raycast(ray, out _, 1f))))
                .Where(d => d != null);

            return doorsOnPath;
        }

        public T GetSense<T>() where T : class
        {
            return Senses.Find(s => s is T) as T;
        }

        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
            RemoveTriggerHandlers();

            foreach (var sense in Senses)
            {
                try
                {
                    (sense as IDisposable)?.Dispose();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }

            colliderSenses.Clear();
            Senses.Clear();
            Layers.Clear();
            if (jobHandlesBuffer.IsCreated)
            {
                jobHandlesBuffer.Dispose();
            }
        }

        private void RemoveTriggerHandlers()
        {
            if (perceptionComponent == null)
            {
                return;
            }

            perceptionComponent.TriggerEnter -= OnTriggerEnter;
            perceptionComponent.TriggerExit -= OnTriggerExit;
            perceptionComponent = null;
            trigger = null;
        }

        private NativeArray<JobHandle> jobHandlesBuffer;
        private PerceptionComponent perceptionComponent;
        private bool isDisposed;
    }
}
