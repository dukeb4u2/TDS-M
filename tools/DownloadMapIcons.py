from __future__ import annotations

import io
import json
import sys
import urllib.parse
import urllib.request
from pathlib import Path

from PIL import Image


def request_json(url: str) -> dict:
    request = urllib.request.Request(
        url,
        headers={
            "User-Agent": "TDSMacroStudio/0.2",
            "Accept": "application/json",
        },
    )
    with urllib.request.urlopen(request, timeout=30) as response:
        return json.load(response)


def download_bytes(url: str) -> bytes:
    request = urllib.request.Request(
        url,
        headers={
            "User-Agent": "Mozilla/5.0 TDSMacroStudio/0.2",
            "Accept": "image/webp,image/png,image/*;q=0.8",
        },
    )
    with urllib.request.urlopen(request, timeout=30) as response:
        return response.read()


def main() -> int:
    project_root = Path(__file__).resolve().parent.parent
    asset_root = project_root / "Assets" / "BuiltIn"
    catalog_path = asset_root / "maps.json"
    catalog = json.loads(catalog_path.read_text(encoding="utf-8-sig"))
    completed = 0
    failures: list[str] = []

    for entry in catalog["RegularMaps"]:
        query = urllib.parse.urlencode(
            {
                "action": "query",
                "format": "json",
                "prop": "imageinfo",
                "iiprop": "url",
                "iiurlwidth": "125",
                "titles": f"File:{entry['WikiIcon']}",
            }
        )
        try:
            data = request_json(f"https://tds.fandom.com/api.php?{query}")
            page = next(iter(data["query"]["pages"].values()))
            image_info = page["imageinfo"][0]
            url = image_info.get("thumburl") or image_info["url"]
            image = Image.open(io.BytesIO(download_bytes(url))).convert("RGB")
            image = image.resize((96, 96), Image.Resampling.LANCZOS)
            destination = asset_root / entry["Asset"]
            destination.parent.mkdir(parents=True, exist_ok=True)
            image.save(destination, "PNG", optimize=True)
            completed += 1
        except Exception as error:  # keep the usable maps if one wiki image is missing
            failures.append(f"{entry['Name']}: {error}")

    print(f"Downloaded {completed}/{len(catalog['RegularMaps'])} map icons.")
    for failure in failures:
        print(f"WARNING {failure}", file=sys.stderr)
    return 0 if completed >= max(20, len(catalog["RegularMaps"]) - 3) else 1


if __name__ == "__main__":
    raise SystemExit(main())
