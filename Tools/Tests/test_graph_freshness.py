import contextlib
import hashlib
import importlib.util
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

spec = importlib.util.spec_from_file_location('gate', Path(__file__).parents[1] / 'Query-ProjectGraph.py')
gate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)


def clean():
    return {'code': [], 'semantic': [], 'removed_or_excluded': [], 'affected_semantic_sources': []}


class GraphFreshnessTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name).resolve()
        self.out = self.root / 'graphify-out'
        self.out.mkdir()
        self.patches = [patch.object(gate, 'ROOT', self.root), patch.object(gate, 'OUT', self.out),
                        patch.object(gate, 'PENDING', self.out / 'pending.json')]
        for item in self.patches:
            item.start()
        self.cwd = Path.cwd()
        self.stdout = contextlib.redirect_stdout(io.StringIO())
        self.stderr = contextlib.redirect_stderr(io.StringIO())
        self.stdout.__enter__()
        self.stderr.__enter__()

    def tearDown(self):
        os.chdir(self.cwd)
        self.stdout.__exit__(None, None, None)
        self.stderr.__exit__(None, None, None)
        for item in reversed(self.patches):
            item.stop()
        self.temp.cleanup()

    def test_code_refresh_finishes_before_query(self):
        changed = {**clean(), 'code': ['Example.cs']}
        with patch.object(gate, 'inspect', side_effect=[changed, clean()]), patch.object(gate, 'run_graphify', return_value=0) as run:
            self.assertEqual(gate.main(['query', 'Example']), 0)
        self.assertEqual(run.call_args_list[0].args[0], ['update', str(self.root)])
        self.assertEqual(run.call_args_list[1].args[0], ['query', 'Example'])

    def test_semantic_change_blocks_query_and_persists(self):
        changed = {**clean(), 'semantic': ['scenario.json']}
        with patch.object(gate, 'inspect', return_value=changed), patch.object(gate, 'run_graphify') as run:
            self.assertEqual(gate.main(['query', 'Example']), 2)
            run.assert_not_called()
        with patch.object(gate, 'inspect', return_value=clean()):
            self.assertFalse(gate.ensure_fresh())
        self.assertTrue(gate.PENDING.exists())

    def test_affected_semantic_bridge_blocks_code_only_refresh(self):
        changed = {**clean(), 'code': ['Evaluator.cs'], 'affected_semantic_sources': ['requirements.md']}
        with patch.object(gate, 'inspect', return_value=changed), patch.object(gate, 'run_graphify') as run:
            self.assertFalse(gate.ensure_fresh())
            run.assert_not_called()

    def test_complete_refresh_refuses_stale_source(self):
        gate.PENDING.write_text(json.dumps({**clean(), 'semantic': ['requirements.md']}))
        with patch.object(gate, 'inspect', return_value={**clean(), 'semantic': ['requirements.md']}):
            with self.assertRaises(ValueError):
                gate.ensure_fresh(complete=True)
        self.assertTrue(gate.PENDING.exists())
        with patch.object(gate, 'inspect', return_value=clean()):
            self.assertTrue(gate.ensure_fresh(complete=True))
        self.assertFalse(gate.PENDING.exists())

    def test_same_timestamp_content_change_is_detected(self):
        source = self.root / 'Example.cs'
        source.write_text('class A {}')
        before = source.stat()
        original_hash = hashlib.md5(source.read_bytes()).hexdigest()
        (self.out / 'manifest.json').write_text(json.dumps({'Example.cs': {'ast_hash': original_hash}}))
        (self.out / 'graph.json').write_text(json.dumps({'nodes': [{'id': 'a', 'source_file': 'Example.cs'}], 'links': []}))
        source.write_text('class B {}')
        os.utime(source, ns=(before.st_atime_ns, before.st_mtime_ns))
        with patch('graphify.detect.detect', return_value={'files': {'code': [str(source)]}}):
            self.assertEqual(gate.inspect()['code'], ['Example.cs'])

    def test_missing_manifest_and_graph_override_fail_closed(self):
        with self.assertRaises(OSError):
            gate.inspect()
        with self.assertRaises(ValueError):
            gate.main(['query', 'Example', '--graph=other.json'])

    def test_deleted_or_excluded_sources_block(self):
        with patch.object(gate, 'inspect', return_value={**clean(), 'removed_or_excluded': ['old.md']}):
            self.assertFalse(gate.ensure_fresh())

    def test_prior_ast_update_cannot_hide_stale_semantic_bridge(self):
        source = self.root / 'Example.cs'
        source.write_text('class Example {}')
        actual = hashlib.md5(source.read_bytes()).hexdigest()
        (self.root / 'requirements.md').write_text('Example requirement')
        doc_hash = hashlib.md5((self.root / 'requirements.md').read_bytes()).hexdigest()
        (self.out / 'manifest.json').write_text(json.dumps({'Example.cs': {'ast_hash': actual, 'semantic_hash': 'old'},
                                                         'requirements.md': {'semantic_hash': doc_hash}}))
        (self.out / 'graph.json').write_text(json.dumps({'nodes': [{'id': 'code', 'source_file': 'Example.cs'},
                                                               {'id': 'doc', 'source_file': 'requirements.md'}],
            'links': [{'source': 'doc', 'target': 'code', '_origin': 'semantic', 'source_file': 'requirements.md'}]}))
        with patch('graphify.detect.detect', return_value={'files': {'code': [str(source)], 'document': [str(self.root / 'requirements.md')]}}):
            state = gate.inspect()
        self.assertEqual(state['code'], [])
        self.assertEqual(state['affected_semantic_sources'], ['requirements.md'])

    def test_real_code_update_preserves_document_semantics(self):
        from graphify.extract import extract
        from graphify.build import build_from_json
        from graphify.export import to_json
        from graphify.detect import save_manifest
        os.chdir(self.root)
        source = self.root / 'Example.cs'
        source.write_text('class Example { public void One() {} }')
        doc = self.root / 'requirements.md'
        doc.write_text('A documented requirement.')
        ast = extract([source], root=self.root, cache_root=self.root, parallel=False)
        ast['nodes'].append({'id': 'requirement', 'label': 'Documented Requirement', 'file_type': 'concept',
                             'source_file': 'requirements.md', '_origin': 'semantic'})
        graph = build_from_json(ast, root=self.root, directed=True)
        to_json(graph, {0: list(graph.nodes)}, str(self.out / 'graph.json'))
        (self.out / '.graphify_root').write_text(str(self.root))
        save_manifest({'code': [str(source)], 'document': [str(doc)]}, root=self.root)
        source.write_text('class Example { public void Two() {} }')
        self.assertTrue(gate.ensure_fresh())
        result = json.loads((self.out / 'graph.json').read_text(encoding='utf-8'))
        self.assertTrue(any(n['id'] == 'requirement' and n['_origin'] == 'semantic' for n in result['nodes']))
        self.assertTrue(any('Two' in n.get('label', '') for n in result['nodes']))
        self.assertFalse(any('One' in n.get('label', '') for n in result['nodes']))


if __name__ == '__main__':
    unittest.main()
