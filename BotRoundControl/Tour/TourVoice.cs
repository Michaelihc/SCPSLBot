#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LabApi.Features.Wrappers;
using MEC;
using UnityEngine;
using VoiceChat.Networking;
using Logger = LabApi.Features.Console.Logger;

namespace SCPSLBot.Warmup;

// Each resource contains mono Opus packets at the native 10 ms cadence, prefixed
// by a one-byte packet length. No runtime TTS service or audio decoder is needed.
internal sealed class TourVoice
{
    private SpeakerToy? speaker;
    private CoroutineHandle playback;

    public void Open()
    {
        int id = Enumerable.Range(1, 255).Reverse()
            .FirstOrDefault(i => SpeakerToy.List.All(s => s.ControllerId != i));
        if (id == 0) throw new InvalidOperationException("No free speaker controller.");
        speaker = SpeakerToy.Create(new Vector3(0, 300, 0), networkSpawn: false) ?? throw new InvalidOperationException("No speaker prefab.");
        speaker.ControllerId = (byte)id;
        speaker.IsSpatial = false;
        // Native playback still distance-culls non-spatial speakers.
        speaker.MaxDistance = 500f;
        speaker.Volume = 0.85f;
        speaker.Spawn();
    }

    public float Play(string name, IEnumerable<Player> audience, float delay)
    {
        Timing.KillCoroutines(playback);
        using var stream = typeof(TourVoice).Assembly.GetManifestResourceStream("Tour." + name + ".frames")
            ?? throw new InvalidDataException("Missing tour narration: " + name);
        using var reader = new BinaryReader(stream);
        var packets = new List<byte[]>();
        while (stream.Position < stream.Length)
            packets.Add(reader.ReadBytes(reader.ReadByte()));
        playback = Timing.RunCoroutine(StreamPackets(packets, audience, delay));
        return delay + packets.Count * 0.01f;
    }

    private IEnumerator<float> StreamPackets(List<byte[]> packets, IEnumerable<Player> audience, float delay)
    {
        double next = Time.realtimeSinceStartupAsDouble + delay;
        foreach (byte[] data in packets)
        {
            while (Time.realtimeSinceStartupAsDouble < next) yield return Timing.WaitForOneFrame;
            if (speaker == null || speaker.IsDestroyed) yield break;
            var message = new AudioMessage(speaker.ControllerId, data, data.Length);
            foreach (Player player in audience)
            {
                if (player.IsDestroyed || player.ReferenceHub == null || !player.IsReady) continue;
                try { player.Connection.Send(message); }
                catch (Exception ex) { Logger.Warn("[SurfaceTour] " + ex.Message); }
            }
            next = Math.Max(next + 0.01, Time.realtimeSinceStartupAsDouble - 0.05);
        }
    }

    public void Close()
    {
        Timing.KillCoroutines(playback);
        speaker?.Destroy();
        speaker = null;
    }
}
