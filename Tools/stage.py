"""Compatibility shim for Tools/siltline.py, which owns staging and the play guard.

    python3 Tools/stage.py                 = python3 Tools/siltline.py stage
    python3 Tools/stage.py --guard         = python3 Tools/siltline.py guard
    python3 Tools/stage.py --import-meta   = python3 Tools/siltline.py import-meta
"""
import argparse
import sys

from siltline import main


def command(argv):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    modes = parser.add_mutually_exclusive_group()
    for name in ("guard", "import-meta"):
        modes.add_argument("--"+name, dest="command", action="store_const", const=name)
    return parser.parse_args(argv).command or "stage"


if __name__ == "__main__":
    sys.exit(main([command(sys.argv[1:])]))
