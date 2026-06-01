"""
One-time builder for a HEALPix-indexed Gaia cache.

Reads all  _gaia/gaia-*.ecsv  chunks (Gaia DR3, G<16, ~78M stars) and writes:

    _gaia/cache/gaia_dr3_g15.bif        sorted structured array
    _gaia/cache/healpix_index.bif       int64[npix+1] cumulative row offsets
    _gaia/cache/meta.npz                nside, dtype, n_rows, etc.

The .bif files use the standard NumPy `.npy` binary format internally
(parsed by Bifrost.Gaia.NpyReader on the C# side); only the file
extension differs.

Subsequent cone queries (see gaia_local.py) read only the pixels that
intersect the requested cone, so each query touches a few thousand rows
rather than 78 million.

Run once:
    python build_gaia_cache.py
"""

import argparse
import time
from pathlib import Path

import numpy as np
import pandas as pd
from astropy_healpix import HEALPix

NSIDE = 64        # ~55' pixels; ~49k pixels total
MAG_LIMIT = 15.0  # only keep Gaia sources brighter than this (smaller cache, plenty of stars per FOV)

DTYPE = np.dtype([
    ("ra",   np.float32),   # was float64; ~0.16" worst-case precision is well below pixel scale
    ("dec",  np.float32),
    ("gmag", np.float32),
])


def _read_chunk(path):
    """Read one ECSV chunk. Comment lines start with '#'; data is plain CSV."""
    df = pd.read_csv(
        path,
        comment="#",
        usecols=["ra", "dec", "phot_g_mean_mag"],
    )
    df = df.dropna(subset=["ra", "dec", "phot_g_mean_mag"])
    df = df[df["phot_g_mean_mag"] < MAG_LIMIT]

    arr = np.empty(len(df), dtype=DTYPE)
    arr["ra"]   = df["ra"].to_numpy()
    arr["dec"]  = df["dec"].to_numpy()
    arr["gmag"] = df["phot_g_mean_mag"].to_numpy()
    return arr


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--gaia-dir", default=None,
                   help="Folder containing gaia-*.ecsv (default: ./_gaia)")
    p.add_argument("--nside", type=int, default=NSIDE,
                   help=f"HEALPix NSIDE (default {NSIDE})")
    args = p.parse_args()

    here = Path(__file__).resolve().parent
    gaia_dir = Path(args.gaia_dir) if args.gaia_dir else here / "_gaia"
    cache_dir = gaia_dir / "cache"
    cache_dir.mkdir(exist_ok=True)

    files = sorted(gaia_dir.glob("gaia-*.ecsv"))
    if not files:
        raise SystemExit(f"No gaia-*.ecsv files in {gaia_dir}")
    print(f"Reading {len(files)} chunk(s) from {gaia_dir}")

    t0 = time.time()
    chunks = []
    total = 0
    for i, f in enumerate(files, 1):
        arr = _read_chunk(f)
        chunks.append(arr)
        total += len(arr)
        print(f"  [{i:2d}/{len(files)}] {f.name}: {len(arr):>9,} rows  "
              f"(cum {total:>10,}, {time.time()-t0:5.1f}s)")

    print("Concatenating...")
    data = np.concatenate(chunks)
    del chunks
    print(f"  {len(data):,} rows total")

    print(f"Computing HEALPix (NSIDE={args.nside}, ring)...")
    import astropy.units as u
    hp = HEALPix(nside=args.nside, order="ring")
    # Process in batches to keep peak memory modest.
    pix = np.empty(len(data), dtype=np.int32)
    batch = 5_000_000
    for s in range(0, len(data), batch):
        e = min(s + batch, len(data))
        pix[s:e] = hp.lonlat_to_healpix(
            data["ra"][s:e] * u.deg, data["dec"][s:e] * u.deg
        )
        print(f"  healpix {e:>10,}/{len(data):,}  ({time.time()-t0:.1f}s)")

    print("Sorting by HEALPix pixel...")
    order = np.argsort(pix, kind="stable")
    data = data[order]
    pix = pix[order]
    del order

    print("Building pixel index...")
    npix = hp.npix
    index = np.zeros(npix + 1, dtype=np.int64)
    # bincount gives count per pixel; cumsum -> offsets.
    counts = np.bincount(pix, minlength=npix)
    index[1:] = np.cumsum(counts)
    del pix, counts

    data_path  = cache_dir / "gaia_dr3_g15.bif"
    index_path = cache_dir / "healpix_index.bif"
    meta_path  = cache_dir / "meta.npz"

    # np.save() would append a .npy suffix to anything not already
    # ending in .npy; use np.lib.format.write_array to write the same
    # binary format under the .bif extension we want.
    print(f"Writing {data_path}  ({data.nbytes/1e9:.2f} GB)")
    with open(data_path, "wb") as f:
        np.lib.format.write_array(f, data, allow_pickle=False)
    print(f"Writing {index_path}")
    with open(index_path, "wb") as f:
        np.lib.format.write_array(f, index, allow_pickle=False)
    print(f"Writing {meta_path}")
    np.savez(meta_path,
             nside=args.nside,
             order="ring",
             release="Gaia DR3",
             epoch=2016.0,
             mag_limit=16.0,
             n_rows=len(data))

    print(f"\nDone. {len(data):,} stars cached in {time.time()-t0:.1f}s.")


if __name__ == "__main__":
    main()
