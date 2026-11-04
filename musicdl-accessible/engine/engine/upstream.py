from pathlib import Path
from typing import Any, Dict

import httpx

LOCK_PATH = Path(__file__).resolve().parents[1] / "UPSTREAM.md"


def read_lock(path: Path) -> Dict[str, str]:
    lock: Dict[str, str] = {}
    for raw_line in path.read_text(encoding="utf-8").splitlines():
        line = raw_line.strip()
        if line.startswith("- ") and ":" in line:
            name, value = line[2:].split(":", 1)
            key = name.strip().lower().replace(" ", "_")
            lock[key] = value.strip()
    return lock


def latest_release(project: str) -> Dict[str, Any]:
    response = httpx.get(
        f"https://api.github.com/repos/{project}/releases/latest",
        timeout=15,
        headers={"Accept": "application/vnd.github+json"},
    )
    response.raise_for_status()
    payload = response.json()
    tag = str(payload.get("tag_name", ""))
    return {
        "tag_name": tag,
        "version": tag[1:] if tag.startswith("v") else tag,
        "html_url": payload.get("html_url", ""),
    }
