# AI Workflow

How AI-assisted sessions on this repository stay token-efficient and coherent
across sessions, without turning documentation into a growing work log.

## Session shape

- **One main task per session.** Work the item in `docs/ACTIVE_TASK.md`, or an
  explicitly scoped follow-up the user requests in-session. Don't pull in
  unrelated roadmap items "while you're in there" — record them as a new
  `docs/ROADMAP.md` task instead.
- **Read first, in order:** `CLAUDE.md`, `docs/PROJECT_STATUS.md`,
  `docs/ACTIVE_TASK.md`. These three are the standing context for any task; don't
  re-derive them by scanning the repo.
- **Inspect only what's listed.** `docs/ACTIVE_TASK.md` names the relevant files.
  Read beyond that list only when a direct dependency is discovered while working
  (a caller, a shared type, a test that exercises the change) — not for general
  context.
- **Plan before implementing.** A short, explicit plan, scoped to the active
  task, before writing code.

## Testing during work

- Run focused tests scoped to the files you changed while implementing.
- Run full suites — backend build + test, frontend lint + build + test + e2e —
  only at a package or PR boundary, not after every edit.
- Never weaken, skip or hide a failing test to make a run green.

## Reporting

- Final reports are concise: what changed, what was run, what passed/failed, what
  remains. Don't paste long logs — include only the relevant error or failure
  output.
- When `git diff --stat` conveys enough (a docs pass, a mechanical rename), don't
  also enumerate every changed file line by line.
- Don't narrate the task back before doing it; report results, not intentions.

## History lives in Git and ADRs

- No separate work-log file, and no new markdown file per completed task.
  Completed work is described by its commit(s) and, for anything that changes a
  data model, an invariant, or a module boundary, an ADR in `docs/decisions/`.
- `docs/PROJECT_STATUS.md` and `docs/ROADMAP.md` are snapshots: edit them in
  place. Don't append dated log entries.

## Clean handoff at task completion

Before ending a session that completed or advanced a task:

1. Update `docs/ACTIVE_TASK.md` to the *next* task, not the one just finished.
2. Update `docs/PROJECT_STATUS.md` to current reality (modules, risks, stage).
3. Mark the finished item's status in `docs/ROADMAP.md` in place — don't delete or
   duplicate it.
4. Leave the repository at a clean, commit-ready checkpoint: no stray debug code,
   no half-applied edits. Don't commit or push unless the user explicitly asked
   for it in that session.
5. Deliver the concise report above, then stop — don't start the next task
   automatically.

## Model routing

Match the model to what the task actually demands; the strongest model is not the
default choice for every step.

- **Strongest reasoning models:** architecture decisions, financial-integrity
  design (anything touching the ledger, balances, or the Draft → Posted → Reversed
  lifecycle), concurrency, security, and critical review of any of the above.
- **Codex-class models:** backend implementation once the design is settled,
  database migrations, and focused debugging of a known failure.
- **Cursor / economical models:** frontend migration work, routine CRUD screens,
  translation and copy, documentation edits, and targeted test-writing for
  already-designed behavior.

Avoid spending the strongest model's budget on mechanical work (renames,
boilerplate CRUD, formatting) — reserve it for the decisions that are expensive to
get wrong.
