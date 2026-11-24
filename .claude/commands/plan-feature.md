# Plan a full-stack feature

Coordinate the planning of a new feature across all layers before any code is written.

Input: $ARGUMENTS — feature description (e.g. "session notes that players can attach to tournaments")

## Steps

### 1. Understand the feature
- Clarify the user story: who, what, why.
- Identify the scope: is this a new page, an addition to an existing page, a backend-only change, or full-stack?
- Ask clarifying questions if the scope is ambiguous.

### 2. Domain analysis
- What domain concepts are needed? New entities, value objects, enums?
- How do they relate to existing domain objects (tournaments, hands, sessions, users)?
- Any poker-specific logic needed (ranges, stats, ICM)?
- Reference: `backend/src/PokerCoach.Domain/`

### 3. Data layer
- New tables? Columns on existing tables? Indexes?
- Migration name suggestion (PascalCase).
- Read/write store interfaces needed.
- Reference: `backend/src/PokerCoach.Infrastructure/`

### 4. API design
- Endpoints: method, path, request/response DTOs.
- Auth requirements (authenticated, admin, public).
- Pagination if list endpoint.
- AI credit cost if AI-powered.
- Follow conventions in `.claude/rules/api-contracts.md`.

### 5. Frontend design
- New page or addition to existing page?
- Route path, lazy loading.
- Components needed (page component, shared components, API service).
- i18n keys (both en and fr).
- Design: glass cards, design tokens, page-enter animation.
- Reference: `.claude/rules/angular-conventions.md`.

### 6. AI coaching (if applicable)
- New prompt needed? Modification of existing prompt?
- Credit cost and guard pattern usage.
- Streaming (SSE) or synchronous?
- Reference: `backend/src/PokerCoach.Application/Coaching/`

### 7. Testing plan
- Backend: unit tests for domain logic, integration tests for endpoints.
- E2E: Playwright tests for the new page/feature.
- Edge cases to cover.

### 8. Implementation order
Suggest the order of implementation tasks:
1. Domain model + migration
2. Store interfaces + implementations
3. API endpoints + tests
4. Frontend API service
5. Frontend components + page
6. i18n translations
7. E2E tests
8. Documentation update

## Output

Present the plan as a structured document with all sections above. Wait for validation before any implementation begins. Flag any risks, unknowns, or decisions needed.
