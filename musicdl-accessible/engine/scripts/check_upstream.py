import re
import sys
from pathlib import Path

import httpx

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


def latest_release(project: str) -> str:
    response = httpx.get(
        f"https://api.github.com/repos/{project}/releases/latest",
        timeout=15,
    )
    response.raise_for_status()
    return response.json()["tag_name"].removeprefix("v")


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
        upstream_latest = latest_release(lock["project"])
        if upstream_latest != lock["stable_version"]:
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
