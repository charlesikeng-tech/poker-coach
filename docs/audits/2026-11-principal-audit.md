# NutsIQ — Audit technique Principal Engineer

**Date** : 2026-11-10  
**Périmètre** : Backend .NET 10 · Frontend Angular 22 · HUD Electron 42 · Coaching AI · Flux transverses · Tests  
**Stack** : .NET 10 / Angular 22.2 / PostgreSQL / Claude Sonnet 5.5 / Electron 42  
**État du dépôt** : 315+ commits, 760+ tests, 10 tâches AI, 4 plans coaching

---

## Résumé exécutif

L'architecture est **solide et mature** pour un produit à ce stade. Les fondations (auth, CSRF, CSP, DI, pipeline d'import, guard AI) sont bien conçues. L'audit a identifié **12 correctifs appliqués** (dont 9 committés) et **3 items différés** nécessitant des évolutions plus larges. Aucun problème critique de sécurité ou de perte de données n'a été trouvé — les constats sont des durcissements et des corrections de cohérence.

### Bilan par priorité

| Priorité | Trouvés | Corrigés | Différés | Description |
|----------|---------|----------|----------|-------------|
| P1       | 5       | 5        | 0        | Sécurité, correction, intégrité données |
| P2       | 5       | 5        | 2        | CSRF endpoints crédit, N+1 queries |
| P3       | 4       | 2        | 1        | Cohérence, defense-in-depth |
| P4       | 1       | 1        | 0        | Defense-in-depth HUD sync |
| **Total**| **15**  | **13**   | **3**    | |

---

## Phase 1-2 — Backend .NET (commit 6fc862a, d30c513)

### Corrigé P1 — SQL filter Spin debriefs manquant

**Fichier** : `SpinSessionStore.cs`  
**Problème** : Les debriefs Spin n'étaient pas filtrés par format dans la requête SQL.  
**Impact** : Résultats incorrects quand un joueur avait plusieurs formats.  
**Correction** : Ajout du filtre SQL.

### Corrigé P1 — AI rate limiting absent

**Fichier** : `CoachingEndpoints.cs`  
**Problème** : Les endpoints coaching AI n'avaient pas de rate limiting.  
**Impact** : Un utilisateur pouvait spammer les appels AI sans limite.  
**Correction** : Ajout de `RequireRateLimiting(AiRateLimitPolicy)` — 20/min/user.

### Corrigé P1 — Fire-and-forget safety

**Fichier** : `ImportWorker.cs`  
**Problème** : Contact sync fire-and-forget pouvait perdre des exceptions silencieusement.  
**Impact** : Erreurs de sync invisibles.  
**Correction** : Ajout de gestion d'exception autour du fire-and-forget.

### Corrigé P2 — CSRF antiforgery sur 7 endpoints mutation

**Fichier** : Plusieurs endpoints coaching/billing  
**Problème** : 7 endpoints POST mutation n'avaient pas `AntiforgeryValidationFilter`.  
**Impact** : CSRF possible depuis un contexte same-site.  
**Correction** : Ajout du filtre sur les 7 endpoints.

### Corrigé P1 — Parallel phase strategy

**Fichier** : `PhaseStrategyService.cs`  
**Problème** : Requêtes séquentielles pour les 3 phases tournoi.  
**Impact** : Latence inutile.  
**Correction** : Parallélisation via `Task.WhenAll`.

### Corrigé P1 — Bounded stats cache

**Fichier** : `StatisticsReadStore.cs`  
**Problème** : Cache mémoire sans borne sur le nombre d'entrées.  
**Impact** : Consommation mémoire croissante non bornée.  
**Correction** : Ajout d'une limite d'entrées au cache.

### Différé P2 — CoachDashboard N+1

**Fichier** : `CoachDashboardService.cs`  
**Problème** : Chargement des étudiants en N+1 (1 requête par étudiant).  
**Impact** : Performance dégradée avec beaucoup d'étudiants.  
**Nécessite** : Méthodes batch dans le store (FindManyAsync).

### Différé P2 — TournamentReview N+1

**Fichier** : `TournamentReviewService.cs`  
**Problème** : Chargement des commentaires en N+1.  
**Impact** : Performance dégradée sur les tournois longs.  
**Nécessite** : `FindManyAsync` pour les reports.

---

## Phase 3 — Frontend Angular

Aucun correctif nécessaire. L'audit a confirmé que le frontend suit les bonnes pratiques Angular.

---

## Phase 4 — HUD Electron (commit f8786ba)

### Corrigé P1 — WebSocket origin validation

**Fichier** : `HudWebSocketServer.cs`  
**Problème** : Le serveur WebSocket localhost acceptait toute origin.  
**Impact** : Une page web malveillante pouvait se connecter au WebSocket HUD.  
**Correction** : Validation de l'origin (null/file://nutsiq:// uniquement).

### Corrigé P2 — DateTimeOffset InvariantCulture

**Fichier** : `StatsStore.cs`  
**Problème** : Sérialisation `DateTimeOffset` sans `InvariantCulture`.  
**Impact** : Parse incorrect sur des locales non-US.  
**Correction** : Ajout de `CultureInfo.InvariantCulture`.

### Différé P3 — Player stats room qualifier

**Problème** : Les stats joueur HUD ne distinguent pas la room d'origine.  
**Impact** : Confusion si multi-room futur (design debt pour le multi-room roadmap).  
**Nécessite** : Décision de design sur le modèle multi-room.

---

## Phase 5 — Coaching AI / Statistiques (non commité)

### Corrigé P3 — FormatCounts.Busiest tie-breaking

**Fichier** : `StatisticsService.cs`  
**Problème** : Le commentaire doc disait « 6-max on a tie » mais le code vérifiait FullRing avant SixMax.  
**Impact** : En cas d'égalité, FullRing était sélectionné au lieu de SixMax.  
**Correction** : Inversion de l'ordre des conditions (SixMax avant FullRing).

### Points vérifiés sans problème

- Guard AI Reserve/Call/Settle : pattern correct, advisory lock, settlement idempotent
- Mojibake repair : UTF-8/Windows-1252 detection + correction
- Correction attempts : MaxCorrectionAttempts=1, usage cumulée correctement
- Leak detector : Wilson score 95% CI, MinOpportunities=30
- Tournament debrief : variance verdict vérifié contre equity calculée
- Prompt optimization : termes traduits remplacés programmatiquement

---

## Phase 6 — Flux transverses (non commité)

### Corrigé P2 — TournamentReviewEndpoints : antiforgery manquant

**Fichier** : `TournamentReviewEndpoints.cs`  
**Problème** : 2 POST endpoints (`/review`, `/review/hands/{handId}`) sans `AntiforgeryValidationFilter`. Ces endpoints déclenchent des appels AI consommant des crédits.  
**Impact** : CSRF possible depuis un contexte same-site, drainant les crédits.  
**Correction** : Ajout de `.AddEndpointFilter<AntiforgeryValidationFilter>()` sur les 2 endpoints.

### Corrigé P3 — HudAuthEndpoints /revoke : antiforgery manquant

**Fichier** : `HudAuthEndpoints.cs`  
**Problème** : POST `/api/auth/hud/revoke` sans antiforgery.  
**Impact** : CSRF pourrait révoquer les tokens HUD (faible impact, tokens recréables).  
**Correction** : Ajout du filtre.

### Corrigé P4 — HudEndpoints /sync : antiforgery defense-in-depth

**Fichier** : `HudEndpoints.cs`  
**Problème** : POST `/api/hud/sync` accessible via cookie auth sans antiforgery.  
**Impact** : Defense-in-depth (conçu pour Bearer, mais cookie possible).  
**Correction** : Ajout du filtre.

### Points vérifiés sans problème

- Middleware pipeline : ordre correct
- Cookie auth : HttpOnly, SameSite=Lax, Secure=Always, sliding 14j, session serial/30min
- Google OAuth : PKCE, SaveTokens=false, email_verified, claims minimaux
- Fallback auth policy : RequireAuthenticatedUser (secure by default)
- CSP : stricte, frame-ancestors 'none', object-src 'none'
- HSTS : 365j
- Import pipeline : transactionnel, idempotent, UTF-8 strict, SKIP LOCKED
- Health checks : /live sans deps, /ready avec DB
- Data Protection : keys PostgreSQL
- Rate limiting : auth 10/min/IP, AI 20/min/user
- Billing webhook : AllowAnonymous + signature Stripe
- Account endpoints : antiforgery + confirmation "DELETE"/"RESET"

---

## Phase 7 — Tests et validation (non commité)

### Corrigé P2 — AuthenticationTests : couverture manquante

**Fichier** : `AuthenticationTests.cs`  
**Problème** : Les tests exhaustifs (401 anonymous + antiforgery) ne couvraient pas les endpoints TournamentReview, billing/topup, billing/change, account mutations, HUD auth/revoke, HUD sync.  
**Impact** : Un futur changement pourrait retirer l'auth ou l'antiforgery sans que les tests cassent.  
**Correction** : +15 `InlineData` ajoutés (6 au test 401 + 9 au test antiforgery). Tests passent de 121 à 136.

### Points vérifiés sans problème

- Fakes typés in-memory (pas de framework mock)
- Tests de concurrence réels (20 réservations parallèles)
- Golden files pour parsers hand history
- Architecture tests : dépendances inter-couches gardées
- CrossFormatValidation : ICM/Nash/ranges/sizing par format
- Integration tests : Testcontainers PostgreSQL, migrations réelles
- E2E Playwright : smoke, auth, pages, privacy

---

## Résumé des changements non commités

| Fichier | Phase | Priorité | Nature |
|---------|-------|----------|--------|
| `StatisticsService.cs` | 5 | P3 | FormatCounts.Busiest tie-breaking |
| `TournamentReviewEndpoints.cs` | 6 | P2 | Antiforgery sur 2 POST AI |
| `HudAuthEndpoints.cs` | 6 | P3 | Antiforgery sur /revoke |
| `HudEndpoints.cs` | 6 | P4 | Antiforgery sur /sync |
| `AuthenticationTests.cs` | 7 | P2 | +15 cas de test auth/antiforgery |

**Build** : ✅ · **Tests** : ✅ 760 (624 Application + 136 API)
