# Code review

Review the current diff (or the target passed as $ARGUMENTS) for correctness, performance, security, and adherence to NutsIQ conventions.

Steps:
1. Read the rules in `.claude/rules/` relevant to the changed files.
2. Run `git diff --stat` to identify changed files.
3. For backend changes: check .NET conventions, async patterns, EF queries, test coverage.
4. For frontend changes: check Angular conventions, signals usage, i18n, accessibility, SCSS tokens.
5. For both: check API contract consistency between frontend services and backend endpoints.
6. Report findings by severity: bugs > security > performance > conventions > suggestions.
7. For each finding: file, line, description, concrete scenario, and fix suggestion.

Target: $ARGUMENTS (default: staged changes, or `HEAD~1` if nothing staged)
