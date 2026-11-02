import itertools
import threading
from collections import deque
from datetime import datetime, timezone
from typing import Any


def time_iso_now() -> str:
    return datetime.now(timezone.utc).isoformat()


class EventBus:
    def __init__(self, max_events: int = 1000):
        self._events: deque[dict[str, Any]] = deque(maxlen=max_events)
        self._lock = threading.Lock()
        self._ids = itertools.count(1)

    def publish(
        self,
        event_type: str,
        task_id: str | None = None,
        data: dict[str, Any] | None = None,
    ) -> dict[str, Any]:
        with self._lock:
            event = {
                "id": next(self._ids),
                "type": event_type,
                "task_id": task_id,
                "data": data or {},
                "created_at": time_iso_now(),
            }
            self._events.append(event)
            return event

    def events(self, after_id: int = 0, limit: int = 100) -> list[dict[str, Any]]:
        with self._lock:
            selected = [event for event in self._events if event["id"] > after_id]
            return selected[-limit:]
