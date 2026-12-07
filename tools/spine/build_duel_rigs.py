"""Publish the existing editable Spine rigs and their independent PNG attachments."""

import argparse
import json
from pathlib import Path

from PIL import Image

from duel_humanoid import export_import_copy


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', type=Path, default=Path('assets/art/battle/spine'))
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--import-copy', type=Path, help='Produce an editable Spine import with relative part references.')
    parser.add_argument('--appearance-report', type=Path)
    args = parser.parse_args()
    rigs = {name: json.loads((args.source / f'duel_{name}.json').read_text(encoding='utf-8'))
            for name in ('male', 'female')}
    pieces = {}
    for path in sorted((args.source / 'parts').glob('*.png')):
        with Image.open(path) as image:
            pieces[path.stem] = image.convert('RGBA')

    required = {part.get('path', key) for rig in rigs.values() for skin in rig['skins']
                for attachments in skin['attachments'].values() for key, part in attachments.items()}
    if missing := required - pieces.keys():
        parser.error('Missing attachments: ' + ', '.join(sorted(missing)))
    folder = args.output / 'parts'
    folder.mkdir(parents=True, exist_ok=True)
    for name, image in pieces.items():
        image.save(folder / (name + '.png'), optimize=True)
    for name, rig in rigs.items():
        (args.output / f'duel_{name}.json').write_text(json.dumps(rig, separators=(',', ':')) + '\\n', encoding='utf-8')
    (args.output / 'wardrobe.json').write_bytes((args.source / 'wardrobe.json').read_bytes())
    if args.import_copy:
        samples = json.loads(args.appearance_report.read_text(encoding='utf-8'))['samples'] if args.appearance_report else []
        export_import_copy(args.import_copy, rigs, pieces, samples)


if __name__ == '__main__':
    main()
