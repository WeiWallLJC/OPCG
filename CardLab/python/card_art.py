"""Read local, user-provided card faces. Never expose a directory or accept file names."""
from __future__ import annotations

from pathlib import Path
import re

from cardlab import ROOT


_FACE = re.compile(r"/cards/((?:OP|EB|PRB|ST)\d{2}|P)-([0-9]{3})(_small)?\.png", re.ASCII)
_COMMON = {"/cards/Don.png": "Cards/Don/Don.png",
           "/cards/Back.png": "CardBacks/CardBackRegular.png",
           "/cards/DonBack.png": "CardBacks/CardBackDon.png"}


def read_art(url: str, root: Path = ROOT) -> tuple[bytes, str] | None:
    match = _FACE.fullmatch(url)
    if match:
        series, number, small = match.groups()
        if series == "P" and number in ("998", "999"):
            return None
        stem = f"Cards/{series}/{series}-{number}"
        candidates = [stem + variant + suffix
                      for variant in (("_small", "") if small else ("", "_small"))
                      for suffix in (".png", ".jpg", ".jpeg")]
    elif url in _COMMON:
        candidates = [_COMMON[url]]
    else:
        return None
    for base in (root / "art", root.parent.parent / "OPTCGSim_Data" / "StreamingAssets"):
        for name in candidates:
            path = base / name
            try:
                if not path.is_file() or path.resolve(strict=True) != path:
                    continue
                with path.open("rb") as stream:
                    data = stream.read(8 * 1024 * 1024 + 1)
                if len(data) > 8 * 1024 * 1024:
                    continue
                # A number of local JPEG files use the .png extension.
                if data.startswith(b"\x89PNG\r\n\x1a\n"):
                    return data, "image/png"
                if data.startswith(b"\xff\xd8\xff"):
                    return data, "image/jpeg"
            except (OSError, RuntimeError):
                continue
    return None
