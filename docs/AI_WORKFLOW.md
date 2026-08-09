# AI Workflow

This workflow lets an approved roadmap package be executed with a short instruction
while keeping scope, decisions and repository history under human control.

## Sources of truth

Read in this order:

1. `CLAUDE.md` for standing engineering and safety rules.
2. `docs/PROJECT_STATUS.md` for current reality.
3. `docs/ROADMAP.md` for package sequence, gates, release boundary and branch group.
4. `docs/ACTIVE_TASK.md` for the single next task.
5. Relevant accepted ADRs and only the implementation files directly required by the
   active package.

Do not create a parallel work log, package roadmap or markdown file per task. Git and
ADRs hold history; status, roadmap and active task are edited in place.

## Short-form package approval

After the human has approved a package and its unresolved decision gates, an
instruction such as **“Execute PKG-03 as approved”** authorizes routine implementation,
tests and documentation updates inside that package's recorded scope. It does not
authorize any prohibited action below.

Before implementation, the agent must:

- confirm the current branch matches the package branch group and preserve unrelated
  worktree changes;
- restate the package outcome, exclusions, dependencies, approved gates, checkpoint
  boundaries and required tests in a short plan;
- verify dependencies are genuinely complete rather than trusting stale prose;
- stop if the package's human-review condition is already present.

Within an approved package the agent may autonomously perform routine internal tasks:
inspect direct dependencies, implement the agreed backend/frontend/database slice,
add focused tests, run non-destructive verification, fix in-scope failures, and update
the four standing planning documents at the package boundary. It does not need new
approval between mechanical substeps or checkpoint boundaries when behavior remains
inside the approved contract.

## Decision gates and stops

- Architecture, lifecycle, financial integrity, inventory integrity, security,
  migration strategy and production-operation gates require explicit human approval.
- Record a changed invariant or module boundary in an ADR before dependent code or
  migration generation.
- Routine implementation may proceed autonomously only after every gate named by the
  package is settled.
- Stop and report if evidence contradicts the approved design, a new major product
  requirement appears, cross-module atomicity cannot be guaranteed, a destructive
  operation seems necessary, or a human-review stop condition is reached.
- Never turn an unresolved decision into an implementation default merely to keep
  moving.

## Absolute prohibitions without separate explicit approval

Package approval never authorizes:

- commit, push, merge, tag, release or branch deletion;
- destructive data operations, production/customer data access or irreversible reset;
- production deployment or changing live infrastructure;
- editing, squashing or replacing an applied migration;
- silently changing or bypassing an ADR decision;
- adding or materially upgrading a major dependency;
- expanding product scope beyond package inclusions or absorbing an exclusion;
- weakening, skipping or hiding tests, constraints, authorization or audit behavior.

When a package calls for checkpoint commits, leave a clean, commit-ready checkpoint and
report the proposed commit boundary. Do not create the commit unless separately asked.

## Implementation and testing cadence

- Work in natural vertical slices; do not split merely to reduce context or tokens.
- Keep Domain/Application/Infrastructure/API and module ownership boundaries intact.
- Run focused tests while working. At a package boundary run the complete affected
  backend build/tests, frontend lint/build/tests, real PostgreSQL integration tests,
  required Playwright journeys and `git diff --check`.
- Review every new migration and model snapshot for unrelated operations, unsafe
  defaults, precision, constraints, indexes, foreign keys and downgrade behavior.
- Never use EF InMemory for database rules and never substitute mocked concurrency for
  required PostgreSQL tests.

## Package handoff

At completion:

1. Prove all acceptance criteria and required tests, including failure/rollback paths.
2. Update `docs/PROJECT_STATUS.md` to current facts.
3. Update the package status in `docs/ROADMAP.md` without deleting its decisions.
4. Replace `docs/ACTIVE_TASK.md` with exactly one next package.
5. Leave only intentional, package-scoped changes and report checkpoint commit groups.
6. Report what passed, what remains, decision outcomes and any residual risk; then stop.

## Model and reasoning routing

- **Strongest available reasoning:** package design, critical review, ADR decisions,
  Finance/Inventory ledgers, decimal/valuation rules, concurrency and lock ordering,
  security/permissions/audit, migrations with production data implications, and
  deployment/backup/rollback architecture.
- **High-reasoning Codex-class implementation:** settled domain/application/database
  work, cross-module orchestration, migrations, PostgreSQL integration tests and hard
  debugging.
- **Balanced/economical implementation:** settled CRUD/UI, Turkish copy, component
  tests, documentation cleanup and mechanical changes with focused verification.
- Escalate to the strongest reasoning level whenever routine work exposes an unstated
  invariant, financial/stock mismatch, security ambiguity or migration risk. Model
  routing never relaxes review gates or safety rules.
