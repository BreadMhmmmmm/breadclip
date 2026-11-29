"""Evidence-only crop/density normalization; never changes application assets."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

root = Path(__file__).resolve().parents[1]
evidence = root / 'gameplay-validation/20261031-049-bread-clip'
source = Image.open(root / 'design/20261031-responsive-concepts/01-quiet-studio.png').convert('RGB')
wide = Image.open(evidence / 'home-wide-final.png').convert('RGB')
compact = Image.open(evidence / 'home-compact-release.png').convert('RGB')
font = ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf', 18)

def compare(name, reference, actual):
    normalized = actual.resize((reference.width, round(actual.height * reference.width / actual.width)), Image.Resampling.LANCZOS)
    result = Image.new('RGB', (reference.width * 2 + 48, max(reference.height, normalized.height) + 54), '#08090c')
    draw = ImageDraw.Draw(result)
    draw.text((16, 10), 'Selected concept', font=font, fill='white')
    draw.text((reference.width + 32, 10), 'Bread Clip — native implementation', font=font, fill='white')
    result.paste(reference, (16, 42))
    result.paste(normalized, (reference.width + 32, 42))
    result.save(evidence / name)

source_wide = source.crop((16, 55, 1290, 781))
source_compact = source.crop((1330, 56, 1971, 781))
compare('compare-wide.png', source_wide, wide)
compare('compare-compact.png', source_compact, compact)
compare('compare-toolbar.png', source_wide.crop((177, 80, 1250, 156)), wide.crop((212, 92, 1510, 174)))
compare('compare-utility.png', source_wide.crop((177, 543, 1255, 663)), wide.crop((212, 683, 1520, 829)))
print(f'Source board {source.size}; wide {wide.size}; compact {compact.size}. Uniform density scaling only.')
