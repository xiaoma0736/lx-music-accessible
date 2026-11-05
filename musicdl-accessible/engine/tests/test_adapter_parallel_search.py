
import threading
import time

from engine.musicdl_adapter import MusicDLAdapter


def test_real_adapter_searches_selected_sources_concurrently():
    source_ids = ["A", "B", "C"]
    barrier = threading.Barrier(len(source_ids), timeout=1.0)
    state_lock = threading.Lock()
    active = 0
    max_active = 0

    class FakeClient:
        def __init__(self, source):
            self.source = source

        def search(self, keyword):
            nonlocal active, max_active
            with state_lock:
                active += 1
                max_active = max(max_active, active)
            try:
                barrier.wait()
                return {self.source: []}
            finally:
                with state_lock:
                    active -= 1

    adapter = MusicDLAdapter(
        enabled_sources=source_ids,
        client_factory=lambda source, work_dir, limit: FakeClient(source),
    )

    page = adapter.search("hello", 1, source_ids)

    assert page.response.failures == []
    assert set(page.response.results) == set(source_ids)
    assert max_active >= 2
