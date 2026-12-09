using Scp914;
using SCPSLBot.AI.FirstPersonControl.Mind.Item;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using InventorySystem.Items;

namespace SCPSLBot.AI.FirstPersonControl.Mind.Scp914
{
    internal class WaitForItemUpgrading : IAction
    {
        public readonly ItemType InputItemType;
        public readonly IItemBeliefCriteria[] OutputCriterias;
        public readonly Scp914KnobSetting Setting;

        public WaitForItemUpgrading(ItemType inputItemType, IEnumerable<IItemBeliefCriteria> outputCriterias, Scp914KnobSetting setting)
        {
            this.InputItemType = inputItemType;
            this.OutputCriterias = outputCriterias.ToArray();
            this.Setting = setting;
        }

        private ItemInIntakeChamber<ItemOfType> itemInIntakeChamber;
        private Scp914RunningOnSetting runningOnSetting;
        private readonly List<ItemsInOutakeChamber> itemInOutakeChamberBeliefs = new();

        public void SetEnabledByBeliefs(FpcMind fpcMind)
        {
            this.itemInIntakeChamber = fpcMind.ActionEnabledBy<ItemInIntakeChamber<ItemOfType>>(this, b => b.Criteria.Equals(this.InputItemType), b => b.PositionRelative.HasValue);
            this.runningOnSetting = fpcMind.ActionEnabledBy<Scp914RunningOnSetting, Scp914KnobSetting?>(this, b => Setting, b => b.RunningKnobSetting);
        }

        public void SetImpactsBeliefs(FpcMind fpcMind)
        {
            foreach (var outputCriteria in this.OutputCriterias)
            {
                var itemInOutakeChamberBelief = fpcMind.ActionImpacts<ItemsInOutakeChamber>(this, b => b.Criteria.Equals(outputCriteria));
                this.itemInOutakeChamberBeliefs.Add(itemInOutakeChamberBelief);
            }
        }

        public float Cost => 15f;   // scp914 running total time

        // The machine runs 10 s and the output settles shortly after.
        public float TimeoutSeconds => 25f;

        private float? lastItemsTransformedTime;

        public void Reset()
        {
            this.lastItemsTransformedTime = this.runningOnSetting.ItemsTransformedTime;
        }

        public ActionStatus Tick()
        {
            if (this.lastItemsTransformedTime == this.runningOnSetting.ItemsTransformedTime)
            {
                return ActionStatus.Running;
            }

            if (!this.itemInIntakeChamber.PositionRelative.HasValue)
            {
                if (BotLog.Verbose) Debug.Log($"{this.itemInIntakeChamber} has no position value.");
                return ActionStatus.Failed;
            }

            var itemRelativePosition = this.itemInIntakeChamber.PositionRelative.Value;
            foreach (var itemsInOutakeChamberBelief in this.itemInOutakeChamberBeliefs)
            {
                itemsInOutakeChamberBelief.AddRelativePosition(itemRelativePosition);
            }

            this.itemInIntakeChamber.Update(null);
            return ActionStatus.Completed;
        }

        public void Stop()
        {
        }

        public bool OnFailed()
        {
            // The dropped item is gone or never upgraded; forget it so the plan starts over.
            this.itemInIntakeChamber.Update(null);
            return false;
        }

        public override string ToString()
        {
            return $"{nameof(WaitForItemUpgrading)}({this.InputItemType}, {this.Setting})";
        }
    }
}
