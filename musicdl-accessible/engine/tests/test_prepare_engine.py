from scripts.prepare_engine import build_install_command, build_venv_command


def test_venv_command_uses_requested_base_python():
    command = build_venv_command("py313.exe", "engine-root")
    assert command == ["py313.exe", "-m", "venv", "engine-root\\.venv"]


def test_install_command_pins_local_sources():
    command = build_install_command("engine-root\\.venv\\Scripts\\python.exe", "engine-root")
    assert command[:4] == ["engine-root\\.venv\\Scripts\\python.exe", "-m", "pip", "install"]
    assert "--disable-pip-version-check" in command
    assert command[-4:-2] == ["-r", "engine-root\\requirements-local.txt"]
    assert command[-2:] == ["-e", "engine-root"]

def test_installed_version_probe_requires_exact_pinned_distribution():
    from scripts.prepare_engine import build_installed_version_probe_command

    command = build_installed_version_probe_command("venv-python.exe", "2.14.0")

    assert command[:2] == ["venv-python.exe", "-c"]
    assert "importlib.metadata" in command[2]
    assert "version('musicdl')" in command[2]
    assert "2.14.0" in command[2]

def test_install_command_uses_default_mirror_for_restricted_network():
    from scripts.prepare_engine import DEFAULT_PIP_INDEX_URL

    command = build_install_command("engine-root\\.venv\\Scripts\\python.exe", "engine-root")
    index = command.index("--index-url")
    assert command[index + 1] == DEFAULT_PIP_INDEX_URL


def test_install_command_prefers_existing_pip_index_configuration(monkeypatch):
    monkeypatch.setenv("PIP_INDEX_URL", "https://example.invalid/simple")
    command = build_install_command("engine-root\\.venv\\Scripts\\python.exe", "engine-root")
    index = command.index("--index-url")
    assert command[index + 1] == "https://example.invalid/simple"


def test_package_discovery_is_explicit():
    import tomllib
    from pathlib import Path

    data = tomllib.loads(Path("pyproject.toml").read_text(encoding="utf-8"))
    discovery = data["tool"]["setuptools"]["packages"]["find"]
    assert discovery["include"] == ["engine", "scripts"]
    assert discovery["namespaces"] is False

def test_install_command_avoids_shared_wheel_cache():
    command = build_install_command("engine-root\\.venv\\Scripts\\python.exe", "engine-root")
    assert "--no-cache-dir" in command
