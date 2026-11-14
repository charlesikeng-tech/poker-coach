# .NET conventions — NutsIQ backend

## Architecture

- **Domain** (`PokerCoach.Domain`): pure C#, no framework deps. Cards, ranges, ICM, leaks, evaluation.
- **Application** (`PokerCoach.Application`): use cases, coaching AI services, read/write stores (interfaces).
- **Infrastructure** (`PokerCoach.Infrastructure`): EF Core DbContext, Anthropic client, email, blob storage.
- **Api** (`PokerCoach.Api`): Minimal API endpoints, DI registration, middleware, auth.

## Patterns

- Endpoints: one class per endpoint group, static `Map(IEndpointRouteBuilder)` method.
- Stores: `I*ReadStore` / `I*WriteStore` in Application, implementations in Infrastructure.
- AI coaching: `Reserve` credits → `Call` Claude API → `Settle` actual usage. See `AiUsageGuard`.
- All async I/O propagates `CancellationToken`.
- Nullable reference types enabled, `TreatWarningsAsErrors`.

## Testing

- xUnit with `[Fact]` / `[Theory]`, Arrange-Act-Assert.
- Integration tests use `WebApplicationFactory` with in-memory or test PostgreSQL.
- Architecture tests enforce layer boundaries (Domain has no infra deps, etc.).

## EF Core

- Migrations in `Infrastructure/Migrations/`. Create with `dotnet ef migrations add <Name> -p src/PokerCoach.Infrastructure -s src/PokerCoach.Api`.
- Always review generated migration SQL before applying.
- Use projections for read queries; track entities only for writes.

## Formatting

- `dotnet format --verify-no-changes` must pass before every commit.
- `EnforceCodeStyleInBuild` and `AnalysisLevel=latest` are enabled.
