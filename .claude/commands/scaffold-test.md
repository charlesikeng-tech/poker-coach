# Scaffold tests for a file

Generate a test skeleton for a given source file, following NutsIQ conventions.

Input: $ARGUMENTS — the source file path (e.g. "backend/src/PokerCoach.Domain/Poker/Leaks/LeakDetector.cs" or "web/src/app/features/tournaments/tournaments-page.ts")

## Steps

### 1. Detect file type and test framework

| Source pattern | Test type | Framework | Test location |
|---|---|---|---|
| `backend/src/PokerCoach.Domain/**` | Unit test | xUnit | `backend/tests/PokerCoach.Domain.Tests/` (or nearest test project) |
| `backend/src/PokerCoach.Application/**` | Unit/integration | xUnit | `backend/tests/PokerCoach.Application.Tests/` |
| `backend/src/PokerCoach.Api/**` | Integration test | xUnit + WebApplicationFactory | `backend/tests/PokerCoach.Api.Tests/` |
| `backend/src/PokerCoach.Infrastructure/**` | Integration test | xUnit | `backend/tests/PokerCoach.IntegrationTests/` |
| `backend/src/PokerCoach.HandHistories/**` | Unit + golden file | xUnit | `backend/tests/PokerCoach.HandHistories.Tests/` |
| `web/src/app/features/**` | E2E test | Playwright | `web/e2e/` |
| `web/src/app/shared/**` | E2E test | Playwright | `web/e2e/` |

### 2. Read the source file
Understand the public API: methods, constructors, dependencies, edge cases.

### 3. Generate test skeleton

**xUnit (backend)**:
```csharp
public class <ClassName>Tests
{
    [Fact]
    public void <Method>_<Scenario>_<Expected>()
    {
        // Arrange

        // Act

        // Assert
    }

    [Theory]
    [InlineData(...)]
    public void <Method>_<Scenario>_<Expected>(...)
    {
        // Arrange / Act / Assert
    }
}
```

**Playwright (frontend)**:
```typescript
import { test, expect } from './fixtures';

test.describe('<FeatureName>', () => {
  test('should <behavior>', async ({ page, stubApiCalls, mockAuthenticated }) => {
    await stubApiCalls(page);
    await mockAuthenticated(page);

    // Mock specific API responses
    await page.route('**/api/...', route =>
      route.fulfill({ json: { ... } })
    );

    await page.goto('/feature-path');

    // Assert
    await expect(page.getByTestId('...')).toBeVisible();
  });
});
```

### 4. Identify test cases
For each public method/behavior, suggest:
- **Happy path**: normal input → expected output.
- **Edge cases**: empty input, null, boundary values, single item, max items.
- **Error cases**: invalid input, missing data, unauthorized access.
- **Poker-specific**: if the class handles poker logic, suggest domain-relevant edge cases (all-in, side pots, heads-up blinds, etc.).

### 5. Check existing tests
```bash
find backend/tests -name "*<ClassName>*" -type f
grep -rn "<ClassName>" backend/tests/ --include="*.cs" -l
```
Avoid duplicating existing test coverage.

## Output

Present: the test file with skeleton, the suggested test cases (implemented or as TODOs), and any dependencies needed (mocks, test doubles, fixtures). Wait for validation before writing the file.
