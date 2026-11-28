"""Summarize the Darwin runtime fixture and assemble its actual capture evidence.

Usage: python Tools/living_report.py D:/BatGizmoGames/BatGizmoBuilds/darwinblobs/review/living
This script only reads the supplied fixture directory and writes living_sheet.jpg there.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    root = args.directory.resolve()
    report = json.loads((root / "living.json").read_text(encoding="utf-8"))
    checks = report.get("checks", [])
    print(f"Living ecosystem: {len(checks) - report['fails']}/{len(checks)} passed; runtime errors={report['runtimeErrors']}")
    print(report.get("mode", "Full fixture (older report schema)"))
    for line in checks:
        if line.startswith("FAIL"):
            print(line)
    for run in report["runs"]:
        print(f"Seed {run['seed']}: generation {run['generation']}, {run['eaten']} prey, "
              f"{run['seconds']:.1f}s, tell/lunge {run['hunterTells']}/{run['hunterLunges']}, "
              f"finite={run['finite']}, visible={run.get('visible', 'not checked in old fixture')}")
    p = report["performance"]
    if p.get("profiled", p["samples"] > 0):
        print(f"Desktop: {p['gpu']} / {p['graphicsApi']}, {p['width']}x{p['height']}, {p['samples']} sampled live frames")
        print(f"Mean {p['meanFps']:.1f} FPS / {p['meanFrameMs']:.2f}ms; "
              f"median/p95/p99 {p['medianFrameMs']:.2f}/{p['p95FrameMs']:.2f}/{p['p99FrameMs']:.2f}ms")
        print(f"Graphics counter support: draw={p['drawCounterAvailable']}, triangle={p['triangleCounterAvailable']}; "
              f"max draws/triangles {p['maxDrawCalls']}/{p['maxTriangles']}")
        print(f"GC counter support={p['gcCounterAvailable']}; peak frame bytes={p['maxGcBytesInFrame']}; "
              f"sampled total={p['totalRecordedGcBytes']}")
    else:
        print("No ordinary runs or performance profile in this targeted-only report; use the companion full report.")
    if observation := report.get("animation"):
        print(f"Tail observer: {observation['steadyFrames']} steady frames, {observation['slowFrames']} slow/readback frames, "
              f"{observation['missedFrames']} missed; max steady/slow step "
              f"{observation['maxSteadyFrameStep']:.3f}/{observation['maxSlowFrameStep']:.3f}")
    print(p["limitation"])

    from PIL import Image, ImageDraw, ImageFont
    paths = [root / f"habitat_{i}.png" for i in range(1, 7)]
    paths += [root / name for name in (
        "microscope_fixed_camera_a.png", "microscope_fixed_camera_b.png",
        "curious_eyes.png", "turn_history.png", "idle_settle.png", "hunter_commitment.png",
    )]
    paths = [p for p in paths if p.exists()]
    if paths:
        width, height, cols, gap, label = 240, 427, 6, 8, 32
        rows = (len(paths) + cols - 1) // cols
        sheet = Image.new("RGB", (cols * (width + gap) + gap, rows * (height + label + gap) + gap), "#09151d")
        draw = ImageDraw.Draw(sheet)
        font = ImageFont.load_default(size=12)
        for i, path in enumerate(paths):
            image = Image.open(path).convert("RGB")
            image.thumbnail((width, height), Image.Resampling.LANCZOS)
            x, y = gap + i % cols * (width + gap), gap + i // cols * (height + label + gap)
            sheet.paste(image, (x + (width - image.width) // 2, y))
            draw.text((x + 2, y + height + 4), path.stem.replace("microscope_fixed_camera", "fixed microscope"), fill="#cde6df", font=font)
        target = root / "living_sheet.jpg"
        sheet.save(target, quality=93)
        print(f"Contact sheet: {target}")
    motion = sorted((root / "animation_motion").glob("f_*.png"))
    if motion:
        width, height, cols, gap, label = 260, 578, 4, 8, 24
        rows = (len(motion) + cols - 1) // cols
        sheet = Image.new("RGB", (cols * (width + gap) + gap, rows * (height + label + gap) + gap), "#09151d")
        draw = ImageDraw.Draw(sheet)
        font = ImageFont.load_default(size=12)
        for i, path in enumerate(motion):
            frame = Image.open(path).convert("RGB")
            frame.thumbnail((width, height), Image.Resampling.LANCZOS)
            x, y = gap + i % cols * (width + gap), gap + i // cols * (height + label + gap)
            sheet.paste(frame, (x + (width - frame.width) // 2, y))
            draw.text((x + 4, y + height + 3), path.stem, fill="#cde6df", font=font)
        target = root / "animation_motion_sheet.jpg"
        sheet.save(target, quality=93)
        print(f"Animation sequence: {target}")
    return 0 if report["fails"] == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
