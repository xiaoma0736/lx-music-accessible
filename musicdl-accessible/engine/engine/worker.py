from pathlib import Path
import sys

from .downloader import download_worker


if __name__ == "__main__":
    download_worker(Path(sys.argv[1]), Path(sys.argv[2]))
