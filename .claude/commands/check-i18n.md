# Check i18n translations

Audit translation files for missing keys, orphans, and French typography issues.

Input: $ARGUMENTS — optional scope (e.g. "pages.tournaments", "shared", or empty for full audit)

## Steps

### 1. Load translation files
```bash
cat web/src/assets/i18n/en.json | python3 -c "import json,sys; d=json.load(sys.stdin); print(len([k for k in _flatten(d)]))" 2>/dev/null
```
Parse both `en.json` and `fr.json` and flatten to dot-notation keys.

### 2. Missing keys
Compare the two key sets:
- Keys in `en.json` but not in `fr.json` → **Missing FR translation**.
- Keys in `fr.json` but not in `en.json` → **Missing EN translation**.
If $ARGUMENTS specifies a prefix, filter to that scope.

### 3. Empty values
Find keys with empty string `""` values in either file.

### 4. Orphan key detection
Search for each key's usage in templates and TypeScript:
```bash
# Sample search for a key reference
grep -rn "keyName\|'keyName'" web/src/app/ --include="*.html" --include="*.ts"
```
Note: dynamic key construction (e.g. `t('pages.' + feature + '.title')`) makes some keys appear orphaned. Flag these as NEEDS_VALIDATION.

### 5. Hardcoded strings
Scan templates for visible text outside Transloco:
```bash
# Find text nodes in templates that aren't inside transloco directives
grep -rn ">[A-Z][a-z]" web/src/app/ --include="*.html" | grep -v "transloco\|data-testid\|class=\|id=\|ngIf\|ngFor\|aria-"
```
Manual review needed — not all matches are real issues.

### 6. French typography
Check `fr.json` values for:
- Missing NBSP before `:` `;` `!` `?`
- Missing NBSP inside guillemets `« »`
- Straight quotes `"` where guillemets expected (in user-visible sentences)

### 7. Interpolation consistency
For keys present in both files, compare interpolation parameters:
- `{{count}}` in EN must also appear in FR and vice versa.
- Mismatched parameters cause runtime errors.

## Output

```
📊 Translation summary
  EN keys: N | FR keys: N

❌ Missing translations (N)
  - pages.xxx.title (missing in FR)
  - pages.yyy.subtitle (missing in EN)

⚠️ Empty values (N)
  - pages.xxx.empty: "" (in FR)

🔤 French typography issues (N)
  - "Crédits restants: {{count}}" → needs NBSP before ":"

🔗 Interpolation mismatches (N)
  - pages.xxx.count: EN has {{count}}, FR has {{nombre}}

🗑️ Potential orphans (N) — verify manually
  - shared.old-component.label

✅ All good / Summary of issues found
```
