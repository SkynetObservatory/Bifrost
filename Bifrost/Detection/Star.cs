namespace Bifrost;

/// <summary>
/// A detected star: flux-weighted centroid in pixel coordinates plus
/// total flux (sum of pixel values in the above-threshold region).
/// </summary>
public readonly record struct Star(double X, double Y, double Flux);
