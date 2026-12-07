"""Check one standard limb with only its PNG and JSON in the same folder."""
import argparse
import json
import math
from pathlib import Path

from PIL import Image

JOINTS = {
    "upperArm": ("shoulder", "elbow"),
    "forearm": ("elbow", "wrist"),
    "thigh": ("hip", "knee"),
    "shin": ("knee", "ankle"),
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("description", type=Path)
    parser.add_argument("--angled-sleeve", action="store_true", help="Check the documented 100-to-60 example.")
    args = parser.parse_args()
    part = json.loads(args.description.read_text(encoding="utf-8"))
    image = Path(part["image"])
    if image.name != part["image"] or image.suffix.lower() != ".png":
        parser.error("image must name a PNG in the description folder")
    with Image.open(args.description.with_name(image.name)) as pixels:
        if pixels.format != "PNG" or list(pixels.size) != part["size"] or "A" not in pixels.getbands():
            parser.error("PNG color channels or dimensions differ from the description")

    start, end = (part["anchors"][key] for key in JOINTS[part["part"]])
    length = end[0] - start[0]
    if length <= 0 or end[1] != start[1] or part["side"] not in ("left", "right"):
        parser.error("invalid standard joint order or side")
    if args.angled_sleeve:
        assert start == [28, 48] and end == [128, 48]
        p = (20, 30)

        def transform(point, q):
            x, y = q[0] - p[0], q[1] - p[1]
            distance = math.hypot(x, y)
            u = (point[0] - start[0]) / length
            v = (point[1] - start[1]) / distance
            return (p[0] + x * u - y * v, p[1] + y * u + x * v)

        for q, cuff in [((80, 30), (86, 30)), ((20, 90), (20, 96))]:
            assert transform(start, q) == p
            assert transform(end, q) == q
            assert transform((138, 48), q) == cuff
            assert math.dist(transform((128, 36), q), transform((128, 60), q)) == 24
    print(f"{part['id']}: {image.name}, {part['size']}, joint length {length}")


if __name__ == "__main__":
    main()
