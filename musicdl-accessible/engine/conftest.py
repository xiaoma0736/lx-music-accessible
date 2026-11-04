import os
from pathlib import Path

# musicdl 2.14.0 configures a user-global log file at import time. Redirect that
# platform-local path before pytest imports any dependency-touching test module.
_MUSICDL_TEST_LOCALAPPDATA = Path(__file__).resolve().parent / ".pytest-localappdata"
_MUSICDL_TEST_LOCALAPPDATA.mkdir(parents=True, exist_ok=True)
os.environ["WIN_PD_OVERRIDE_LOCAL_APPDATA"] = str(_MUSICDL_TEST_LOCALAPPDATA)
