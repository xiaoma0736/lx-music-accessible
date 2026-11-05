from pathlib import Path
import os


def configure_musicdl_runtime() -> Path:
    """Redirect musicdl's user-global log path into the local engine runtime."""
    local_app_data = (
        Path(__file__).resolve().parents[1]
        / ".musicdl-runtime"
        / "localappdata"
    )
    local_app_data.mkdir(parents=True, exist_ok=True)
    os.environ["WIN_PD_OVERRIDE_LOCAL_APPDATA"] = str(local_app_data)
    return local_app_data
