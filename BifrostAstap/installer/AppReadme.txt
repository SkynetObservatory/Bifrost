BifrostAstap
============

ASTAP-compatible astrometric plate solver. Drop-in replacement for the
ASTAP command-line interface, used by NINA, APT, SharpCap, KStars and
similar imaging programs.

Installed files
---------------
  BifrostAstap.exe              - the ASTAP-compatible CLI
  Bifrost.dll                   - the plate-solving library
  BifrostAstap.dll              - managed entry point
  BifrostAstap.deps.json        - .NET dependency manifest
  BifrostAstap.runtimeconfig    - .NET runtime configuration
  BifrostAstap.config.json      - app settings (edit to change solver
                                  mode or cache path; preserved across
                                  upgrades)
  BifrostDemo.exe               - WinForms test harness for verifying
                                  the cache and watching each solver
                                  stage with timings
  _gaiaCache\                   - empty folder for the Gaia catalog
                                  (cache files are a separate download)

Runtime requirement
-------------------
.NET 8 Desktop Runtime or any later major version (9, 10, ...). The
included BifrostAstap.runtimeconfig.json declares "rollForward":
"Major" so a newer runtime is accepted automatically.

Configuration (BifrostAstap.config.json)
----------------------------------------
A small JSON file that lets you pick the solver strategy:

    {
      "solveMode": "grid"    // or "direct"
    }

  "grid"   (default) Walks a grid of candidate sky centers around the
                     header pointing and picks the best. Tolerates a
                     mount pointing error of a few degrees. Typical
                     solve time 0.3 - 2 seconds.

  "direct"           Single-shot solve at the header pointing. Faster
                     when the mount is well aligned (header pointing
                     within ~1 FOV of the truth). Fails on guide-cam
                     or misaligned-mount images.

If the file is missing or has invalid JSON, the defaults above apply.

Gaia catalog
------------
BifrostAstap needs a local Gaia DR3 reference catalog to solve images.
Download the catalog files separately and place them inside the
_gaiaCache subfolder of this install directory:

    <install-folder>\_gaiaCache\gaia_dr3_g15.bif
    <install-folder>\_gaiaCache\healpix_index.bif

Without these files BifrostAstap will exit with code 32 (no star
database).

Using with NINA
---------------
In NINA, open Options > Plate Solving and set the ASTAP executable
path to:

    <install-folder>\BifrostAstap.exe

No other configuration is required. Bifrost reads the FITS header,
solves the image, and writes the .ini / .wcs result files that NINA
expects.

Command-line usage
------------------
The full ASTAP CLI surface is accepted, but the minimal invocation is:

    BifrostAstap.exe -f path\to\image.fits

This will produce <image>.ini and <image>.wcs in the same directory.

Exit codes
----------
    0   Success
    1   No solution
    2   Not enough stars
   16   Error reading image
   32   No star database (cache files missing)
   33   Error reading star database
   34   Error updating input file
