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

/// <summary>Folder: the name in esl/mods; for a sound package the same as the id.</summary>
public sealed record ModDecision(string Folder, ModState State, string Reason);

/// <summary>LoaderVersion is null if no loader is installed; then nothing is said about it.</summary>
public sealed record ResolveInput(
    Side Side,
    ModVersion? LoaderVersion,
    string Build,
    IReadOnlySet<string> Enabled,
    IReadOnlyList<ModCandidate> Candidates,
    ForeignReport Foreign,
    IReadOnlySet<(string Id, string Sha256)> Quarantine);

/// <summary>Decisions: one per folder in esl/mods.</summary>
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
        foreach (ModCandidate candidate in input.Candidates.OrderBy(c => c.Folder, StringComparer.Ordinal))
        {
            ModDecision? own = CheckAlone(input, candidate);
            if (own != null)
                decisions[candidate.Folder] = own;
            else
                remaining.Add(candidate.Manifest!);
        }

        foreach (ModDecision conflict in remaining.Select(m => FindConflict(m, remaining, input.Foreign)).OfType<ModDecision>().ToList())
            Remove(conflict);

        RemoveUnmet();
        foreach (Manifest member in remaining.Where(m => Reaches(m, m.Id, remaining)).ToList())
            Remove(new ModDecision(member.Id, ModState.Cycle, "Mods brauchen sich gegenseitig, es gibt keine mögliche Startreihenfolge."));
        RemoveUnmet();

        List<string> order = Order(remaining);
        foreach (string id in order)
            decisions[id] = new ModDecision(id, ModState.Load, "");
        return new Resolution(order, decisions);

        void RemoveUnmet()
        {
            while (remaining.Select(m => FindMissing(input, m, remaining)).OfType<ModDecision>().FirstOrDefault() is ModDecision missing)
                Remove(missing);
        }

        void Remove(ModDecision decision)
        {
            decisions[decision.Folder] = decision;
            remaining.RemoveAll(m => m.Id == decision.Folder);
        }
    }

    // Everything that can be said about a mod without looking at the other mods.
    private static ModDecision? CheckAlone(ResolveInput input, ModCandidate mod)
    {
        if (!input.Enabled.Contains(mod.Id))
            return LeftOut(ModState.Disabled, "Im Profil ausgeschaltet.");
        if (mod.Manifest is not Manifest manifest)
            return LeftOut(ModState.BadManifest, mod.ManifestProblem);
        if (mod.Folder != manifest.Id)
        {
            return input.Candidates.Count(c => c.Manifest?.Id == manifest.Id) > 1
                ? LeftOut(ModState.DuplicateId, $"Die Mod „{manifest.Id}“ liegt mehrfach vor. Bitte den Ordner „{mod.Folder}“ entfernen.")
                : LeftOut(ModState.BadManifest, $"Der Ordner muss „{manifest.Id}“ heißen.");
        }
        if (!manifest.Sides.Contains(input.Side))
            return LeftOut(ModState.WrongSide, $"Diese Mod ist nur für {input.Side.Other().Object()}.");
        if (mod.FileProblem.Length > 0)
            return LeftOut(ModState.BadFile, mod.FileProblem);
        if (input.Quarantine.Contains((mod.Id, mod.EntrySha256)))
            return LeftOut(ModState.Quarantined, "Die Mod hat einen früheren Start zum Absturz gebracht und bleibt gesperrt.");
        if (manifest.Replaces.Any(input.Foreign.ShroudtopiaMods.Contains))
            return LeftOut(ModState.SkippedForeign, "Wird bereits von Shroudtopia geladen.");
        return null;

        ModDecision LeftOut(ModState state, string reason) => new(mod.Folder, state, reason);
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
                return Conflict($"„{hit.Name}“ sammelt ebenfalls automatisch. Du findest sie unter „Andere Loader“.");
            if (remaining.FirstOrDefault(o => o.Id != mod.Id && o.Groups.Contains(group)) is Manifest twin)
                return Conflict($"„{twin.Name}“ erledigt dieselbe Aufgabe. Bitte nur eine der beiden Mods einschalten.");
        }
        return null;

        ModDecision Conflict(string reason) => new(mod.Id, ModState.Conflict, reason);
    }

    private static ModDecision? FindMissing(ResolveInput input, Manifest mod, List<Manifest> remaining)
    {
        if (input.LoaderVersion is ModVersion loader && !mod.LoaderRange.Contains(loader))
            return new ModDecision(mod.Id, ModState.MissingDep, $"Benötigt ESL Loader in Version {mod.LoaderRange}, installiert ist {loader}.");
        if (mod.BlocksUntestedBuilds && !mod.TestedBuilds.Contains(input.Build))
            return new ModDecision(mod.Id, ModState.MissingDep, $"Die Mod ist für diese Spielversion ({Installation.BuildTextOf(input.Build)}) nicht gemacht.");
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
