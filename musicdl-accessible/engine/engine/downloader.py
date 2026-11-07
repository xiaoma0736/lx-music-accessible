import json
import os
import pickle
import subprocess
import sys
import threading
import time
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from .adapter import SongRecord


@dataclass
class DownloadSnapshot:
    finished: bool = False
    succeeded: bool = False
    file_path: Path | None = None
    downloaded_bytes: int = 0
    total_bytes: int | None = None
    failure: str | None = None


class FakeDownloadHandle:
    def __init__(
        self,
        record: SongRecord,
        task_id: str,
        output_dir: Path | None = None,
        delay_seconds: float = 0.05,
    ):
        self.record = record
        self.task_id = task_id
        self.output_dir = Path(output_dir or Path("downloads"))
        self.delay_seconds = delay_seconds
        self.cancelled = False
        self.started = False
        self.started_at = 0.0
        self.output_dir.mkdir(parents=True, exist_ok=True)
        self.snapshot = DownloadSnapshot(total_bytes=record.raw.get("file_size_bytes"))

    def poll(self) -> None:
        if not self.started:
            self.started = True
            self.started_at = time.monotonic()
            extension = (self.record.song.ext or ".mp3").removeprefix(".")
            self.snapshot.file_path = self.output_dir / f"{self.task_id}.{extension}"
        elapsed = time.monotonic() - self.started_at
        if self.cancelled:
            self.snapshot.finished = True
            self.snapshot.failure = "cancelled"
            return
        if elapsed >= self.delay_seconds:
            self.snapshot.file_path.write_bytes(b"fake audio")
            self.snapshot.finished = True
            self.snapshot.succeeded = True
            self.snapshot.downloaded_bytes = self.snapshot.file_path.stat().st_size

    def is_finished(self) -> bool:
        return self.snapshot.finished

    def succeeded(self) -> bool:
        return self.snapshot.succeeded and not self.cancelled

    def file_path(self) -> Path | None:
        return self.snapshot.file_path

    def downloaded_bytes(self) -> int:
        return self.snapshot.downloaded_bytes

    def total_bytes(self) -> int | None:
        return self.snapshot.total_bytes

    def failure(self) -> str | None:
        return "cancelled" if self.cancelled else self.snapshot.failure

    def cancel(self) -> None:
        self.cancelled = True


def _serialize_record(record: SongRecord, task_id: str, work_dir: Path) -> bytes:
    return pickle.dumps(
        {
            "source": record.song.source,
            "raw": record.raw,
            "task_id": task_id,
            "work_dir": str(work_dir),
        },
        protocol=pickle.HIGHEST_PROTOCOL,
    )


def download_worker(payload_path: Path, result_path: Path) -> None:
    """Child-process entry point for one musicdl download."""
    result: dict[str, Any] = {
        "finished": True,
        "succeeded": False,
        "failure": "download failed",
        "file_path": None,
    }
    try:
        from musicdl.musicdl import MusicClient
        from musicdl.modules.utils.data import SongInfo

        with payload_path.open("rb") as stream:
            payload = pickle.load(stream)
        source = payload["source"]
        raw = payload["raw"]
        raw["identifier"] = f"{payload['task_id']}-{source}"
        raw["work_dir"] = payload["work_dir"]
        raw["_save_path"] = None
        raw["ext"] = str(raw.get("ext") or "mp3").removeprefix(".")
        client = MusicClient(
            music_sources=[source],
            init_music_clients_cfg={
                source: {
                    "work_dir": payload["work_dir"],
                    "disable_print": True,
                    "max_retries": 2,
                    "maintain_session": False,
                }
            },
        )
        downloaded = client.download([SongInfo.fromdict(raw)])
        result["succeeded"] = bool(downloaded)
        result["file_path"] = str(downloaded[0].save_path) if downloaded else None
        result["failure"] = None if downloaded else "musicdl returned no completed item"
    except BaseException as error:
        result["failure"] = f"{type(error).__name__}: {error}"
    finally:
        result_path.write_text(
            json.dumps(result, ensure_ascii=False),
            encoding="utf-8",
        )


class ProcessDownloadHandle:
    def __init__(
        self,
        record: SongRecord,
        task_id: str,
        work_dir: Path,
        timeout_seconds: int = 30,
    ):
        self.record = record
        self.task_id = task_id
        self.work_dir = Path(work_dir)
        self.timeout_seconds = timeout_seconds
        self.work_dir.mkdir(parents=True, exist_ok=True)
        self.payload_path = self.work_dir / f"{task_id}.payload"
        self.result_path = self.work_dir / f"{task_id}.result.json"
        self.snapshot = DownloadSnapshot(total_bytes=record.raw.get("file_size_bytes"))
        self.process: subprocess.Popen[Any] | None = None
        self.cancelled = False
        self.started = False
        self.lock = threading.Lock()
        self.payload_path.write_bytes(_serialize_record(record, task_id, self.work_dir))

    def build_worker_start_info(self) -> dict[str, object]:
        engine_root = Path(__file__).resolve().parent.parent
        command = [
            sys.executable,
            "-m",
            "engine.worker",
            str(self.payload_path),
            str(self.result_path),
        ]
        environment = os.environ.copy()
        environment["PYTHONIOENCODING"] = "utf-8"
        environment["PYTHONUTF8"] = "1"
        return {
            "command": command,
            "cwd": str(engine_root),
            "env": environment,
        }

    def start(self) -> None:
        if self.started:
            return
        start_info = self.build_worker_start_info()
        self.process = subprocess.Popen(
            start_info["command"],
            cwd=start_info["cwd"],
            env=start_info["env"],
        )
        self.started = True


    def poll(self) -> None:
        self.start()
        if self.process is None:
            return
        expected = self._expected_file()
        if expected is not None:
            self.snapshot.file_path = expected
            self.snapshot.downloaded_bytes = expected.stat().st_size
        if self.process.poll() is None:
            return
        self.snapshot.finished = True
        try:
            child_result = json.loads(self.result_path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            child_result = {}
        self.snapshot.succeeded = bool(child_result.get("succeeded"))
        child_path = child_result.get("file_path")
        self.snapshot.file_path = Path(child_path) if child_path else expected
        self.snapshot.failure = child_result.get("failure")
        if self.cancelled:
            self.snapshot.succeeded = False
            self.snapshot.failure = "cancelled"

    def _expected_file(self) -> Path | None:
        candidates = [
            path for path in self.work_dir.iterdir()
            if path.is_file()
            and self.task_id in path.name
            and not path.name.startswith((self.task_id + ".payload", self.task_id + ".result"))
        ]
        return max(
            candidates,
            key=lambda path: path.stat().st_size,
            default=None,
        )

    def is_finished(self) -> bool:
        return self.snapshot.finished

    def succeeded(self) -> bool:
        return self.snapshot.succeeded and not self.cancelled

    def file_path(self) -> Path | None:
        return self.snapshot.file_path

    def downloaded_bytes(self) -> int:
        return self.snapshot.downloaded_bytes

    def total_bytes(self) -> int | None:
        return self.snapshot.total_bytes

    def failure(self) -> str | None:
        return "cancelled" if self.cancelled else self.snapshot.failure

    def cancel(self) -> None:
        with self.lock:
            self.cancelled = True
            if self.process and self.process.poll() is None:
                self.process.terminate()
