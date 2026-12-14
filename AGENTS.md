# TSS2 project knowledge graph

For architecture, relationships, and training requirement questions, use the checked
project graph entry point first, then verify relevant source files before editing.
The graph is evidence for navigation, not proof that a requirement is implemented.

Every graph lookup MUST go through the freshness gate, including path/explain lookups:

```powershell
& .\Tools\Query-ProjectGraph.ps1 query 'your question' --budget 2000
```

Do not bypass the gate with direct Graphify query commands or direct graph traversal.
The gate hashes source content, refreshes code-only changes locally, and blocks stale
semantic queries with exit code 2. On that result, read
`graphify-out/PENDING_SEMANTIC_REFRESH.json` and perform the listed document/JSON and
affected implementation-bridge refresh using the installed Graphify skill. This is
already authorized project maintenance: continue without asking permission. Preserve
unchanged semantic data and handle removed/excluded files. After the refresh, run
`& .\Tools\Query-ProjectGraph.ps1 complete-refresh`, then retry the original query.
Never call complete-refresh merely to silence the gate; it attests that the listed
semantic work was actually completed. If extraction fails, explain the blocker and
use current source files directly; do not present the stale graph as fresh evidence.

Use `check` for a freshness check without a query. Disambiguate duplicate labels using
Graphify's full node IDs or path-qualified symbols. Scope follows `.gitignore` and
`.graphifyignore`; generated output and artwork remain excluded.

Use the installed Graphify skill for graph rebuilds and semantic updates. Include code
and project documentation; honor `.graphifyignore`. Native PDF and Office extraction
dependencies are installed in the Graphify tool environment. Word documents convert
to Markdown in `graphify-out/converted/`; `graphify-out/documents.json` maps graph
sources and readable transcripts to their original files. Use the native readers
for refreshes and check freshness against the original documents.
Do not replace semantic document nodes with a code-only rebuild. Verify source hashes
and refresh changed documents before relying on their graph entries.

Unity scene/prefab serialized references and runtime behavior are not fully covered by
the code graph. Verify those directly when relevant. Inferred requirement-to-code
links are navigation aids, not evaluation or compliance results.

<!-- CURRENT_HANDOFF_START -->
## Current Handoff

**Completed this conversation.** Traced the correction panel dismissal and gameplay lock,
including the End Scenario → Cancel recovery path. Saved the investigation and fix plan in
[TSS2 correction panel movement lock](Docs/TSS2_Correction_Panel_Movement_Lock_Handoff.md).

**Current state.** The active panel can hold the movement lock. The trigger for the intermittent
stall remains open. Unity became unresponsive during the first Play Mode attempt.

**Next steps.** Capture the stalled panel and controller state in the affected build, then apply
the matching fix and run the focused Play Mode and delivery-build checks in the plan.

**How to resume.** Open the linked handoff and start with the Rename and Close reproduction.
<!-- CURRENT_HANDOFF_END -->
