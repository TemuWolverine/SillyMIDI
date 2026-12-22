---
name: gitgud
description: >-
  Audits the current repository (including all git submodules) for opportunities
  to improve efficiency, resilience, maintainability, dead/unused code, UI-thread
  responsiveness, and error handling. Produces a prioritized, actionable plan
  without modifying any code. Use whenever the user invokes "GitGud" or asks for
  a read-only codebase improvement audit and plan.
---

# GitGud — Read-Only Repository Improvement Audit

Perform a thorough, evidence-backed audit of the entire repository **including all git submodules**, then deliver a prioritized improvement plan.

## Strict Rule: Plan Only

- **Do NOT modify, create, delete, or format any source/config/project files.**
- **Do NOT run commands that mutate git state** (no commits, checkouts, resets, or cleanups).
- Only inspect files and run read-only checks (e.g., searching, reading, `git submodule status`, `dotnet build --no-restore` / lint checks if helpful and non-destructive).

## Audit Workflow

1. **Map the Repository & Submodules**
   - Identify top-level projects, build configuration, test suites, and all submodules (check `.gitmodules` / `git submodule status`).
   - Treat submodule code as first-class audit scope, clearly tagging findings that live in a submodule so the user knows which repo each change belongs to.

2. **Inspect High-Value Improvement Areas**
   Look specifically for concrete, verified issues (cite exact file paths and line numbers):
   - **UI Thread & Responsiveness**: Blocking calls on the UI thread (`.Result`, `.Wait()`, synchronous I/O, heavy parsing/image decoding, large collection updates firing per-item notifications instead of batched replacements, missing virtualization).
   - **Efficiency & Allocations**: Redundant network/disk requests, missing caching or coalescing, unnecessary LINQ/collection allocations in hot paths, unthrottled/undebounced event or scroll handlers, oversized image decoding, `async void` where `Task` should be awaited.
   - **Resilience & Correctness**: Unhandled exceptions or overly broad silent `catch` blocks, missing cancellation propagation, race conditions / stale async results overwriting newer state, unguarded null/bounds access, missing disposal/event unsubscription (memory leaks), lock-holding during event invocation or I/O.
   - **Unused / Dead Code & Tech Debt**: Unreferenced classes, methods, fields, views, styles, or NuGet packages; duplicate helpers; obsolete APIs and compiler/framework warnings.
   - **Testing & Safety Gaps**: Critical paths or recent bug-prone logic lacking unit tests, flaky tests (e.g., temp-file locks, timing races).
   - **Architecture & Maintainability**: Overly large classes/methods doing too much, leaky boundaries between layers, inconsistent patterns across similar views/services.

3. **Verify Every Finding**
   - Confirm each finding by reading the actual surrounding code before including it.
   - Do not invent issues or report speculative nitpicks. Prefer fewer, high-impact, verified findings over a long list of fluff.

4. **Produce a Prioritized Plan**
   Output a structured plan organized by priority tier:
   - **High Priority** (correctness, crashes, UI locks/freezes, leaks, major perf wins)
   - **Medium Priority** (resilience, efficiency, notable dead code, compiler/warning cleanup)
   - **Low Priority / Nice-to-Have** (minor duplication, readability, small cleanups)

   For each item include:
   - **Location**: `[file](file:///absolute/path#L10-L20)` (and note submodule name if applicable)
   - **Issue**: Concise description of what is wrong and its impact
   - **Proposed Fix**: Specific, minimal approach to fix it
   - **Verification**: How to confirm the fix works (test, build check, or manual repro)

   End with a suggested execution order (quick wins vs. larger refactors) and ask the user which items they'd like implemented.
