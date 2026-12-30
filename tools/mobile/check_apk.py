"""Check the native, managed, and content pieces together. A failed .NET export can still create an APK."""
from pathlib import Path
import struct
import sys
from zipfile import ZipFile

apk, abi = Path(sys.argv[1]), sys.argv[2]
rid = {"arm64-v8a": "arm64", "x86_64": "x86_64"}[abi]

def check_native_page_size(archive, name):
    # Over-aligned ZIP entries cannot fix a 4 KiB PT_LOAD segment on a 16 KiB device.
    # Both the phone and emulator ABIs here are 64-bit little-endian ELF.
    with archive.open(name) as library:
        header = library.read(64)
        assert header.startswith(b"\x7fELF\x02\x01"), name
        offset, = struct.unpack_from("<Q", header, 32)
        stride, count = struct.unpack_from("<HH", header, 54)
        library.seek(offset)
        alignments = []
        for _ in range(count):
            kind, _, file_offset, virtual_address, _, _, _, alignment = struct.unpack_from(
                "<IIQQQQQQ", library.read(stride))
            if kind == 1:  # PT_LOAD
                assert (virtual_address - file_offset) % 16384 == 0, name
                alignments.append(alignment)
        assert alignments and min(alignments) >= 16384, name


with ZipFile(apk) as z:
    assert z.testzip() is None
    for lib in ("libgodot_android", "libmonosgen-2.0"):
        assert z.getinfo(f"lib/{abi}/{lib}.so").file_size > 1_000_000, lib
    native = [p for p in z.namelist() if p.startswith(f"lib/{abi}/") and p.endswith(".so")]
    for name in native:
        check_native_page_size(z, name)
    print(f"Verified 16 KiB page alignment for {len(native)} native libraries")
    managed = f"assets/.godot/mono/publish/{rid}/"
    for dll in ("Hanul.Client", "Hanul.Sim", "Hanul.Shared", "GodotSharp"):
        assert z.getinfo(managed + dll + ".dll").file_size > 100_000, dll
    assert z.getinfo("assets/assets/sense/sense.bin").file_size > 1_000_000
    archive = Path("client/.godot/mobile-content.zip").read_bytes()
    assert archive in z.read(managed + "Hanul.Client.dll"), "Missing embedded content"
    assert not any(name.endswith(".a") for name in z.namelist()), "Static linker archives leaked into the app"
    print(f"{apk.name} contains the {abi} runtime, client, simulation, dialogue and {len(archive):,} bytes of packed content.")
