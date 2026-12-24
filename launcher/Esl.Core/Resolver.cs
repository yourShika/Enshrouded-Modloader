namespace Esl.Core;

/// <summary>Result for one mod. The names in status.json are the same words in snake_case.</summary>
public enum ModState
{
    /// <summary>Will be loaded. Not in status.json: there the core writes "loaded" or "active".</summary>
    Load,
    Disabled,
    BadManifest,
    DuplicateId,
    WrongSide,
    BadFile,
    Quarantined,
    SkippedForeign,
    Conflict,
    MissingDep,
    Cycle,
}

/// <summary>One folder of the mod store. Manifest is null if it cannot be used.</summary>
public sealed record ModCandidate(string Folder, Manifest? Manifest, string ManifestProblem, string FileProblem, string EntrySha256)
{
    public string Id => Manifest?.Id ?? Folder;
}

public sealed record ModDecision(string Id, ModState State, string Reason);

public sealed record ResolveInput(
    Side Side,
    IReadOnlySet<string> Enabled,
    IReadOnlyList<ModCandidate> Candidates,
    ForeignReport Foreign,
    IReadOnlySet<(string Id, string Sha256)> Quarantine);

public sealed record Resolution(IReadOnlyList<string> Order, IReadOnlyDictionary<string, ModDecision> Decisions);

/// <summary>
/// Which mods are loaded, in which order, and why others are left out (contracts 4.1 rule 4 and 4.2).
/// The C++ core has the same rules; both are tested with the cases in tests/fixtures/resolve.
/// </summary>
public static class Resolver
{
    /// <summary>Two active mods of such a group would do the same work twice.</summary>
    private static readonly HashSet<string> ExclusiveGroups = new() { "autoloot" };

    public static Resolution Resolve(ResolveInput input)
    {
        Dictionary<string, ModDecision> decisions = new();
        List<Manifest> remaining = new();
        foreach (IGrouping<string, ModCandidate> group in input.Candidates.GroupBy(c => c.Id).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            ModDecision? own = CheckAlone(input, group.Key, group.ToList());
            if (own != null)
                decisions[group.Key] = own;
            else
                remaining.Add(group.First().Manifest!);
        }

        foreach (ModDecision conflict in remaining.Select(m => FindConflict(m, remaining, input.Foreign)).OfType<ModDecision>().ToList())
            Remove(conflict);

        while (remaining.Select(m => FindMissing(m, remaining)).OfType<ModDecision>().FirstOrDefault() is ModDecision missing)
            Remove(missing);

        foreach (Manifest member in remaining.Where(m => Reaches(m, m.Id, remaining)).ToList())
            Remove(new ModDecision(member.Id, ModState.Cycle, "Mods brauchen sich gegenseitig, es gibt keine mögliche Startreihenfolge."));
        while (remaining.Select(m => FindMissing(m, remaining)).OfType<ModDecision>().FirstOrDefault() is ModDecision orphan)
            Remove(orphan);

        List<string> order = Order(remaining);
        foreach (string id in order)
            decisions[id] = new ModDecision(id, ModState.Load, "");
        return new Resolution(order, decisions);

        void Remove(ModDecision decision)
        {
            decisions[decision.Id] = decision;
            remaining.RemoveAll(m => m.Id == decision.Id);
        }
    }

    // Everything that can be said about a mod without looking at the other mods.
    private static ModDecision? CheckAlone(ResolveInput input, string id, List<ModCandidate> candidates)
    {
        if (!input.Enabled.Contains(id))
            return new ModDecision(id, ModState.Disabled, "Im Profil ausgeschaltet.");
        ModCandidate first = candidates[0];
        if (first.Manifest is not Manifest manifest)
            return new ModDecision(id, ModState.BadManifest, first.ManifestProblem);
        if (candidates.Count > 1)
            return new ModDecision(id, ModState.DuplicateId, $"Dieselbe Mod liegt mehrfach vor: {string.Join(", ", candidates.Select(c => c.Folder))}.");
        if (!manifest.Sides.Contains(input.Side))
            return new ModDecision(id, ModState.WrongSide, $"Diese Mod gehört nicht auf den {input.Side.Title()}.");
        if (first.FileProblem.Length > 0)
            return new ModDecision(id, ModState.BadFile, first.FileProblem);
        if (input.Quarantine.Contains((id, first.EntrySha256)))
            return new ModDecision(id, ModState.Quarantined, "Die Mod hat einen früheren Start zum Absturz gebracht und bleibt gesperrt.");
        if (manifest.Replaces.Any(input.Foreign.ShroudtopiaMods.Contains))
            return new ModDecision(id, ModState.SkippedForeign, "Wird bereits von Shroudtopia geladen.");
        return null;
    }

    private static ModDecision? FindConflict(Manifest mod, List<Manifest> remaining, ForeignReport foreign)
    {
        foreach (ModReference reference in mod.Conflicts)
        {
            Manifest? other = remaining.FirstOrDefault(o => o.Id != mod.Id && reference.Matches(o.Id, o.Version));
            if (other != null)
                return Conflict(reference.Reason.Length > 0 ? reference.Reason : $"Verträgt sich nicht mit „{other.Name}“ {other.Version}.");
        }
        foreach (string group in mod.Groups.Where(ExclusiveGroups.Contains))
        {
            if (foreign.Hits.FirstOrDefault(h => h.Active && h.Groups.Contains(group)) is ForeignHit hit)
                return Conflict($"„{hit.Name}“ erledigt dieselbe Aufgabe. {hit.Remedy}");
            if (remaining.FirstOrDefault(o => o.Id != mod.Id && o.Groups.Contains(group)) is Manifest twin)
                return Conflict($"„{twin.Name}“ erledigt dieselbe Aufgabe. Bitte nur eine der beiden Mods einschalten.");
        }
        return null;

        ModDecision Conflict(string reason) => new(mod.Id, ModState.Conflict, reason);
    }

    private static ModDecision? FindMissing(Manifest mod, List<Manifest> remaining)
    {
        ModReference? missing = mod.Requires.FirstOrDefault(r => !remaining.Any(o => r.Matches(o.Id, o.Version)));
        return missing == null ? null
            : new ModDecision(mod.Id, ModState.MissingDep, $"Benötigt „{missing.Id}“{(missing.Range == null ? "" : $" in Version {missing.Range}")}. Diese Mod fehlt oder startet nicht.");
    }

    /// <summary>True if the chain of required mods leads from a mod to the target.</summary>
    private static bool Reaches(Manifest from, string target, List<Manifest> mods)
    {
        HashSet<string> seen = new();
        Stack<Manifest> open = new(new[] { from });
        while (open.TryPop(out Manifest? mod))
        {
            foreach (ModReference required in mod.Requires)
            {
                if (required.Id == target)
                    return true;
                if (seen.Add(required.Id) && mods.FirstOrDefault(m => m.Id == required.Id) is Manifest next)
                    open.Push(next);
            }
        }
        return false;
    }

    // Always the first mod by id whose needs are met. A circle of optional mods must not stop anything,
    // so there only the required ones count.
    private static List<string> Order(List<Manifest> mods)
    {
        List<Manifest> waiting = mods.OrderBy(m => m.Id, StringComparer.Ordinal).ToList();
        List<string> order = new();
        while (waiting.Count > 0)
        {
            Manifest next = waiting.FirstOrDefault(m => !Waits(m.Requires.Concat(m.Optional), m)) ?? waiting.First(m => !Waits(m.Requires, m));
            waiting.Remove(next);
            order.Add(next.Id);
        }
        return order;

        bool Waits(IEnumerable<ModReference> references, Manifest mod) =>
            references.Any(r => r.Id != mod.Id && waiting.Any(o => o.Id == r.Id));
    }
}
