"""Optional read-only check for a local build using the same desktop compiler.
This compares two in-memory byte sequences. It never changes the binaries.
Differences are expected on other toolchains, languages and Windows builds.
"""
import argparse
import hashlib
from pathlib import Path
import re
import uuid
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
ARCHIVE_SHA = "711e04494129edd1cc27c1080c876a39fe7662f2f4a7a300f322837dd077ced5"
PLAYER = "Resources/Glide-Welcome.exe"
EDITOR = "NightCity.exe"


def fingerprint(data):
    return hashlib.sha256(data).hexdigest().upper()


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
        # Verify the launcher's embedded player hash before comparison.
        digest = fingerprint(player)
        hits = 0
        for enc in ("utf-16-le", "ascii"):
            stamp = digest.encode(enc)
            hits += data.count(stamp)
            data = data.replace(stamp, bytes(len(stamp)))
        if not hits:
            raise ValueError("Editor does not reference its own player")
    return data


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("zip", type=Path, help="NightCity-Lucy-1.2.3-Win64.zip")
    args = parser.parse_args()
    if fingerprint(args.zip.read_bytes()).lower() != ARCHIVE_SHA:
        raise ValueError("Expected the original v1.2.3 archive")
    with ZipFile(args.zip) as archive:
        def release(name):
            return archive.read("NightCity Lucy/" + name)

        def built(name):
            return (ROOT / "app" / name).read_bytes()

        for name in ("Resources/Ink-Stream.mp4", "Resources/Studio.frames"):
            if fingerprint(built(name)) != fingerprint(release(name)):
                raise ValueError(f"Different media in {name}")
            print(f"PASS {name} matches exactly")

        for name in (PLAYER, EDITOR):
            published = canonical(release(name), release(PLAYER) if name == EDITOR else None)
            local = canonical(built(name), built(PLAYER) if name == EDITOR else None)
            if published != local:
                raise ValueError(f"Different build of {name}. Compare compiler and OS versions.")
            print(f"PASS {name} matches after accounting for build metadata")


if __name__ == "__main__":
    main()
