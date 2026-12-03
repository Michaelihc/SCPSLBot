using Interactables;
using Scp914;
using SCPSLBot.AI.FirstPersonControl.Perception.Senses.Sight;
using System;
using UnityEngine;

namespace SCPSLBot.AI.FirstPersonControl.Perception.Senses
{
    internal sealed class Scp914ControlsSightSense : SightSense<InteractableCollider>
    {
        private static readonly LayerMask InteractableLayer = LayerMask.GetMask("InteractableNoPlayerCollision");
        protected override LayerMask LayerMask => InteractableLayer;

        public event Action<InteractableCollider> OnSensedControl;

        public Scp914ControlsSightSense(FpcBotPlayer botPlayer) : base(botPlayer) { }

        protected override InteractableCollider GetComponent(Collider collider)
        {
            var interactable = base.GetComponent(collider);
            return interactable != null && interactable.Target is Scp914Controller ? interactable : null;
        }

        public override void ProcessSightSensedItems()
        {
            foreach (var control in ComponentsWithinSight)
                OnSensedControl?.Invoke(control);
        }
    }
}
