namespace BossMod.Dawntrail.Advanced.Ad01TheMerchantsTale.Ad012DaryaTheSeamaid;

sealed class HydrobulletAssignments(BossModule module)
{
    private const float SpotRadius = 1f;
    private (ulong First, ulong Second, DateTime Activation, WPos FirstSpot, WPos SecondSpot)? _assignment;

    public bool AddAIHints(Actor actor, List<Components.GenericStackSpread.Spread> spreads, AIHints hints)
    {
        var party = module.Raid.WithoutSlot(true, true, true);
        if (party.Length != 2 || party[0].IsDead || party[1].IsDead || spreads.Count != 2
            || module.Raid.Members.Take(PartyState.MaxPartySize).Count(static m => m.IsValid()) != 2
            || !spreads.Exists(s => s.Target == party[0]) || !spreads.Exists(s => s.Target == party[1]))
        {
            _assignment = null;
            return false;
        }

        // Party slot 0 is the local player on each client; actor IDs give both clients the same order.
        var first = party[0].InstanceID < party[1].InstanceID ? party[0] : party[1];
        var second = first == party[0] ? party[1] : party[0];
        if (actor != first && actor != second)
            return false;

        var activation = spreads[0].Activation < spreads[1].Activation ? spreads[0].Activation : spreads[1].Activation;
        var slot = module.Raid.FindSlot(first.InstanceID);
        var treasure = module.FindComponent<SunkenTreasure>()!.ActiveAOEs(slot, first);
        var water = module.FindComponent<Hydrofall>()!.ActiveAOEs(slot, first);
        var hazards = treasure.Length != 0 ? treasure : water;
        if (_assignment is not { } current || current.First != first.InstanceID || current.Second != second.InstanceID || current.Activation != activation
            || !Safe(current.FirstSpot, hazards) || !Safe(current.SecondSpot, hazards))
        {
            _assignment = null;
            var spots = SafeSpots(treasure, water);
            var separation = Math.Max(spreads[0].Radius, spreads[1].Radius) + 2f * SpotRadius + 1f;
            if (spots.Count != 2 || (spots[0] - spots[1]).LengthSq() <= separation * separation)
                return false;

            // Take the western safe pocket first, or the northern one when the pockets share a column.
            var delta = spots[0] - spots[1];
            if (Math.Abs(delta.X) > 1f ? delta.X > 0f : delta.Z > 0f)
                (spots[0], spots[1]) = (spots[1], spots[0]);
            _assignment = (first.InstanceID, second.InstanceID, activation, spots[0], spots[1]);
        }

        var assigned = _assignment.Value;
        var destination = actor == first ? assigned.FirstSpot : assigned.SecondSpot;
        hints.AddForbiddenZone(new SDInvertedCircle(destination, SpotRadius), activation);
        hints.GoalZones.Add(AIHints.GoalSingleTarget(destination, SpotRadius, 10f));
        return true;
    }

    private List<WPos> SafeSpots(ReadOnlySpan<Components.GenericAOEs.AOEInstance> treasure, ReadOnlySpan<Components.GenericAOEs.AOEInstance> water)
    {
        List<WPos> candidates = [];
        var hazards = treasure.Length != 0 ? treasure : water;
        if (treasure.Length != 0)
        {
            var circle = false;
            for (var i = 0; i < treasure.Length; ++i)
            {
                ref readonly var aoe = ref treasure[i];
                if (aoe.Shape is AOEShapeDonut)
                    candidates.Add(aoe.Origin);
                else if (aoe.Shape is AOEShapeCircle)
                    circle = true;
            }
            // Wait for the four donuts and the first exploding orb before choosing its two safe pockets.
            if (candidates.Count != 4 || !circle)
                return [];

            for (var i = 0; i < candidates.Count; ++i)
            {
                var origin = candidates[i];
                var best = origin;
                var clearance = Clearance(origin, hazards);
                for (var x = -2.5f; x <= 2.5f; x += 0.5f)
                {
                    for (var z = -2.5f; z <= 2.5f; z += 0.5f)
                    {
                        var candidate = origin + new WDir(x, z);
                        var candidateClearance = Clearance(candidate, hazards);
                        if (candidateClearance > clearance)
                        {
                            best = candidate;
                            clearance = candidateClearance;
                        }
                    }
                }
                candidates[i] = best;
            }
        }
        else if (water.Length != 0)
        {
            candidates.Add(module.Center + new WDir(-16f, -16f));
            candidates.Add(module.Center + new WDir(16f, -16f));
            candidates.Add(module.Center + new WDir(-16f, 16f));
            candidates.Add(module.Center + new WDir(16f, 16f));
        }

        for (var i = candidates.Count - 1; i >= 0; --i)
        {
            if (!Safe(candidates[i], hazards))
                candidates.RemoveAt(i);
        }
        return candidates;
    }

    private bool Safe(WPos position, ReadOnlySpan<Components.GenericAOEs.AOEInstance> hazards)
        => Clearance(position, hazards) > SpotRadius + 0.5f;

    private float Clearance(WPos position, ReadOnlySpan<Components.GenericAOEs.AOEInstance> hazards)
    {
        var offset = position - module.Center;
        var clearance = module.Bounds.Radius - Math.Max(Math.Abs(offset.X), Math.Abs(offset.Z));
        for (var i = 0; i < hazards.Length; ++i)
        {
            ref readonly var aoe = ref hazards[i];
            if (aoe.Risky)
                clearance = Math.Min(clearance, aoe.Shape.Distance(aoe.Origin, aoe.Rotation).Distance(position));
        }
        return clearance;
    }
}
