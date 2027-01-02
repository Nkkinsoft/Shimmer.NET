"""Validate the MAUI pack before sample restore; no NuGet upload."""
from pathlib import Path
from xml.etree import ElementTree as ET
from zipfile import ZipFile
import sys

feed = Path(sys.argv[1])
maui_version = "2.1.2-preview.1"
core_version = "2.1.2"
with ZipFile(feed / f"Shimmer.NET.Maui.{maui_version}.nupkg") as archive:
    nuspec_path = next(name for name in archive.namelist() if name.endswith(".nuspec"))
    xml = ET.fromstring(archive.read(nuspec_path))
    namespace = {"n": "http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"}
    metadata = xml.find("n:metadata", namespace)
    assert metadata is not None
    assert metadata.findtext("n:id", namespaces=namespace) == "Shimmer.NET.Maui"
    assert metadata.findtext("n:version", namespaces=namespace) == maui_version
    groups = metadata.findall("n:dependencies/n:group", namespace)
    assert len(groups) == 2, [group.attrib for group in groups]
    for target in ("net10.0-android36.0", "net11.0-android37.0"):
        group = next(group for group in groups if group.attrib["targetFramework"].lower() == target)
        dependency = next(d for d in group.findall("n:dependency", namespace)
                          if d.attrib["id"].lower() == "shimmer.net")
        assert dependency.attrib["version"] == f"[{core_version}, 3.0.0)", dependency.attrib
        assert f"lib/{target}/Shimmer.NET.Maui.dll" in archive.namelist(), target
    assert "icon.png" in archive.namelist(), "missing icon.png"
    assert "README.md" in archive.namelist(), "missing README.md"
    # A wrapper should not embed another native or managed engine copy.
    assert not any(name.startswith("runtimes/") or name.endswith("/Shimmer.NET.dll")
                   for name in archive.namelist())
with ZipFile(feed / f"Shimmer.NET.{core_version}.nupkg") as archive:
    for target in ("net10.0-android36.0", "net11.0-android37.0"):
        assert f"lib/{target}/Shimmer.NET.dll" in archive.namelist(), target
print(f"Both Android TFMs packed; core {core_version} dependency verified; icon/README present; no embedded duplicate engine.")
