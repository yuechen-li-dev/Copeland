"""Download only the curated CC0 files listed in the forest source lock."""
import hashlib
import json
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from urllib.request import Request, urlopen

HERE = Path(__file__).resolve().parent
WORK = HERE.parents[1] / "artifacts/local/forest"
LOCK = HERE / "polyhaven.json"
MODELS = ["fern_02", "rock_moss_set_01", "shrub_sorrel_01", "flower_empodium",
          "tree_stump_01", "dead_tree_trunk"]
FLOOR = "forrest_ground_03"


def request(url):
    headers = {"User-Agent": "Aurelian/0.1 (Copeland; offline game asset preparation)"}
    with urlopen(Request(url, headers=headers), timeout=60) as response:
        return response.read()


def download(item):
    path, source = item
    local = WORK / "source" / path
    local.parent.mkdir(parents=True, exist_ok=True)
    data = local.read_bytes() if local.exists() else request(source["url"])
    digest = hashlib.sha256(data).hexdigest()
    if len(data) != source["size"] or digest != source["sha256"]:
        raise ValueError(f"Unexpected content for {path}")
    if not local.exists():
        local.write_bytes(data)


def fetch():
    sources = json.loads(LOCK.read_text())
    with ThreadPoolExecutor(5) as pool:
        list(pool.map(download, sources.items()))


def surfaces():
    sources = json.loads((HERE / "surfaces.json").read_text())
    output = WORK / "assets"
    output.mkdir(exist_ok=True, parents=True)
    for name, source in sources.items():
        target = output / name
        if target.exists() and hashlib.sha256(target.read_bytes()).hexdigest() == source["sha256"]:
            continue
        download((name, source))
        target.write_bytes((WORK / "source" / name).read_bytes())


if __name__ == "__main__":
    if "--surfaces" in sys.argv:
        surfaces()
    else:
        fetch()
