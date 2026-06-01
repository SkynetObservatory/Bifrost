"""
Local Gaia query — drop-in replacement for twirl.queries.gaia_radecs.

Reads the HEALPix-indexed cache produced by build_gaia_cache.py. The function
signature, return shape, sort order (ascending G mag), proper-motion handling,
and circular-vs-rectangular semantics all mirror twirl's online query so the
rest of the plate-solving pipeline behaves identically.

Differences from twirl's online query:
  * Catalog is Gaia DR3 (not DR2). Reference epoch J2016.0 (not J2015.5).
  * Pre-filtered to G < 16 — fine for plate solving (twirl uses ~30 stars).
  * No network. Each query touches only the HEALPix pixels intersecting
    the cone (typically < 1% of the catalog).
"""

import sys
from datetime import datetime
from pathlib import Path
from typing import Optional, Tuple, Union

import astropy.units as u
import numpy as np
from astropy.coordinates import SkyCoord
from astropy.units import Quantity
from astropy_healpix import HEALPix

GAIA_EPOCH = 2016.0  # DR3 reference epoch

_cache = None  # lazily loaded singleton


def _default_cache_dir() -> Path:
    """Default location of the Gaia cache.

    When running as a PyInstaller-frozen EXE, look next to the EXE (sys.executable),
    not next to this source file (which lives in a temp extract dir).
    """
    if getattr(sys, "frozen", False):
        base = Path(sys.executable).resolve().parent
    else:
        base = Path(__file__).resolve().parent
    return base / "_gaia" / "cache"


class _Cache:
    def __init__(self, cache_dir: Path):
        self.dir = cache_dir
        self.data = np.load(cache_dir / "gaia_dr3_g15.bif", mmap_mode="r")
        self.index = np.load(cache_dir / "healpix_index.bif")
        meta = np.load(cache_dir / "meta.npz")
        self.nside = int(meta["nside"])
        self.order = str(meta["order"])
        self.hp = HEALPix(nside=self.nside, order=self.order)
        self.n_rows = int(meta["n_rows"])


def _load_cache(cache_dir: Optional[Union[str, Path]] = None) -> _Cache:
    global _cache
    if cache_dir is None:
        cache_dir = _default_cache_dir()
    cache_dir = Path(cache_dir)
    if _cache is None or _cache.dir != cache_dir:
        if not (cache_dir / "gaia_dr3_g15.bif").exists():
            raise FileNotFoundError(
                f"Local Gaia cache not found in {cache_dir}. "
                "Run `python build_gaia_cache.py` first."
            )
        _cache = _Cache(cache_dir)
    return _cache


def gaia_radecs_local(
    center: Union[Tuple[float, float], SkyCoord],
    fov: Union[float, Quantity],
    limit: int = 10000,
    circular: bool = True,
    tmass: bool = False,
    dateobs: Optional[datetime] = None,
    magnitude: bool = False,
    cache_dir: Optional[Union[str, Path]] = None,
) -> np.ndarray:
    """
    Local equivalent of twirl.gaia_radecs. Same signature and return type.

    The `tmass` argument is accepted for compatibility but ignored (local
    catalog has no 2MASS join). The function always sorts by G mag.
    """
    if tmass:
        # Match twirl's interface but warn — local catalog has no 2MASS join.
        import warnings
        warnings.warn("gaia_radecs_local: tmass=True is ignored (no local 2MASS).")

    c = _load_cache(cache_dir)

    if isinstance(center, SkyCoord):
        ra = center.ra.deg
        dec = center.dec.deg
    else:
        ra, dec = center

    if not isinstance(fov, u.Quantity):
        fov = fov * u.deg

    if fov.ndim == 1:
        ra_fov, dec_fov = fov.to(u.deg).value
    else:
        ra_fov = dec_fov = fov.to(u.deg).value

    radius = float(np.min([ra_fov, dec_fov]) / 2)  # deg

    center_coord = SkyCoord(ra * u.deg, dec * u.deg)

    # 1. Find HEALPix pixels intersecting the cone.
    pixels = c.hp.cone_search_lonlat(ra * u.deg, dec * u.deg, radius * u.deg)
    if len(pixels) == 0:
        # Single-pixel fallback for tiny queries.
        pixels = np.array([c.hp.lonlat_to_healpix(ra * u.deg, dec * u.deg)])

    # 2. Concatenate rows from those pixels (HEALPix-sorted cache).
    slices = []
    for p in pixels:
        s, e = int(c.index[p]), int(c.index[p + 1])
        if e > s:
            slices.append(c.data[s:e])
    if not slices:
        return (np.empty((0, 2)), np.empty(0)) if magnitude else np.empty((0, 2))
    rows = np.concatenate(slices)

    # 3. Exact spatial filter (pixels extend beyond the cone).
    if circular:
        star_coords = SkyCoord(rows["ra"] * u.deg, rows["dec"] * u.deg)
        sep = center_coord.separation(star_coords).deg
        mask = sep <= radius
    else:
        # rectangular: |ra - ra_c| <= ra_fov/2 (account for RA wrap),
        # |dec - dec_c| <= dec_fov/2
        dra = (rows["ra"] - ra + 180.0) % 360.0 - 180.0
        mask = (np.abs(dra) <= ra_fov / 2) & (np.abs(rows["dec"] - dec) <= dec_fov / 2)
    rows = rows[mask]

    # 4. Sort ascending by G mag (twirl does this server-side).
    rows = rows[np.argsort(rows["gmag"])]

    # 5. Limit.
    rows = rows[:limit]

    # 6. Apply proper motion (DR3 epoch J2016.0).
    ra_out = rows["ra"].astype(np.float64)
    dec_out = rows["dec"].astype(np.float64)
    if dateobs is not None:
        frac_year = dateobs.year + (dateobs.timetuple().tm_yday - 1) / 365.25
        years = frac_year - GAIA_EPOCH
        ra_out = ra_out + years * rows["pmra"] / 1000.0 / 3600.0
        dec_out = dec_out + years * rows["pmdec"] / 1000.0 / 3600.0

    radecs = np.stack([ra_out, dec_out], axis=1)

    if magnitude:
        return radecs, rows["gmag"].astype(np.float64)
    return radecs
