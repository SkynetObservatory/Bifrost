import sys, glob, os, warnings, time
import numpy as np
from astropy.io import fits
from astropy.coordinates import SkyCoord
from astropy.wcs import WCS
import astropy.units as u
import twirl

warnings.filterwarnings("ignore")

ARCSEC = 206264.806

def read_frame(path):
    h = fits.getheader(path)
    data = fits.getdata(path).astype(float)
    if data.ndim == 3:
        data = data[0]
    w = int(h["NAXIS1"]); ht = int(h["NAXIS2"])
    fl = float(h["FOCALLEN"]); px = float(h["XPIXSZ"])
    scale = ARCSEC * (px * 1e-3) / fl          # arcsec/pixel
    fov_w = w * scale / 3600.0                  # deg
    fov_h = ht * scale / 3600.0
    fov_diag = (fov_w**2 + fov_h**2) ** 0.5
    ra = float(h["RA"]); dec = float(h["DEC"])
    return data, ra, dec, scale, fov_w, fov_h, fov_diag, w, ht

def parse_ps3(path):
    p = path.replace(".fits", "_PS3.txt")
    if not os.path.exists(p):
        return None
    lines = open(p).read().splitlines()
    try:
        ra_rad, dec_rad = [float(x) for x in lines[1].split(",")]
        return np.degrees(ra_rad), np.degrees(dec_rad)
    except Exception:
        return None

def angsep(ra1, dec1, ra2, dec2):
    c1 = SkyCoord(ra1*u.deg, dec1*u.deg)
    c2 = SkyCoord(ra2*u.deg, dec2*u.deg)
    return c1.separation(c2).arcsecond

def solve(path, n_detect=30, gaia_limit=60, fov_mult=1.3, use_ps3_center=True):
    data, ra, dec, scale, fov_w, fov_h, fov_diag, w, ht = read_frame(path)
    ps3 = parse_ps3(path)
    print(f"\n=== {os.path.basename(path)} ===")
    print(f"  hdr center  : RA={ra:.5f} Dec={dec:.5f}   scale={scale:.4f}\"/px   FOV={fov_w*60:.1f}'x{fov_h*60:.1f}' (diag {fov_diag:.3f} deg)")
    if ps3:
        d_hint = angsep(ra, dec, ps3[0], ps3[1])
        print(f"  PS3 center  : RA={ps3[0]:.5f} Dec={ps3[1]:.5f}   (hdr pointing off by {d_hint:.1f}\" = {d_hint/3600:.2f} deg)")

    t0 = time.time()
    stars = twirl.find_peaks(data)[:n_detect]
    print(f"  detected    : {len(stars)} peaks (top {n_detect})")

    if use_ps3_center and ps3:
        center = SkyCoord(ps3[0]*u.deg, ps3[1]*u.deg); ctag = "PS3"
    else:
        center = SkyCoord(ra*u.deg, dec*u.deg); ctag = "hdr"
    query_fov = max(fov_diag * fov_mult, 0.35)
    gaias = twirl.gaia_radecs(center, query_fov * u.deg, limit=gaia_limit)
    if len(gaias) > 80:
        gaias = gaias[:80]
    print(f"  gaia stars  : {len(gaias)} over {query_fov:.3f} deg (centered on {ctag})")

    try:
        wcs = twirl.compute_wcs(stars, gaias, tolerance=10, quads_tolerance=0.1, asterism=4, min_match=0.7)
    except Exception as e:
        print(f"  RESULT      : EXCEPTION {e!r}   ({time.time()-t0:.1f}s)")
        return False

    # center pixel -> sky
    cx, cy = w/2.0, ht/2.0
    sky = wcs.pixel_to_world(cx, cy)
    sra, sdec = sky.ra.deg, sky.dec.deg
    # pixel scale from WCS
    try:
        sc = (np.sqrt(np.abs(np.linalg.det(wcs.pixel_scale_matrix))) * 3600.0)
    except Exception:
        sc = float("nan")
    dt = time.time() - t0

    print(f"  twirl center: RA={sra:.5f} Dec={sdec:.5f}   scale={sc:.4f}\"/px   ({dt:.1f}s)")
    if ps3:
        d = angsep(sra, sdec, ps3[0], ps3[1])
        ok = d < max(fov_diag*3600.0, 60.0)   # within ~1 FOV of PS3
        print(f"  vs PS3      : {d:.1f}\" offset   {'SOLVE OK' if ok else 'WRONG/NO MATCH'}")
        return ok
    else:
        d = angsep(sra, sdec, ra, dec)
        print(f"  vs hdr      : {d:.1f}\" offset")
        return True

if __name__ == "__main__":
    files = sys.argv[1:] if len(sys.argv) > 1 else sorted(glob.glob(os.path.join(os.path.dirname(__file__), "*.fits")))
    results = {}
    for f in files:
        try:
            results[os.path.basename(f)] = solve(f)
        except Exception as e:
            print(f"  FATAL {e!r}")
            results[os.path.basename(f)] = False
    print("\n===== SUMMARY =====")
    for k, v in results.items():
        print(f"  {'PASS' if v else 'FAIL'}  {k}")
    print(f"  {sum(results.values())}/{len(results)} solved")
