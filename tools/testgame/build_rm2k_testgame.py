#!/usr/bin/env python3
"""Builds a small RM2000 test game from the pinned EasyRPG TestGame data plus a generated title picture.
usage: build_rm2k_testgame.py OUT_DIR      (then: scripts/engine_flow.sh OUT_DIR rpg-maker-2000 /tmp/flow/rm2k "...")"""
import os, shutil, sys
from PIL import Image, ImageDraw
out = sys.argv[1]
src = os.path.join(os.path.dirname(__file__), "../../project/tests/fixtures/easyrpg-testgame/rm2000")
shutil.rmtree(out, ignore_errors=True)
shutil.copytree(src, out, ignore=shutil.ignore_patterns("rendered"))
os.makedirs(os.path.join(out, "Title"))
im = Image.new("RGB", (320, 240), (20, 20, 90))
ImageDraw.Draw(im).text((100, 60), "TESTGAME", fill=(255, 255, 255))
im.save(os.path.join(out, "Title", "Title2.png"))   # the TestGame database names the title "Title2"
