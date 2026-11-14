# Create an EF Core migration

Guide through creating and verifying a database migration.

Input: $ARGUMENTS — the migration name (PascalCase, e.g. "AddSessionNotes")

Steps:
1. Check for pending model changes: review recent entity/configuration changes.
2. Create the migration:
   ```
   cd backend
   dotnet ef migrations add $ARGUMENTS -p src/PokerCoach.Infrastructure -s src/PokerCoach.Api
   ```
3. Review the generated migration file — check for:
   - Unintended table/column changes
   - Data loss (column drops, type changes)
   - Missing indexes for foreign keys or frequent query patterns
   - Correct nullable/default handling
4. Show the SQL that will be executed: `dotnet ef migrations script --idempotent -p src/PokerCoach.Infrastructure -s src/PokerCoach.Api | tail -50`
5. Run `dotnet build` to verify compilation.

Do NOT apply the migration (`dotnet ef database update`) without explicit authorization.
