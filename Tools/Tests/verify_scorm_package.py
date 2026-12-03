"""Validate delivery: py -3 Tools/Tests/verify_scorm_package.py ZIP."""
import sys
import zipfile
import xml.etree.ElementTree as ET
from pathlib import PurePosixPath

with zipfile.ZipFile(sys.argv[1]) as archive:
    names = set(archive.namelist())
    assert 'imsmanifest.xml' in names, 'Manifest must be at ZIP root'
    assert archive.testzip() is None, 'Corrupt ZIP entry'
    assert all(not PurePosixPath(n).is_absolute() and '..' not in PurePosixPath(n).parts and '\\' not in n for n in names)
    ns = {'ims': 'http://www.imsproject.org/xsd/imscp_rootv1p1p2'}
    manifest = ET.fromstring(archive.read('imsmanifest.xml'))
    assert manifest.findtext('ims:metadata/ims:schemaversion', namespaces=ns) == '1.2'
    resources = manifest.findall('ims:resources/ims:resource', ns)
    assert len(resources) == 1
    resource = resources[0]
    assert resource.get('{http://www.adlnet.org/xsd/adlcp_rootv1p2}scormtype') == 'sco'
    assert resource.get('href') == 'index.html'
    files = {e.get('href') for e in resource.findall('ims:file', ns)}
    assert files == names - {'imsmanifest.xml'}, 'Manifest list differs from ZIP'
    assert {'index.html', 'scorm.js', 'StreamingAssets/Scenarios/manifest.json', 'StreamingAssets/Scenarios/capstone.json'} <= names
    assert 'scorm.js' in archive.read('index.html').decode('utf-8')
    assert any(n.endswith('.wasm') for n in names)
    assert not any('masteryscore' in e.tag for e in manifest.iter())
    assert 'ScormReview.html' not in names
    print(f'PASS: one SCORM 1.2 SCO, {len(names)} files, intact ZIP, root manifest, every resource listed, no invented mastery score.')
