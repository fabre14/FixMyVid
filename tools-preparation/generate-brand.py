"""Generate the desktop icon, repository mark and installer header from one mark."""

from io import BytesIO
from pathlib import Path
from struct import pack

from PIL import Image, ImageDraw


ROOT = Path(__file__).resolve().parents[1]
SIZES = (16, 24, 32, 48, 64, 128, 256)
BACKGROUND = "#171A1E"
DIVIDER = "#2A2F37"
FRAME = "#EDF0F3"
SIGNAL = "#3B82F6"
BRACKETS = (((3.5, 6), (3.5, 3.5), (6, 3.5)), ((10, 12.5), (12.5, 12.5), (12.5, 10)))
TRACE = ((3.5, 10), (6, 10), (9.5, 6), (12.5, 6))


def icon(size: int) -> Image.Image:
    supersample = 8
    scale = size * supersample / 16
    image = Image.new("RGBA", (size * supersample,) * 2)
    draw = ImageDraw.Draw(image)

    def coords(*values):
        return tuple(round(value * scale) for value in values)

    # Small variants omit the tile outline and give both strokes a full optical weight.
    compact = size <= 24
    draw.rounded_rectangle(
        coords(.5, .5, 15.5, 15.5), radius=round(3 * scale), fill=BACKGROUND,
        outline=None if compact else DIVIDER, width=round(.4 * scale),
    )

    def stroke(points, color, weight):
        width = round(weight * scale)
        scaled = [coords(*point) for point in points]
        draw.line(scaled, fill=color, width=width, joint="curve")
        for x, y in (scaled[0], scaled[-1]):
            radius = (width - 1) / 2
            draw.ellipse((x - radius, y - radius, x + radius, y + radius), fill=color)

    for bracket in BRACKETS:
        stroke(bracket, FRAME, 1.55 if compact else 1.25)
    stroke(TRACE, SIGNAL, 1.9 if compact else 1.7)
    return image.resize((size, size), Image.Resampling.LANCZOS)


def encode_frame(image: Image.Image) -> bytes:
    size = image.width
    if size == 256:
        with BytesIO() as png:
            image.save(png, "PNG", optimize=True)
            return png.getvalue()

    # Legacy Windows consumers can read the smaller 32-bit DIB entries directly.
    bottom_up = image.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    pixels = bottom_up.tobytes("raw", "BGRA")
    stride = ((size + 31) // 32) * 4
    mask = bytearray(stride * size)
    for index, alpha in enumerate(bottom_up.getchannel("A").tobytes()):
        if alpha == 0:
            row, column = divmod(index, size)
            mask[row * stride + column // 8] |= 0x80 >> (column % 8)
    header = pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, len(pixels), 0, 0, 0, 0)
    return header + pixels + mask


def main():
    frames = [(size, encode_frame(icon(size))) for size in SIZES]
    directory = bytearray(pack("<HHH", 0, 1, len(frames)))
    offset = 6 + 16 * len(frames)
    for size, data in frames:
        directory.extend(pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset))
        offset += len(data)

    assets = ROOT / "installer" / "assets"
    assets.mkdir(exist_ok=True)
    (ROOT / "src/FixMyVid.Desktop/FixMyVid.ico").write_bytes(directory + b"".join(data for _, data in frames))
    icon(128).save(ROOT / "docs/images/fixmyvid-mark.png", optimize=True)
    icon(192).save(assets / "FixMyVid-wizard.png", optimize=True)


if __name__ == "__main__":
    main()
