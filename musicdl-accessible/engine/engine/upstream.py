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


def parse_semantic_version(value: str):
    """Return comparable MAJOR.MINOR.PATCH integers for a version-like tag."""
    text = value.strip()
    if text[:1] in {"v", "V"} and (len(text) == 1 or not text[1].isalpha()):
        text = text[1:]
    parts = text.split("-", 1)[0].split("+", 1)[0].split(".")
    if len(parts) != 3 or not all(part.isdigit() for part in parts):
        return None
    numbers = tuple(int(part) for part in parts)
    if any(number < 0 for number in numbers):
        return None
    return numbers


def latest_release(project: str) -> Dict[str, Any]:
    response = httpx.get(
        f"https://api.github.com/repos/{project}/releases?per_page=100",
        timeout=15,
        headers={"Accept": "application/vnd.github+json"},
    )
    response.raise_for_status()
    releases = response.json()
    if not isinstance(releases, list):
        releases = []

    selected: Dict[str, Any] | None = None
    selected_version = None
    for payload in releases:
        if not isinstance(payload, dict) or payload.get("draft") or payload.get("prerelease"):
            continue
        tag = str(payload.get("tag_name", ""))
        version = parse_semantic_version(tag[1:] if tag[:1] == "v" else tag)
        if version is not None and (selected_version is None or version > selected_version):
            selected = payload
            selected_version = version

    if selected is None:
        fallback_tag = ""
        if releases and isinstance(releases[0], dict):
            fallback_tag = str(releases[0].get("tag_name", ""))
        return {
            "tag_name": fallback_tag,
            "version": "",
            "html_url": "",
        }

    tag = str(selected.get("tag_name", ""))
    version_text = tag[1:] if tag.startswith("v") else tag
    return {
        "tag_name": tag,
        "version": version_text,
        "html_url": selected.get("html_url", ""),
    }
