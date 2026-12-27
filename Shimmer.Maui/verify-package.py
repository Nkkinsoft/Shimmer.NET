"""Validate the MAUI pack before sample restore; no NuGet upload."""
from pathlib import Path
from xml.etree import ElementTree as ET
from zipfile import ZipFile
import sys

feed = Path(sys.argv[1])
version = "2.1.1-preview.1"
with ZipFile(feed / f"Shimmer.NET.Maui.{version}.nupkg") as archive:
    nuspec_path = next(name for name in archive.namelist() if name.endswith(".nuspec"))
    xml = ET.fromstring(archive.read(nuspec_path))
    namespace = {"n": "http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"}
    metadata = xml.find("n:metadata", namespace)
    assert metadata is not None
    assert metadata.findtext("n:id", namespaces=namespace) == "Shimmer.NET.Maui"
    assert metadata.findtext("n:version", namespaces=namespace) == version
    groups = metadata.findall("n:dependencies/n:group", namespace)
    assert len(groups) == 2, [group.attrib for group in groups]
    for target in ("net10.0-android36.0", "net11.0-android37.0"):
        group = next(group for group in groups if group.attrib["targetFramework"].lower() == target)
        dependency = next(d for d in group.findall("n:dependency", namespace)
                          if d.attrib["id"].lower() == "shimmer.net")
        assert dependency.attrib["version"] == f"[{version}]", dependency.attrib
        assert f"lib/{target}/Shimmer.NET.Maui.dll" in archive.namelist(), target
    # A wrapper should not embed another native or managed engine copy.
    assert not any(name.startswith("runtimes/") or name.endswith("/Shimmer.NET.dll")
                   for name in archive.namelist())
with ZipFile(feed / f"Shimmer.NET.{version}.nupkg") as archive:
    for target in ("net10.0-android36.0", "net11.0-android37.0"):
        assert f"lib/{target}/Shimmer.NET.dll" in archive.namelist(), target
print("Both Android TFMs packed; exact core dependency pinned; no embedded duplicate engine.")
