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
