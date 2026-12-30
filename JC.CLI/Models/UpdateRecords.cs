using NuGet.Versioning;

namespace JC.CLI.Models;

/// <param name="Packages">The packages to update. Empty for all of them.</param>
/// <param name="Level">How far to go when there is no version.</param>
/// <param name="Version">An exact version, or major.minor for each package's newest patch on it.</param>
public record UpdateRequest(IReadOnlyList<string> Packages, UpdateLevel Level, string? Version);

/// <summary>A place in a project or props file that sets a package's version.</summary>
/// <param name="Id">The package.</param>
/// <param name="Version">Null when it is not a plain version, such as a property or a range.</param>
/// <param name="RawVersion">The version as written.</param>
/// <param name="File">Full path of the file.</param>
/// <param name="Position">Where RawVersion starts in the file's text.</param>
public record VersionReference(string Id, NuGetVersion? Version, string RawVersion, string File, int Position);

/// <param name="Id">The package.</param>
/// <param name="To">The version it moves to.</param>
/// <param name="References">Only the references that change.</param>
/// <param name="NeededBy">The package that needs this change, when it was not asked for.</param>
public record PackageChange(string Id, NuGetVersion To, IReadOnlyList<VersionReference> References, string? NeededBy);

/// <param name="Changes">What to write. Empty when everything is current.</param>
/// <param name="Notes">Anything the user should know, such as a newer major version.</param>
public record UpdatePlan(IReadOnlyList<PackageChange> Changes, IReadOnlyList<string> Notes);
