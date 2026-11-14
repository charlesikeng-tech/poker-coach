# Scaffold a new .NET endpoint

Create the boilerplate for a new API endpoint following NutsIQ conventions.

Input: $ARGUMENTS — the resource name (e.g. "session-notes")

Generate:
1. Endpoint class in `Api/Endpoints/` — static `Map`, Minimal API, async + CancellationToken
2. Request/Response DTOs (records) in the endpoint file or `Application/Contracts/`
3. Store interface in `Application/` — `I<Name>ReadStore` and/or `I<Name>WriteStore`
4. Store implementation in `Infrastructure/` — EF Core queries with projections
5. DI registration in the appropriate `ServiceCollectionExtensions`
6. Basic test in `Api.Tests/` or `Application.Tests/`

Follow the conventions in `.claude/rules/dotnet-conventions.md` and `.claude/rules/api-contracts.md`.

Present the plan and wait for validation before writing files.
