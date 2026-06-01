Bifrost
=======

This package installs three components into a single folder
(typically C:\Program Files\Bifrost):

  Bifrost.dll        Plate-solving library. Reference from any .NET 8+
                     project (C#, VB, F#) to embed plate solving.

  BifrostCli.exe     Terminal CLI. Solves a FITS image and writes a
                     JSON report to stdout or a file. Run
                       BifrostCli.exe --help
                     for the full option list. The CLI can be added to
                     the system PATH from the installer's optional
                     tasks.

  BifrostDemo.exe    WinForms test harness. Lets you point at a FITS
                     image and a Gaia cache folder and watch each stage
                     of the pipeline run with timings.


Gaia catalog cache
------------------
The installer creates an empty subfolder:

  C:\Program Files\Bifrost\_gaiaCache

Bifrost needs the Gaia DR3 cache files (one .bif per HEALPix tile) to
solve images locally. They are *not* bundled with this installer — they
are a separate download (about 432 MB). Drop the .bif files into the
_gaiaCache folder, or point any Bifrost client at a different cache
location of your choice:

  - BifrostCli: pass  -c <path-to-cache>
  - BifrostDemo: use the "Gaia cache" textbox at the top of the window
  - Bifrost.dll: set the gaia_local_path property on the Bifrost object

Bifrost can also fall back to the ESA Gaia online TAP service when a
cache tile is missing (CLI: --online-fallback; library:
UseOnlineGaiaFallback = true).


.NET runtime
------------
Bifrost targets .NET 8 with forward roll-forward enabled, so any
installed .NET Desktop Runtime of version 8 or later (9, 10, ...) will
run all three components. Setup will offer to install the .NET 8
Desktop Runtime automatically if no compatible runtime is detected.


Uninstalling
------------
Use "Add or remove programs" → Bifrost. The _gaiaCache subfolder is
left in place during uninstall in case you want to retain the catalog
for a future install.
