# Poker audit

Launch a scoped poker audit using the specialist agents.

Input: $ARGUMENTS — audit scope (e.g. "ranges", "coaching prompts", "ICM calculations", "hand history parsing", "HUD stats", or "full")

## Available specialists

| Agent | Domain |
|---|---|
| `poker-pro` | Strategy validation, coaching logic, format-aware advice |
| `poker-math` | EV, ICM, odds, side pots, bounties, pot accounting |
| `poker-ranges` | GTO/exploitative ranges, positions, table sizes |
| `coaching-ai` | AI prompt quality, hallucination, context injection |
| `hand-history` | Parsing, normalization, replay consistency |
| `hud-analyst` | Stats calculation, profiling, leak detection |
| `poker-qa` | Test coverage for poker-specific logic |

## Process

### 1. Scope selection
Based on $ARGUMENTS, select the relevant specialists:
- `"ranges"` → poker-ranges, poker-pro
- `"coaching"` or `"prompts"` → coaching-ai, poker-pro
- `"math"` or `"ICM"` → poker-math
- `"parsing"` or `"hand history"` → hand-history
- `"HUD"` or `"stats"` → hud-analyst, poker-math
- `"leaks"` → hud-analyst, poker-pro
- `"full"` → all specialists
- Other → infer the best subset, explain the choice.

### 2. Repository map
Before delegating, build a quick inventory of relevant files:
```bash
find backend/src/PokerCoach.Domain/Poker -type f -name "*.cs" | head -30
find backend/src/PokerCoach.Application/Coaching -type f -name "*.cs" | head -20
find backend/src/PokerCoach.HandHistories -type f -name "*.cs" | head -20
```

### 3. Briefing
Brief each specialist with:
- Exact scope and what to look at
- Relevant file paths from the repository map
- Any known issues or recent changes to focus on

### 4. Synthesis
After specialists report:
- Deduplicate findings across specialists.
- Resolve conflicts by stronger evidence.
- Rank findings P0 → P3 with player impact.
- Produce a unified backlog with acceptance criteria.

## Output

One consolidated report with: scope, specialists used, findings by severity, evidence, recommended fixes, and remaining uncertainties. Flag any findings marked NEEDS_VALIDATION for manual review.
