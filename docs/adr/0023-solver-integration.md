# ADR-0023 — Solver integration: scope, approach and asymmetric stacks

- Status: Accepted
- Date: 2026-11-09
- Extends ADR-0009 (ranges: sources and naming).

## Context

ADR-0009 established that "GTO" is reserved for what we compute and can reproduce. Push/fold equilibria
(3–20 BB, `PushFoldNash`) are the only block that qualifies today; all other ranges are hand-written
references. ADR-0009 explicitly deferred deep-stack solver integration to a future ADR.

Two practical gaps are now visible:

1. **Asymmetric stacks.** `PushFoldNash` assumes equal stacks. In practice, tournament tables rarely have
   equal stacks. A 12 BB hero facing a 25 BB big blind or a 6 BB short-stack shove makes different
   decisions than the symmetric chart says. Coaching debriefs reference symmetric charts when the real
   spot is often asymmetric, reducing the accuracy of the AI context.

2. **Deep-stack preflop.** The reference ranges (ADR-0009 v3) cover raise/fold and limp splits but are
   hand-written approximations. A preflop solver for 40–100 BB would produce defensible frequencies per
   hand, not just "in or out". This matters most for 3-bet/4-bet spots where the reference assigns a
   hand to one action but the solver would show a mixed frequency.

## Decision

### What we compute (GTO label allowed)

1. **Asymmetric push/fold.** Extend `PushFoldNash` to accept per-seat stacks instead of one shared
   value. The fictitious-play algorithm already loops per seat; the change replaces `stackBb` with a
   per-seat value in the pot/equity calculations.

   - **API.** New overload: `Solve(TableFormat, IReadOnlyDictionary<PokerPosition, int> stacks, decimal ante)`.
     The symmetric `Solve(format, stack, ante)` stays for the tools page and drills.
   - **Caching.** Asymmetric charts are keyed by a normalised stack tuple (sorted by seat order,
     clamped to 3–20 BB per seat). The key space is much larger than symmetric charts, so the
     `ConcurrentDictionary` cache is bounded (LRU or size-limited) to avoid unbounded memory.
   - **Consumers.** Tournament/Spin debrief services pass the hero's stack and the big blind's stack
     (HU) or the remaining players' stacks (multi-way) when injecting Nash references into key moments.
     The tools page and drills continue to use symmetric charts.
   - **ICM.** `SolveIcm` gains the same per-seat stacks. Bubble factor is already per-hand.
   - **Tests.** At equal stacks, the asymmetric overload must produce the same chart as the symmetric
     one. A shorter stack should shove wider than a deeper stack at the same position.

2. **Short-stack 3-bet shove.** At 15–25 BB, a 3-bet is typically all-in. This is a two-decision spot
   (open-raise then face a shove) different from pure push/fold. Deferred until asymmetric push/fold is
   done and its consumption patterns are stable.

### What stays as references (no GTO label)

3. **Deep-stack preflop (40+ BB).** We do not integrate a third-party solver. Reasons:

   - **Licensing.** PioSolver, GTO+, MonkerSolver are desktop tools with per-seat or per-machine
     licences, not intended for server-side batch computation. Using their output directly would require
     a licence negotiation and a decision on redistribution rights.
   - **Compute cost.** A preflop solver for 6-max at 100 BB with antes generates a tree of ~10⁸ nodes.
     Running one per user request is not feasible; pre-solving every spot and storing the results is
     feasible but costs several hundred CPU-hours and produces gigabytes of data.
   - **Marginal value.** The target audience (€2–€50 MTT and Spin players) benefits more from clear
     reference ranges, coaching context and leak detection than from per-hand mixed frequencies that
     require deep study to apply. The AI coaching already contextualises the references.
   - **Risk.** Showing solver output that players cannot verify or reproduce conflicts with ADR-0009's
     principle. A self-run solver would be defensible; a copied table would not.

   **Future option.** If we later decide to run a solver, the recommended path is:
   - An open-source equilibrium finder (e.g. a Nash Distance Minimisation implementation) running offline.
   - Pre-solved lookup tables embedded as data, like `preflop-equity.bin`, versioned and documented.
   - Exposed as `SolverRanges` with a separate API, distinct from `ReferenceOpeningRanges`.
   - A new ADR covering compute cost, storage, update cadence and accuracy validation.

4. **Postflop solver.** Out of scope. Postflop trees are orders of magnitude larger than preflop. The
   product addresses postflop through heuristic coaching (c-bet drill, texture-based advice) which is
   more actionable for the audience than node-locked strategies.

## Alternatives considered

- **Embed pre-solved tables from a licensed solver.** Rejected: licensing risk, unverifiable by the user,
  stale when solver versions change.
- **Run PioSolver/GTO+ on a server per request.** Rejected: desktop licence, compute time (minutes per
  spot), not cost-effective for the audience.
- **Open-source poker AI (PokerRL, OpenSpiel, Slumbot).** Research-grade, not maintained for production.
  Worth monitoring; not ready for a product feature.
- **Do nothing.** Acceptable for deep-stack preflop (references are good enough). Not acceptable for
  asymmetric push/fold: the gap between symmetric charts and real tournament spots is visible in every
  debrief.

## Consequences

- `PushFoldNash` gains an asymmetric overload, with bounded cache. Symmetric API stays for tools/drills.
- Debrief services pass actual stacks instead of clamping to one value.
- The "GTO" label extends to asymmetric push/fold charts, within the existing ADR-0009 principle.
- Deep-stack solver is explicitly deferred; the product's competitive advantage stays on coaching quality,
  not raw solver output.
- Adding a solver later does not invalidate this ADR; it becomes a new ADR that builds on the pre-solved
  lookup pattern decided here.
