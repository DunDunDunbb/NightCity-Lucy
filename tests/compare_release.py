"""Compare the original DunGlow ZIP with a local build, without running either.
Only compiler metadata is normalized in memory. Different toolchains or
Windows builds can produce different binaries. Personal settings are ignored.
"""
import argparse
import hashlib
from pathlib import Path, PurePosixPath
import re
import uuid
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
ARCHIVE_SHA, = re.findall(
    r"(?m)^\s*\$releaseHash\s*=\s*'([A-F0-9]{64})'\s*$",
    (ROOT / "tools" / "Resources.ps1").read_text(encoding="utf-8-sig"),
)
PREFIX = "DunGlow/"
PLAYER = "Resources/Glide-Welcome.exe"
EDITOR = "DunGlow.exe"
PREVIEW = "预览.mp4"
MOVIE = "Resources/Ink-Stream.mp4"
ATLAS = "Resources/Studio.frames"
NOTICES = ("LICENSE", "THIRD_PARTY_NOTICES.md", "docs/DreamSkin-LICENSE.txt")
GUIDE = "使用说明.txt"
DEFAULTS = ("Welcome.font", "Welcome.style", "Welcome.txt")
GENERATED = (GUIDE, "Resources/" + GUIDE, "预览/应用背景.html")
SNOW = "预览/冰蓝飘雪-本地示例-1080p60.mp4"
PANEL = "预览/应用背景设置示例.png"

# Fixed media hashes. The two example videos are distribution-only.
MEDIA = {
    SNOW: "e2ce8b65d7b9b0fbd07348ef182fdf452f121988ed891d3d0a472bfcc6929e27",
    PREVIEW: "81a75ba910690d63fef724ef4135a54ab251872a6f13b07d0289d1e6abe1e198",
    MOVIE: "1a5d643eb7fed140e82e0184c7dc07f5f4b621fd84ec31612b0f7d221b0ef4be",
    ATLAS: "81578f8a82a81ef03868ebaad8b84442887e81e7ace098e5cd1da0a8451afeb2",
    "Resources/Fonts/round/Face.ttf": "37c49bbb3bd53ae55f04452d29f83fb92a7be8998d563bc990c4d7ddb991ccb0",
    "Resources/Fonts/round/OFL.txt": "14d28541780d90f6577bb7abcc6f005bf6969614294e75c82abb8758a696ad46",
    "Resources/Fonts/round/source.txt": "434c9853f7110748101d89f43e7eb03a909d32e9954201b8dbfa51bdb53bc2b1",
    "Resources/Fonts/tech/Face.ttf": "3183b7eb0b4241476360e2cd8e527868616cc16d3ce332c4376505989b772b44",
    "Resources/Fonts/tech/OFL.txt": "564ce565c371c5e5bbf286006565a7c9aa55a9f56e7ca58d56e05d649dd61a72",
    "Resources/Fonts/tech/source.txt": "3800182af8b9db9a08377dcbc9a25ff110c82745f34fcbaecb36e737b3fc684f",
}


def fingerprint(stream):
    digest = hashlib.sha256()
    for chunk in iter(lambda: stream.read(1024 * 1024), b""):
        digest.update(chunk)
    return digest.hexdigest()


def canonical(data, player=None):
    # Desktop csc gives each module a build ID. It also embeds that same
    # ID in its compiler-generated PrivateImplementationDetails type.
    pe = int.from_bytes(data[0x3C:0x40], 'little')
    if data[pe:pe+4] != b'PE\x00\x00':
        raise ValueError("Expected a Windows PE image")
    match = re.search(rb'<PrivateImplementationDetails>\{([A-Fa-f0-9-]{36})\}', data)
    if match is None:
        raise ValueError("Unexpected compiler output. Check the .NET Framework version.")
    guid = uuid.UUID(match[1].decode("ascii")).bytes_le
    if data.count(guid) != 1 or data.count(match[1]) != 1:
        raise ValueError("Expected one module ID")
    # Ignore only the COFF timestamp and both occurrences of that ID.
    data = data[:pe+8] + bytes(4) + data[pe+12:]
    data = data.replace(match[1], bytes(36)).replace(guid, bytes(16))
    if player is not None:
        # Require both copies of the launcher to reference the actual media.
        for name in (MOVIE, ATLAS):
            if MEDIA[name].upper().encode("utf-16-le") not in data:
                raise ValueError(f"Editor does not reference {name}")
        digest = hashlib.sha256(player).hexdigest().upper()
        hits = 0
        for enc in ("utf-16-le", "ascii"):
            stamp = digest.encode(enc)
            hits += data.count(stamp)
            data = data.replace(stamp, bytes(len(stamp)))
        if not hits:
            raise ValueError("Editor does not reference its own player")
    return data


def compare(archive):
    app = ROOT / "app"
    expected = {PREFIX + name for name in (PLAYER, EDITOR, *MEDIA, *NOTICES, *GENERATED, PANEL)}
    expected.update(PREFIX + "Resources/" + name for name in DEFAULTS)
    folders = {str(p) + "/" for name in expected for p in PurePosixPath(name).parents if p.parts}
    names = archive.namelist()
    if len(names) != len(set(names)) or set(names) - folders != expected:
        raise ValueError(f"Expected exactly the {len(expected)} public files in DunGlow/, without duplicates")
    print("PASS archive SHA-256 and public file list")

    for name, digest in MEDIA.items():
        with archive.open(PREFIX + name) as asset:
            if fingerprint(asset) != digest:
                raise ValueError(f"Different release media in {name}")
        if name not in (PREVIEW, SNOW):
            with (app / name).open("rb") as asset:
                if fingerprint(asset) != digest:
                    raise ValueError(f"Different local media in {name}")
    print("PASS videos, frame cache, fonts and font notices")

    for name in NOTICES:
        # The checkout may use LF or CRLF for notices.
        source = (ROOT / name).read_bytes()
        if (app / name).read_bytes() != source or (
            archive.read(PREFIX + name).replace(b"\r\n", b"\n") != source.replace(b"\r\n", b"\n")
        ):
            raise ValueError(f"Different {name}")
    for file in DEFAULTS:
        # A rebuild preserves existing local Welcome.* preferences. Validate
        # the public package against the factory defaults in the checkout.
        name = "Resources/" + file
        source = (ROOT / "defaults" / file).read_bytes()
        if archive.read(PREFIX + name) != source:
            raise ValueError(f"Different {name}")
    if archive.read(PREFIX + PANEL) != (ROOT / "docs" / "wallpaper.png").read_bytes():
        raise ValueError("Unexpected wallpaper setup preview")
    for name in GENERATED:
        if archive.read(PREFIX + name) != (app / name).read_bytes():
            raise ValueError(f"Different generated file {name}")
    print("PASS licenses, guides, wallpaper preview and factory settings match this checkout")

    released_player = archive.read(PREFIX + PLAYER)
    built_player = (app / PLAYER).read_bytes()
    if canonical(released_player) != canonical(built_player):
        raise ValueError(f"Different build of {PLAYER}. Compare compiler and OS versions.")
    print(f"PASS {PLAYER} matches after accounting for build metadata")
    published = canonical(archive.read(PREFIX + EDITOR), released_player)
    local = canonical((app / EDITOR).read_bytes(), built_player)
    if published != local:
        raise ValueError(f"Different build of {EDITOR}. Compare compiler and OS versions.")
    print(f"PASS {EDITOR} matches after verifying embedded player and media hashes")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("zip", type=Path, help="DunGlow-1.4.2-Win64.zip")
    args = parser.parse_args()
    with args.zip.open("rb") as source:
        if fingerprint(source) != ARCHIVE_SHA.lower():
            raise ValueError("Expected the original DunGlow v1.4.2 archive")
        source.seek(0)
        with ZipFile(source) as archive:
            compare(archive)


if __name__ == "__main__":
    main()
