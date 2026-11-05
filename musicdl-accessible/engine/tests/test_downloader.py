import time
from pathlib import Path

from engine.adapter import FakeMusicDLAdapter
from engine.downloader import FakeDownloadHandle


def completed_handle(tmp_path: Path) -> FakeDownloadHandle:
    adapter = FakeMusicDLAdapter()
    record = next(iter(adapter.search("hello").records.values()))
    return FakeDownloadHandle(
        record=record,
        task_id="t1",
        output_dir=tmp_path,
        delay_seconds=0,
    )


def test_fake_handle_completes(tmp_path: Path):
    handle = completed_handle(tmp_path)
    while not handle.is_finished():
        handle.poll()
    assert handle.succeeded()
    assert handle.file_path() is not None
    assert handle.file_path().exists()


def test_fake_handle_cancels(tmp_path: Path):
    adapter = FakeMusicDLAdapter()
    page = adapter.search("hello")
    record = next(iter(page.records.values()))
    handle = FakeDownloadHandle(
        record=record,
        task_id="t1",
        output_dir=tmp_path,
        delay_seconds=1,
    )
    handle.cancel()
    while not handle.is_finished():
        handle.poll()
        time.sleep(0.01)
    assert not handle.succeeded()
    assert handle.failure() == "cancelled"
