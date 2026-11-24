# Check API contracts

Verify frontend/backend API contract consistency for changed files.

Input: $ARGUMENTS — optional scope (e.g. "tournaments", "coaching", or empty for all changed files)

## Steps

### 1. Identify scope
If $ARGUMENTS is provided, focus on that feature area. Otherwise, detect from recent changes:
```bash
git diff --name-only HEAD~5 | grep -E '\-api\.ts|Endpoints/' | head -20
```

### 2. Inventory backend endpoints
Scan for endpoint registrations in the scope:
```bash
grep -rn "MapGet\|MapPost\|MapPut\|MapDelete" backend/src/PokerCoach.Api/Endpoints/ --include="*.cs"
```
Extract: HTTP method, route template, request type, response type.

### 3. Inventory frontend services
Scan for HTTP calls in the scope:
```bash
grep -rn "this\.http\.\(get\|post\|put\|delete\)" web/src/app/ --include="*.ts"
```
Extract: HTTP method, URL, request type, response type.

### 4. Cross-reference
For each frontend call, find the matching backend endpoint:
- URL paths must match (accounting for path parameters).
- HTTP methods must match.
- Request/response types must be compatible.

### 5. Type comparison
For matched pairs, compare the TypeScript interface with the C# DTO:
- Property names (camelCase ↔ PascalCase with JSON serialization).
- Property types (number ↔ int/long/decimal, string ↔ string, boolean ↔ bool).
- Nullability (optional `?` in TS ↔ nullable in C#).
- Array types (`T[]` ↔ `List<T>`).
- Nested objects: recurse.

### 6. Report

| Status | Frontend call | Backend endpoint | Issue |
|--------|--------------|-----------------|-------|
| ✅ | `GET /api/tournaments` | `MapGet("/api/tournaments")` | Match |
| ⚠️ | `POST /api/coaching/debrief` | `MapPost("/api/coaching/debrief")` | Response missing `model` field in TS |
| ❌ | `GET /api/sessions/{id}/notes` | — | No backend endpoint found |

## Output

Present: matched pairs, mismatches with details, unmatched calls on either side, and recommended fixes.
