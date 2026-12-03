using System;
using System.Collections.Generic;
using UnityEngine;

namespace SCPSLBot.AI.FirstPersonControl.Perception.Senses
{
    internal class SpatialSense : ISense
    {
        public event Action<Vector3> OnSensedPlayerPosition;

        public SpatialSense(FpcBotPlayer botPlayer)
        {
            _botPlayer = botPlayer;
        }

        public void ProcessSensedItems()
        {
            var playerPosition = _botPlayer.PlayerPosition;
            OnSensedPlayerPosition?.Invoke(playerPosition);
        }


        private readonly FpcBotPlayer _botPlayer;
    }
}
