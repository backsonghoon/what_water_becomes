"""Rebuild the periodic, linear WaterDetail data used by SuspendedWater.

RG stores signed surface slopes, B stores caustic intensity and A stores foam.
The Unity player uses the checked-in texture. For an offline rebuild, run
python Tools/Water/bake_detail.py from the project with NumPy and SciPy.
Reference versions are Python 3.12, NumPy 2.3.5 and SciPy 1.18.1.
"""

import argparse
import struct
import zlib
from pathlib import Path

import numpy as np
from scipy.ndimage import gaussian_filter, map_coordinates
from scipy.spatial import cKDTree


def bake(size=512, samples=3):
    rng = np.random.default_rng(25791)
    n = samples * size
    y, x = np.indices((n, n), dtype=np.float32)

    def blur(a, width):
        return gaussian_filter(a, width * samples, mode="wrap")

    def noise(scale):
        # Resample periodic random knots. Units below are output texels.
        m = max(2, round(size / scale))
        a = rng.standard_normal((m, m), dtype=np.float32)
        return map_coordinates(a, [y * (m / n), x * (m / n)], mode="grid-wrap")

    def drift():
        return samples * (11 * noise(63) + 4.7 * noise(24) + 1.7 * noise(9) + .72 * noise(4))

    u = (x + drift()) % n
    v = (y + drift()) % n

    # Gradient of the same wave front that bends light at the bed.
    h = noise(49) * .84 + noise(20) * .5 + noise(10) * .18 + noise(5) * .055
    h = map_coordinates(h, [v, u], mode="grid-wrap", order=1)
    h = blur(h, 1.35)

    def slope(axis):
        a = np.roll(h, 1, axis) - np.roll(h, -1, axis)
        return a / a.std()

    dx, dy = slope(1), slope(0)

    # Bin refracted rays back onto the tile, conserving flux across its seam.
    px = np.rint((x - dx * (6.9 * samples)) / samples).astype(int) % size
    py = np.rint((y - dy * (6.9 * samples)) / samples).astype(int) % size
    flux = np.bincount((py * size + px).ravel(), minlength=size**2).reshape(size, size)
    flux = gaussian_filter(flux / (samples * samples), .87, mode="wrap")
    focus = np.clip((flux - .64) * .41, 0, 1)

    def film(count, width):
        sites = rng.random((count, 2)) * n
        pts = np.stack((u, v), axis=-1).reshape(-1, 2).astype(np.float64) % n
        d, _ = cKDTree(sites, boxsize=n).query(pts, k=2, workers=4)
        gap = (d[:, 1] - d[:, 0]).reshape(n, n) / samples
        return np.exp(-np.square(gap / width))

    # Turbulence tears large membranes into islands of smaller air pockets.
    large = film(192, 3.7)
    bubbles = film(1550, 1.6)
    air = noise(31) * .44 + noise(12) * .27 + noise(5) * .16 + noise(2) * .14
    strands = .58 * large + .32 * bubbles + .46 * large * bubbles
    foam = np.clip(.19 + (.21 + .44 * strands) * air + .72 * strands, 0, 1)

    def down(a):
        return a.reshape(size, samples, size, samples).mean(axis=(1, 3))

    # PNG rows run downwards. Match the sign of the shader's V axis.
    data = np.stack([.5 + .175 * down(dx), .5 - .175 * down(dy), focus, down(foam)], axis=-1)
    return np.rint(np.clip(data, 0, 1) * 255).astype(np.uint8)


def write_png(path, data):
    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body))

    height, width, _ = data.shape
    header = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    rows = b"".join(b"\0" + row.tobytes() for row in data)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                     + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


if __name__ == "__main__":
    default = Path(__file__).resolve().parents[2] / "Assets/Game/Textures/WaterDetail.png"
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=default)
    write_png(parser.parse_args().output, bake())
