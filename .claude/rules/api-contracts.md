# API contract conventions — NutsIQ

## Endpoints

- Minimal API with endpoint classes: `static void Map(IEndpointRouteBuilder app)`.
- Base path: `/api/`. RESTful naming: `/api/tournaments`, `/api/hands/{id}`, `/api/leaks`.
- JSON (camelCase) for request/response bodies.
- Auth via cookie-based session (ASP.NET Core Identity).

## Response patterns

- Success: 200 with body, 201 for creation, 204 for delete.
- Not found: 404. Validation: 400 with problem details. Auth: 401/403.
- Pagination: `{ items, page, pageSize, totalCount, totals }`.
- Stat rates: `{ rate, made, opportunities }`.

## AI coaching endpoints

- POST triggers AI generation (costs credits).
- Guard pattern: `Reserve` → `Call` → `Settle`.
- Response includes `model` and `createdAt` for traceability.

## Frontend consumption

- Services in `*-api.ts` files per feature.
- `firstValueFrom(this.http.get<T>(...))` — returns Promise, not Observable.
- Error handling: `HttpErrorResponse` with status checks.
