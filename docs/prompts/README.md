# NutsIQ — Prompts de coaching par format

Ce dossier contient les 8 prompts de référence, un par combinaison format × compétition.
Chaque prompt est un system prompt complet, spécialisé pour le format de table et le type de compétition.

Dans l'application, ces prompts sont assemblés dynamiquement par `AnthropicCoachingModel.cs`
à partir des helpers `FormatExpertise()`, `FormatDynamics()` et des context methods existantes.

## Matrice des combinaisons

| Format \ Compétition | Cash | MTT | SNG/Spin | KO/PKO |
|---|---|---|---|---|
| **HU** | [hu-cash](hu-cash.md) | rare | [hu-spin](hu-spin.md) | – |
| **3-max** | rare | rare | [3max-spin](3max-spin.md) | – |
| **6-max** | [6max-cash](6max-cash.md) | [6max-mtt](6max-mtt.md) | – | [6max-pko](6max-pko.md) |
| **FR** | [fr-cash](fr-cash.md) | [fr-mtt](fr-mtt.md) | – | – |

## Paramètres dynamiques

- `{language}` — BCP-47 (fr, en, es)
- `{stakes}` — Low / Mid / High (injecté par `MttStakes()`, `CashStakes()`, etc.)
- `{format}` — TableFormat enum (HeadsUp, SuperShortHanded, SixMax, FullRing)
- `{gameType}` — GameType enum (Tournament, CashGame)
- `{subFormat}` — TournamentSubFormat enum (Mtt, RebuyMtt, Sng, Spin)
