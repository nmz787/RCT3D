#!/usr/bin/env python3
"""Apply the viewer audio hooks to a build copy of the pinned adapter."""
from pathlib import Path
import subprocess
import sys
import tempfile
root=Path(__file__).resolve().parent.parent
source=root/'OpenRCT2/src/rct3dviewer/Rct3DViewerAdapter.cpp'
destination=Path(sys.argv[1])/'viewer/Rct3DViewerAdapter.cpp'
destination.parent.mkdir(parents=True,exist_ok=True)
with tempfile.TemporaryDirectory() as temporary:
    output=Path(temporary)/'Rct3DViewerAdapter.cpp'
    with (root/'patches/openrct2-audio.patch').open('rb') as patch:
        subprocess.run(['patch','--batch','--fuzz=0','-o',str(output),str(source)],stdin=patch,check=True)
    content=output.read_bytes()
    # Keep the generated source timestamp stable when the patch output is identical.
    if not destination.exists() or destination.read_bytes()!=content:
        destination.write_bytes(content)
