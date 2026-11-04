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