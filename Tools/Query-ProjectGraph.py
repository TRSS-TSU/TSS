"""Project graph entry point: verify content before allowing a query."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / 'graphify-out'
PENDING = OUT / 'PENDING_SEMANTIC_REFRESH.json'
COMMANDS = {'query', 'path', 'explain', 'affected', 'god-nodes', 'cycles', 'section'}


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def relative(path):
    p = Path(path)
    return (p if p.is_absolute() else ROOT / p).resolve().relative_to(ROOT).as_posix()


def digest(path):
    return hashlib.md5(path.read_bytes()).hexdigest()


def inspect():
    from graphify.detect import detect, docx_to_markdown, xlsx_to_markdown

    graph = load(OUT / 'graph.json')
    manifest = load(OUT / 'manifest.json')
    if not manifest or not graph.get('nodes'):
        raise ValueError('Missing graph baseline; run a combined Graphify rebuild.')
    # Reconvert known Office originals even if a file copy preserved its timestamp.
    mapping = OUT / 'documents.json'
    for doc in load(mapping) if mapping.exists() else []:
        original = Path(doc.get('original', doc['source']))
        sidecar = Path(doc['source'])
        if original.suffix.lower() not in {'.docx', '.xlsx'} or not original.exists():
            continue
        sidecar.resolve().relative_to((OUT / 'converted').resolve())
        convert = docx_to_markdown if original.suffix.lower() == '.docx' else xlsx_to_markdown
        text = convert(original)
        if not text.strip():
            raise ValueError(f'Office extraction failed: {original}')
        expected = f'<!-- converted from {original.name} -->\n\n{text}'
        if not sidecar.exists() or sidecar.read_text(encoding='utf-8') != expected:
            sidecar.write_text(expected, encoding='utf-8')
    corpus = detect(ROOT)
    if corpus.get('skipped_sensitive') or corpus.get('walk_errors'):
        raise ValueError('Incomplete scan: ' + str(corpus.get('skipped_sensitive') or corpus['walk_errors']))
    changed_code, semantic = [], []
    current, stale_bridge_code = set(), set()
    for category, files in corpus['files'].items():
        for name in files:
            p = Path(name)
            key = relative(p)
            current.add(key)
            code = category == 'code' and p.suffix.lower() != '.json'
            row = manifest.get(key, manifest.get(str(p), {}))
            expected = row.get('ast_hash' if code else 'semantic_hash') if isinstance(row, dict) else None
            actual = digest(p)
            if code and actual != (row.get('semantic_hash') if isinstance(row, dict) else None):
                stale_bridge_code.add(key)
            if actual != expected:
                (changed_code if code else semantic).append(key)
    sources = {relative(n['source_file']) for n in graph['nodes'] if n.get('source_file')}
    removed = sorted(sources - current)
    code_nodes = {n['id'] for n in graph['nodes'] if n.get('source_file') and relative(n['source_file']) in stale_bridge_code}
    affected = sorted({relative(e['source_file']) for e in graph.get('links', [])
                       if e.get('_origin') == 'semantic' and e.get('source_file')
                       and (e['source'] in code_nodes or e['target'] in code_nodes)})
    return {'code': sorted(changed_code), 'semantic': sorted(semantic),
            'removed_or_excluded': removed, 'affected_semantic_sources': affected}


def run_graphify(arguments):
    return subprocess.run([sys.executable, '-m', 'graphify', *arguments], cwd=ROOT).returncode


def ensure_fresh(complete=False):
    state = {key: list(value) for key, value in inspect().items()}
    pending = load(PENDING) if PENDING.exists() else {}
    for field in ('semantic', 'removed_or_excluded', 'affected_semantic_sources'):
        state[field] = sorted(set(state[field]) | set(pending.get(field, [])))
    if complete:
        # The host agent calls this only AFTER the combined/semantic refresh.
        verified = inspect()
        if any(verified.values()):
            raise ValueError('Refresh incomplete: ' + json.dumps(verified))
        PENDING.unlink(missing_ok=True)
        print('Graph refresh verified; pending semantic work cleared.', flush=True)
        return True
    if state['semantic'] or state['removed_or_excluded'] or state['affected_semantic_sources']:
        PENDING.parent.mkdir(exist_ok=True)
        PENDING.write_text(json.dumps(state, indent=2), encoding='utf-8')
        print('QUERY PAUSED: semantic refresh required. Read graphify-out/PENDING_SEMANTIC_REFRESH.json; '
              'refresh the listed sources and affected bridges with the host agent, then run complete-refresh.',
              file=sys.stderr, flush=True)
        print(json.dumps(state, indent=2), file=sys.stderr, flush=True)
        return False
    if state['code']:
        print(f'Refreshing {len(state["code"])} changed code file(s)...', flush=True)
        if run_graphify(['update', str(ROOT)]) != 0:
            raise ValueError('Code refresh failed; query was not run.')
        if any(inspect().values()):
            raise ValueError('Graph remains stale after code refresh; query was not run.')
    print('Graph freshness verified against source content hashes.', flush=True)
    return True


def main(arguments):
    if not arguments or arguments[0] not in COMMANDS | {'check', 'complete-refresh'}:
        print('Usage: Query-ProjectGraph.py check|query|path|explain|affected|god-nodes|cycles|section|complete-refresh [arguments]')
        return 2
    if any(a == '--graph' or a.startswith('--graph=') or a == '--global' for a in arguments):
        raise ValueError('This entry point always uses the verified TSS2 project graph.')
    os.chdir(ROOT)
    if not ensure_fresh(complete=arguments[0] == 'complete-refresh'):
        return 2
    return 0 if arguments[0] in {'check', 'complete-refresh'} else run_graphify(arguments)


if __name__ == '__main__':
    try:
        sys.exit(main(sys.argv[1:]))
    except (OSError, ValueError, KeyError, TypeError) as error:
        print(f'QUERY PAUSED: {error}', file=sys.stderr)
        sys.exit(2)
