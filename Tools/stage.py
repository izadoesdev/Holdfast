"""Compatibility shim for Tools/siltline.py, which owns staging and the play guard.

    python3 Tools/stage.py                 = python3 Tools/siltline.py stage
    python3 Tools/stage.py --guard         = python3 Tools/siltline.py guard
    python3 Tools/stage.py --import-meta   = python3 Tools/siltline.py import-meta
"""
import sys

from siltline import main

if __name__ == "__main__":
    flag = sys.argv[1] if len(sys.argv) > 1 else ""
    sys.exit(main([{"--guard": "guard", "--import-meta": "import-meta"}.get(flag, "stage")]))
