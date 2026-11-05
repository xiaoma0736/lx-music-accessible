import re
import sys
from pathlib import Path

import httpx

LOCK_PATH = Path(__file__).resolve().parent.parent / "UPSTREAM.md"
REQUIRED_FIELDS = {
    "project": "CharlesPikachu/musicdl",
    "stable_version": "2.14.0",
    "channel": "stable",
}


def read_lock(path: Path) -> dict[str, str]:
    text = path.read_text(encoding="utf-8")
    values: dict[str, str] = {}
    for line in text.splitlines():
        match = re.match(r"- ([A-Za-z ]+): (.+)", line.strip())
        if match:
            name = match.group(1).strip().lower().replace(" ", "_")
            values[name] = match.group(2).strip()
    return values


def parse_semantic_version(value: str):
    text = value.strip()
    if text[:1] in {"v", "V"} and (len(text) == 1 or not text[1].isalpha()):
        text = text[1:]
    parts = text.split("-", 1)[0].split("+", 1)[0].split(".")
    if len(parts) != 3 or not all(part.isdigit() for part in parts):
        return None
    numbers = tuple(int(part) for part in parts)
    return numbers if all(number >= 0 for number in numbers) else None


def latest_release(project: str) -> dict[str, str]:
    response = httpx.get(
        f"https://api.github.com/repos/{project}/releases?per_page=100",
        timeout=15,
    )
    response.raise_for_status()
    releases = response.json()
    if not isinstance(releases, list):
        releases = []

    selected: dict[str, str] | None = None
    selected_version = None
    for payload in releases:
        if not isinstance(payload, dict) or payload.get("draft") or payload.get("prerelease"):
            continue
        tag = str(payload.get("tag_name", ""))
        version = parse_semantic_version(tag[1:] if tag[:1] == "v" else tag)
        if version is not None and (selected_version is None or version > selected_version):
            selected = {"tag_name": tag, "version": tag[1:] if tag.startswith("v") else tag}
            selected_version = version

    if selected is None:
        fallback_tag = ""
        if releases and isinstance(releases[0], dict):
            fallback_tag = str(releases[0].get("tag_name", ""))
        return {"tag_name": fallback_tag, "version": ""}

    return selected


def check_lock(lock: dict[str, str]) -> list[str]:
    problems = [
        f"missing field: {field}"
        for field in REQUIRED_FIELDS
        if not lock.get(field)
    ]
    problems.extend(
        f"invalid field: {field}"
        for field, expected in REQUIRED_FIELDS.items()
        if lock.get(field) and lock[field] != expected
    )
    if problems:
        return problems
    try:
        release = latest_release(lock["project"])
        upstream_latest = release.get("version", "")
        if not upstream_latest:
            problems.append(
                "latest upstream release has no comparable semantic version: "
                f"{release.get('tag_name', '')}"
            )
        elif upstream_latest != lock["stable_version"]:
            problems.append(
                f"upstream release {upstream_latest} differs from stable lock "
                f"{lock['stable_version']}"
            )
    except Exception as error:
        problems.append(
            f"cannot query upstream release: {type(error).__name__}: {error}"
        )
    return problems


if __name__ == "__main__":
    engine_root = Path(__file__).resolve().parent.parent
    problems = check_lock(read_lock(engine_root / "UPSTREAM.md"))
    for problem in problems:
        print(problem, file=sys.stderr)
    raise SystemExit(1 if problems else 0)
