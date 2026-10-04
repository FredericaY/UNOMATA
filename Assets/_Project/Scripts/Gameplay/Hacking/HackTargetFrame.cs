using System;
using UnityEngine;

namespace Unomata.Gameplay
{
    public readonly struct HackTargetFrame
    {
        public Guid Context { get; }
        public Guid HostId { get; }
        public int Frame { get; }
        public bool IsCameraReady { get; }
        public bool CanPresent { get; }
        public Vector3 CameraPosition { get; }
        public Vector3 CameraForward { get; }
        public Vector3 PlayerPosition { get; }
        public HackTargetFrame(Guid context, Guid host, int frame, bool ready, bool canPresent,
            Vector3 cameraPosition, Vector3 cameraForward, Vector3 playerPosition)
        {
            Context = context; HostId = host; Frame = frame; IsCameraReady = ready; CanPresent = canPresent;
            CameraPosition = cameraPosition; CameraForward = cameraForward; PlayerPosition = playerPosition;
        }
    }
}
