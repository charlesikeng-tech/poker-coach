# Generate changelog

Generate a changelog from conventional commits between two references.

Input: $ARGUMENTS — optional range (e.g. "v1.2.0..HEAD", "last-week", or empty for since last tag)

## Steps

### 1. Determine range
If $ARGUMENTS specifies a range, use it. Otherwise:
```bash
# Find the last tag
git describe --tags --abbrev=0 2>/dev/null || echo "no-tag"
```
If no tag exists, use the last 20 commits or $ARGUMENTS as a cutoff.

### 2. Extract commits
```bash
git log <range> --pretty=format:"%h %s" --no-merges
```

### 3. Categorize by conventional commit type

Group commits into user-facing categories:

- **✨ New features** (`feat`): new user-visible functionality.
- **🐛 Bug fixes** (`fix`): corrections to existing behavior.
- **⚡ Performance** (`perf`): measurable performance improvements.
- **🔒 Security** (`security`, `fix(security)`): security patches.
- **📝 Documentation** (`docs`): documentation updates (only if user-facing).
- **🏗️ Infrastructure** (`ci`, `chore`, `refactor`): group as "Internal" — mention only if significant.

### 4. Enrich entries
For each entry:
- Rewrite commit message in user-facing language (what changed from the user's perspective).
- Mention the scope: `(web)` = frontend, `(api)` = backend, `(domain)` = poker logic.
- Link to commit hash.

### 5. Format

```markdown
## [Unreleased] — YYYY-MM-DD

### ✨ New features
- Description of feature (scope) — `abc1234`

### 🐛 Bug fixes
- Description of fix (scope) — `abc1234`

### ⚡ Performance
- Description of improvement (scope) — `abc1234`

### 🏗️ Internal
- Description of change (scope) — `abc1234`
```

### 6. Stats
Add at the end:
- Total commits in range
- Breakdown by type
- Contributors (from `Co-Authored-By` lines)

## Output

Present the formatted changelog. If writing to a file, suggest appending to `CHANGELOG.md` but do NOT write without explicit authorization.
