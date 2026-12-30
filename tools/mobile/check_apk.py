"""Check the native, managed, and content pieces together. A failed .NET export can still create an APK."""
from pathlib import Path
import sys
from zipfile import ZipFile

apk, abi = Path(sys.argv[1]), sys.argv[2]
rid = {"arm64-v8a": "arm64", "x86_64": "x86_64"}[abi]
with ZipFile(apk) as z:
    assert z.testzip() is None
    for lib in ("libgodot_android", "libmonosgen-2.0"):
        assert z.getinfo(f"lib/{abi}/{lib}.so").file_size > 1_000_000, lib
    managed = f"assets/.godot/mono/publish/{rid}/"
    for dll in ("Hanul.Client", "Hanul.Sim", "Hanul.Shared", "GodotSharp"):
        assert z.getinfo(managed + dll + ".dll").file_size > 100_000, dll
    assert z.getinfo("assets/assets/sense/sense.bin").file_size > 1_000_000
    archive = Path("client/.godot/mobile-content.zip").read_bytes()
    assert archive in z.read(managed + "Hanul.Client.dll"), "Missing embedded content"
    assert not any(name.endswith(".a") for name in z.namelist()), "Static linker archives leaked into the app"
    print(f"{apk.name} contains the {abi} runtime, client, simulation, dialogue and {len(archive):,} bytes of packed content.")
