import argparse
import os
import subprocess
from pathlib import Path


def build_venv_command(base_python: str, engine_root: str) -> list[str]:
    return [base_python, "-m", "venv", str(Path(engine_root) / ".venv")]


PINNED_MUSICDL_VERSION = "2.14.0"

DEFAULT_PIP_INDEX_URL = "https://pypi.tuna.tsinghua.edu.cn/simple"

def get_pip_index_url() -> str:
    return os.environ.get("PIP_INDEX_URL", DEFAULT_PIP_INDEX_URL)


def build_installed_version_probe_command(venv_python: str, expected_version: str) -> list[str]:
    probe = (
        "from importlib.metadata import version; "
        f"actual = version('musicdl'); "
        f"assert actual == '{expected_version}', actual; "
        "import uvicorn"
    )
    return [venv_python, "-c", probe]


def build_install_command(venv_python: str, engine_root: str) -> list[str]:
    return [
        venv_python,
        "-m",
        "pip",
        "install",
        "--disable-pip-version-check",
        "--no-cache-dir",
        "--index-url",
        get_pip_index_url(),
        "-r",
        str(Path(engine_root) / "requirements-local.txt"),
        "-e",
        str(Path(engine_root) / "."),
    ]


def report(stage: str, message: str) -> None:
    print(f"{stage}|{message}", flush=True)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--base-python", required=True)
    parser.add_argument("--engine-root", required=True)
    arguments = parser.parse_args()
    engine_root = Path(arguments.engine_root).resolve()
    venv_python = engine_root / ".venv" / "Scripts" / "python.exe"

    try:
        report("python", "Checking Python 3.13...")
        version = subprocess.run(
            [arguments.base_python, "-c", "import sys; print(sys.version_info[:2])"],
            check=True,
            capture_output=True,
            text=True,
        ).stdout.strip()
        if "(3, 13)" not in version:
            raise RuntimeError(f"Python 3.13 is required, found {version}.")

        if venv_python.exists():
            report("venv", "Checking the existing local engine environment...")
            probe = subprocess.run(
                build_installed_version_probe_command(
                    str(venv_python),
                    PINNED_MUSICDL_VERSION,
                ),
                capture_output=True,
                text=True,
            )
            if probe.returncode == 0:
                report("ready", "The engine environment is ready.")
                return 0

        report("venv", "Creating the local engine environment...")
        subprocess.run(build_venv_command(arguments.base_python, str(engine_root)), check=True)

        report("install", "Installing the locked musicdl engine dependencies...")
        install_environment = os.environ.copy()
        install_environment["PIP_INDEX_URL"] = get_pip_index_url()
        subprocess.run(
            build_install_command(str(venv_python), str(engine_root)),
            check=True,
            env=install_environment,
        )
    except Exception as exception:
        report("error", str(exception))
        return 1

    report("ready", "The engine environment is ready.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
