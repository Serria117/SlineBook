namespace SlineBook.Regimes.Catalog;

/// <summary>Identifies one accounting regime package (e.g. TT200, version 2026.1).</summary>
public sealed record RegimeDescriptor(string Code, string Version, string Name, string ShortName);
