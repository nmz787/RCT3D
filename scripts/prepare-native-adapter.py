#!/usr/bin/env python3
"""Apply viewer adapter patches to a build copy, retaining the clean submodule."""
from pathlib import Path
import subprocess
import sys
import tempfile
root=Path(__file__).resolve().parent.parent
source=root/'OpenRCT2/src/rct3dviewer/Rct3DViewerAdapter.cpp'
destination=Path(sys.argv[1])/'viewer/Rct3DViewerAdapter.cpp'
destination.parent.mkdir(parents=True,exist_ok=True)
with tempfile.TemporaryDirectory() as temporary:
    # Apply each patch to the previous output, starting from the pinned source.
    current=source
    for index, patch_path in enumerate(sorted((root/'patches').glob('openrct2-*.patch'))):
        output=Path(temporary)/f'adapter-{index}.cpp'
        with patch_path.open('rb') as patch:
            subprocess.run(['patch','--batch','--fuzz=0','-o',str(output),str(current)],stdin=patch,check=True)
        current=output
    content=output.read_bytes()
    # Keep the generated source timestamp stable when the patch output is identical.
    if not destination.exists() or destination.read_bytes()!=content:
        destination.write_bytes(content)
