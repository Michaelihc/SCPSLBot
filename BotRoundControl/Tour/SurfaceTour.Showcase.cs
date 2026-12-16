#nullable enable
using System;
using System.Linq;
using LabApi.Features.Wrappers;
using Mirror;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp953;
using PlayerRoles.PlayableScps.Scp953.Disguises;
using UnityEngine;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private readonly SurfacePad pad = new();
    private readonly Showcase gallery = new();
    private bool padOpen, galleryOpen;
    private ReferenceHub? performer;
    private float changeAt;

    private void EnterGallery(Visitor v)
    {
        if (!galleryOpen)
        {
            galleryOpen = true;
            gallery.Open(SelectPedestal);
            changeAt = Now;
        }
        // Leave one physics step for the floor and the shared waypoint to register.
        Enter(v, Lesson.Arriving, "");
    }

    private void Seat(Visitor v)
    {
        Vector3 seat = gallery.Seat(v.Lane);
        if (!TourRoute.Supported(seat)) throw new InvalidOperationException("Gallery floor unavailable.");
        if (v.Step == Lesson.Arriving)
        {
            EndExploration(v);
            Assign(v, RoleTypeId.Scientist);
        }
        TourRoute.Face(v.Player, seat, seat + Vector3.forward);
        Enter(v, Lesson.Gallery, "showcase");
    }

    // All spectators watch the same native transformation, including late arrivals.
    // A new visitor never resets the actor or another visitor's interaction.
    private void Perform()
    {
        if (!galleryOpen || Now < changeAt) return;
        if (performer == null) return;
        if (performer.roleManager.CurrentRole is not Scp953Role fox)
        {
            if (!TourRoute.Supported(gallery.Stage)) throw new InvalidOperationException("Display plinth unavailable.");
            SpawnActor(performer, RoleTypeId.Scp953, gallery.Stage, gallery.Stage + Vector3.back);
            changeAt = Now + 4;
            return;
        }
        if (!fox.SubroutineModule.TryGetSubroutine<Scp953PolymorphicAbility>(out var forms))
            throw new InvalidOperationException("Missing SCP-953 form controller.");
        var essence = performer.playerStats.GetModule<EssenceStat>();
        essence.CurValue = essence.MaxValue;
        if (fox.FullyDisguised) forms.ServerRequestReveal(useEssence: false);
        else if (fox.FullyRevealed)
        {
            if (!Scp953DisguiseRegistry.TryGetDisguise(RoleTypeId.Scientist, out var scientist))
                throw new InvalidOperationException("Missing scientist disguise.");
            forms.ServerRequestDisguise(scientist, useEssence: false, ClientDisguiseRequestType.DisguiseMenuSelf);
        }
        else return;
        changeAt = Now + 5;
    }

    private void SelectPedestal(Player player, Activity activity, Vector3 point)
    {
        if (!Active || !group.TryGetValue(player.ReferenceHub, out var v) || !ReferenceEquals(player, v.Player)
            || !v.Valid || v.Step != Lesson.Gallery || v.Selection.HasValue || Now >= v.Deadline
            || player.Role != RoleTypeId.Scientist || !gallery.Inside(player.Position)
            || Vector3.Distance(player.Position, point) > 3) return;
        v.Selection = (activity, point);
    }

    private void ObserveGallery(Visitor v)
    {
        if (!gallery.Inside(v.Player.Position))
        {
            v.Selection = null;
            Seat(v);
            return;
        }
        if (v.Selection is not { } choice) return;
        v.Selection = null;
        v.PairUntil = 0;
        if (v.Player.Role != RoleTypeId.Scientist || Vector3.Distance(v.Player.Position, choice.point) > 3) return;
        if (choice.activity == Activity.Visit)
        {
            v.ExploreRequested = true;
            return;
        }
        if (!v.Place.Reserve(group.Values.Select(other => other.Place), choice.activity))
        {
            v.Feedback = "单人教学暂满  ·  金色与红色训练场仍可加入";
            v.FeedbackUntil = Now + 4;
            return;
        }
        if (choice.activity == Activity.Controls)
        {
            v.Route.OpenLane(v.Place.Room, (player, point) =>
            {
                if (Active && ReferenceEquals(player, v.Player) && group.TryGetValue(v.Hub, out var current)
                    && ReferenceEquals(current, v) && v.Valid && !v.Joining && Vector3.Distance(player.Position, point) <= 3)
                    v.ExploreRequested = true;
            });
        }
        else JoinPool(v);
        Enter(v, Lesson.Preparing, "");
    }

    private void StartPractice(Visitor v)
    {
        if (!TourRoute.Supported(v.Route.Start)) throw new InvalidOperationException("Practice floor unavailable.");
        if (v.Pool == null)
        {
            Assign(v, RoleTypeId.Scp953);
            FaceStart(v);
            Enter(v, Lesson.Mask);
            return;
        }
        ResetParticipant(v);
        Enter(v, v.Place.Activity == Activity.Guard ? Lesson.Defend : Lesson.Sandbox);
    }

    private void ClearUnusedScenery()
    {
        if (padOpen && !group.Values.Any(v => v.Step == Lesson.Surface))
        {
            padOpen = false;
            pad.Clear();
        }
        if (galleryOpen && !group.Values.Any(v => v.Step is Lesson.Arriving or Lesson.Gallery))
        {
            galleryOpen = false;
            if (performer != null) NetworkServer.Destroy(performer.gameObject);
            performer = null;
            gallery.Clear();
        }
    }
}
