namespace Bifrost;

/// <summary>
/// A Gaia DR3 source: ICRS right ascension and declination at the
/// catalog's reference epoch (J2016.0), plus G-band mean magnitude.
/// </summary>
public readonly record struct GaiaStar(double Ra, double Dec, float GMag);
