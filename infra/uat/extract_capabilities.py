"""Extract the API's closed permission allow-list and navigation key list from source.

Run from the repository root at deploy time so the UAT membership profiles never drift from
the deployed build:  py infra/uat/extract_capabilities.py > capabilities.json
"""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def between(text: str, start: str, end: str) -> str:
    i = text.index(start)
    return text[i:text.index(end, i)]


def navigation_keys(lens: str) -> list:
    """Literal keys plus the screens of every registry spread into the server's `known` list."""
    block = between(lens, 'string[] known = [', '];')
    keys = []
    for name in re.findall(r'\.\. *(\w+)\.Screens\.Select\(', block):
        source = (ROOT / f'backend/Poseidon.Domain/{name}.cs').read_text(encoding='utf-8')
        registry = between(source, 'Screens = [', chr(10) + '    ];')
        # One entry per line start: new("key", ...) or a typed factory such as TypeScreen("key", ...).
        found = re.findall(r'^ {8}(?:new|\w+Screen)\("([a-z0-9-]+)"', registry, re.M)
        if not found:
            raise ValueError(f'screen_registry_unreadable:{name}')
        keys += found
    if block.count('..') != len(re.findall(r'\.\. *\w+\.Screens\.Select\(', block)):
        raise ValueError('navigation_source_unknown')  # a new kind of source must be added here, not skipped
    return keys + re.findall(r'"([a-z0-9-]+)"', block)


def main() -> int:
    identity = (ROOT / 'backend/Poseidon.Api/FoundationIdentity.cs').read_text(encoding='utf-8')
    lens = (ROOT / 'backend/Poseidon.Api/WorkspaceLensEndpoints.cs').read_text(encoding='utf-8')
    permissions = re.findall(r'"([a-z0-9_.]+)"', between(identity, 'KnownPermissions =', '];'))
    keys = navigation_keys(lens)
    if len(permissions) < 50 or len(set(permissions)) != len(permissions) or len(keys) < 20 or len(set(keys)) != len(keys):
        print('capability_extraction_failed', file=sys.stderr)
        return 1
    json.dump({'permissions': permissions, 'navigationKeys': keys}, sys.stdout, indent=1)
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
