import os
from pathlib import Path

# musicdl 2.14.0 configures a user-global log file at import time. Redirect that
# platform-local path before pytest imports any dependency-touching test module.
_MUSICDL_TEST_LOCALAPPDATA = Path(__file__).resolve().parent / ".pytest-localappdata"
_MUSICDL_TEST_LOCALAPPDATA.mkdir(parents=True, exist_ok=True)
os.environ["WIN_PD_OVERRIDE_LOCAL_APPDATA"] = str(_MUSICDL_TEST_LOCALAPPDATA)


def configure_pytest_temp_root() -> None:
    """Keep ordinary pytest runs from creating pytest-of-* inside the checkout."""
    temp_root = Path(__file__).resolve().parent / ".pytest-temp"
    temp_root.mkdir(parents=True, exist_ok=True)
    os.environ["PYTEST_DEBUG_TEMPROOT"] = str(temp_root)


configure_pytest_temp_root()
