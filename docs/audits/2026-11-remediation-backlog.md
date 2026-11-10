# NutsIQ — Backlog de remédiation

**Date** : 2026-11-10  
**Source** : Audit Principal Engineer — 8 phases

---

## Items différés (non implémentés)

Ces items nécessitent des évolutions plus larges que les corrections in-place autorisées.

### 1. CoachDashboard N+1 — P2

**Origine** : Phase 2  
**Fichier** : `CoachDashboardService.cs`  
**Problème** : Le chargement des étudiants du coach fait 1 requête par étudiant (N+1).  
**Prérequis** : Ajouter des méthodes batch au store (`FindManyAsync` pour `ICoachingReportStore`, `IUserAccountStore`).  
**Effort** : ~2h — ajouter les méthodes batch, adapter le service, vérifier les requêtes SQL produites.  
**Impact** : Performance dégradée visible avec 10+ étudiants.

### 2. TournamentReview N+1 — P2

**Origine** : Phase 2  
**Fichier** : `TournamentReviewService.cs`  
**Problème** : Chargement des commentaires de mains en N+1.  
**Prérequis** : `FindManyAsync` sur `ICoachingReportStore` pour charger tous les commentaires d'un tournoi en une requête.  
**Effort** : ~1h — même méthode batch que le point précédent (mutualisable).  
**Impact** : Performance dégradée sur les tournois à 50+ mains commentées.

### 3. Player stats room qualifier (HUD) — P3

**Origine** : Phase 4  
**Fichier** : `StatsStore.cs`  
**Problème** : Les stats adversaires du HUD ne distinguent pas la room d'origine.  
**Prérequis** : Décision de design sur le modèle multi-room (roadmap Spin/Expresso).  
**Effort** : ~4h — modifier le modèle de stockage, la clé de lookup, l'API de sync.  
**Impact** : Design debt acceptable tant que le HUD ne supporte qu'une room à la fois.

---

## Items corrigés — suivi des commits

### Committés

| Commit | Phase | Items |
|--------|-------|-------|
| `6fc862a` | 1-3 | P1 SQL filter Spin, P1 AI rate limiting, P1 fire-and-forget safety |
| `d30c513` | 1,5,6 | P2 CSRF antiforgery ×7, P1 parallel phase strategy, P1 bounded stats cache |
| `f8786ba` | 1-2 HUD | P1 WebSocket origin validation, P2 DateTimeOffset InvariantCulture |

### En attente de commit

| Phase | Items | Fichiers |
|-------|-------|----------|
| 5 | P3 FormatCounts.Busiest tie-breaking | `StatisticsService.cs` |
| 6 | P2 Antiforgery TournamentReview ×2 | `TournamentReviewEndpoints.cs` |
| 6 | P3 Antiforgery HUD /revoke | `HudAuthEndpoints.cs` |
| 6 | P4 Antiforgery HUD /sync | `HudEndpoints.cs` |
| 7 | P2 Tests auth/antiforgery +15 cas | `AuthenticationTests.cs` |

---

## Recommandations d'évolution (hors audit)

Observations adjacentes notées pendant l'audit, sans correction appliquée.

1. **Test antiforgery exhaustif** : Le test Theory/InlineData couvre désormais 30 endpoints mais pas la totalité des ~55 protégés. Un test d'architecture qui scanne les endpoints avec antiforgery et vérifie leur présence dans le test serait plus robuste que la maintenance manuelle.

2. **xUnit v3 / dotnet test** : `dotnet test` retourne exit code 5 (zéro tests) car xUnit v3 exécutables ne sont pas détectés par le test runner standard. Les tests fonctionnent via `dotnet run --project`. Vérifier la compatibilité CI.

3. **Coaching N+1 pattern** : Les deux N+1 différés (`CoachDashboard`, `TournamentReview`) partagent le même besoin d'un `FindManyAsync` sur `ICoachingReportStore`. Une seule PR résout les deux.
